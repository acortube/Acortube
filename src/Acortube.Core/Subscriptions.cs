using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Acortube.Core.I18n;

namespace Acortube.Core;

/// <summary>
/// 채널·재생목록 구독 (자동 백업). 구독해 둔 채널/재생목록을 주기적으로 확인해서,
/// 처음 보는 영상만 정해 둔 설정으로 다운로드 목록에 넣는다 (subscriptions.json).
/// </summary>
public sealed class Subscription
{
    public const string InitialFuture = "future";   // 지금 있는 영상은 건너뛰고 앞으로 올라오는 것만
    public const string InitialRecent = "recent";   // 최근 몇 개도 받기
    public const string InitialAll = "all";         // 지금 있는 영상도 모두 받기

    public string Url { get; set; } = "";
    public string Kind { get; set; } = "channel";   // channel | playlist
    public string Title { get; set; } = "";
    /// <summary>저장 폴더 안의 하위 폴더 이름 (비면 제목)</summary>
    public string Folder { get; set; } = "";
    /// <summary>DownloadOptions JSON (저장 폴더 제외)</summary>
    public JsonObject Options { get; set; } = new();
    public bool Enabled { get; set; } = true;
    public string Initial { get; set; } = InitialFuture;
    /// <summary>첫 확인을 했는지</summary>
    public bool Initialized { get; set; }
    public bool SkipShorts { get; set; } = true;
    public bool SkipLive { get; set; } = true;
    public List<string> Seen { get; set; } = new();
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Created { get; set; } = Utils.NowIso();
    public string LastChecked { get; set; } = "";
    public int LastNew { get; set; }
    public string LastError { get; set; } = "";

    public string DisplayTitle() => string.IsNullOrEmpty(Title) ? Url : Title;

    public void MarkSeen(IEnumerable<string> ids)
    {
        var known = Seen.ToHashSet();
        foreach (var vid in ids)
            if (!string.IsNullOrEmpty(vid) && known.Add(vid)) Seen.Add(vid);
        if (Seen.Count > SubCore.SeenLimit) Seen = Seen.Skip(Seen.Count - SubCore.SeenLimit).ToList();
    }

    public JsonObject ToJson()
    {
        var seen = new JsonArray();
        foreach (var s in Seen) seen.Add(s);
        return new JsonObject
        {
            ["url"] = Url, ["kind"] = Kind, ["title"] = Title, ["folder"] = Folder,
            ["options"] = JsonNode.Parse(Options.ToJsonString()), ["enabled"] = Enabled, ["initial"] = Initial,
            ["initialized"] = Initialized, ["skip_shorts"] = SkipShorts, ["skip_live"] = SkipLive,
            ["seen"] = seen, ["id"] = Id, ["created"] = Created, ["last_checked"] = LastChecked,
            ["last_new"] = LastNew, ["last_error"] = LastError,
        };
    }

    public static Subscription FromJson(JsonObject d)
    {
        var s = new Subscription
        {
            Url = J.Str(d, "url"),
            Kind = J.Str(d, "kind") is { Length: > 0 } k ? k : "channel",
            Title = J.Str(d, "title"),
            Folder = J.Str(d, "folder"),
            Options = J.Get(d, "options") is JsonObject o ? (JsonObject)JsonNode.Parse(o.ToJsonString())! : new JsonObject(),
            Initial = J.Str(d, "initial") is { Length: > 0 } i ? i : InitialFuture,
            LastChecked = J.Str(d, "last_checked"),
            LastNew = J.Int(d, "last_new") ?? 0,
            LastError = J.Str(d, "last_error"),
        };
        if (J.Get(d, "enabled") != null) s.Enabled = J.Truthy(d, "enabled");
        s.Initialized = J.Truthy(d, "initialized");
        if (J.Get(d, "skip_shorts") != null) s.SkipShorts = J.Truthy(d, "skip_shorts");
        if (J.Get(d, "skip_live") != null) s.SkipLive = J.Truthy(d, "skip_live");
        if (J.Str(d, "id") is { Length: > 0 } id) s.Id = id;
        if (J.Str(d, "created") is { Length: > 0 } c) s.Created = c;
        if (J.Get(d, "seen") is JsonArray arr)
            s.Seen = arr.OfType<JsonValue>().Select(v => v.TryGetValue<string>(out var x) ? x : null)
                .Where(x => x != null).Select(x => x!).ToList();
        return s;
    }
}

public sealed class FoundEntry
{
    public string Id { get; init; } = "";
    public string Url { get; init; } = "";
    public string Title { get; init; } = "";
    public double? Duration { get; init; }
    public string? Thumbnail { get; init; }
    public string LiveStatus { get; init; } = "";
    public bool IsShort { get; init; }
}

/// <summary>구독의 순수 로직 (주소 정리, 목록 해석, 새 영상 고르기).</summary>
public static class SubCore
{
    public const int ChannelRecent = 30;    // 채널은 최근 영상 이 만큼만 확인
    public const int SeenLimit = 5000;      // 구독마다 기억하는 영상 ID 최대 개수
    public const int RecentCount = 5;
    public static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(120);
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(3);   // 구독 사이 간격 (요청 과다 방지)

    private static readonly string[] ChannelTabs = { "videos", "shorts", "streams", "playlists", "featured", "live", "community", "releases" };
    private static readonly Regex ChannelRe = new(@"^/(@[^/]+|channel/[^/]+|c/[^/]+|user/[^/]+)(/.*)?$");

    /// <summary>구독할 수 있는 주소인지: ("channel" | "playlist" | null, 정리된 주소). 채널은 /videos 탭으로 맞춘다.</summary>
    public static (string? Kind, string Url) ClassifyUrl(string? url)
    {
        url = (url ?? "").Trim();
        if (url.Length == 0) return (null, url);
        if (!Regex.IsMatch(url, "^https?://")) url = "https://" + url;
        // urlparse 처럼 글자 그대로 나눈다 (퍼센트 인코딩을 풀지 않음)
        var rest = Regex.Replace(url, "^https?://", "", RegexOptions.IgnoreCase);
        int cut = rest.IndexOfAny(new[] { '/', '?', '#' });
        var netloc = cut < 0 ? rest : rest[..cut];
        rest = cut < 0 ? "" : rest[cut..];
        var frag = rest.IndexOf('#');
        if (frag >= 0) rest = rest[..frag];
        var q = rest.IndexOf('?');
        var path = q < 0 ? rest : rest[..q];
        var query = q < 0 ? "" : rest[(q + 1)..];
        var host = netloc.Contains('@') ? netloc[(netloc.LastIndexOf('@') + 1)..] : netloc;
        if (host.Contains(':')) host = host[..host.IndexOf(':')];
        host = host.ToLowerInvariant();
        if (!(host == "youtube.com" || host.EndsWith(".youtube.com", StringComparison.Ordinal))) return (null, url);
        var lst = QueryParam(query, "list");
        if (lst.Length > 0 && path is "/playlist" or "/watch")
        {
            if (lst.StartsWith("RD") || lst.StartsWith("UL") || lst.StartsWith("LL") || lst.StartsWith("WL"))
                return (null, url);   // 믹스·좋아요·나중에 볼 동영상은 구독 대상이 아님
            return ("playlist", $"https://www.youtube.com/playlist?list={lst}");
        }
        var trimmed = path.TrimEnd('/');
        var m = ChannelRe.Match(trimmed.Length > 0 ? trimmed : "/");
        if (m.Success)
        {
            var b = m.Groups[1].Value;
            var tail = m.Groups[2].Value.Trim('/');
            var tab = tail.Length > 0 ? tail.Split('/')[0] : "";
            if (!ChannelTabs.Contains(tab) || tab is "featured" or "playlists" or "community" or "releases") tab = "videos";
            return ("channel", $"https://www.youtube.com/{b}/{tab}");
        }
        return (null, url);
    }

    private static string QueryParam(string query, string name)
    {
        foreach (var part in query.TrimStart('?').Split('&'))
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2 && kv[0] == name && kv[1].Length > 0) return Uri.UnescapeDataString(kv[1].Replace('+', ' '));
        }
        return "";
    }

    /// <summary>yt-dlp -J --flat-playlist 결과 → (이름, 영상 목록). 비공개·삭제 영상은 뺀다.</summary>
    public static (string Title, List<FoundEntry> Entries) ParseEntries(JsonObject data)
    {
        var title = J.First(data, "title", "channel", "uploader");
        // 채널 이름은 "OOO - Videos" 처럼 탭 이름이 붙어 온다
        title = Regex.Replace(title, @"\s+-\s+(Videos|Shorts|Live|Streams)$", "");
        var outList = new List<FoundEntry>();
        foreach (var raw in J.Objects(data, "entries"))
        {
            if (J.Str(raw, "_type") == "playlist") continue;   // 탭 목록이 온 경우는 건너뜀
            var vid = J.Str(raw, "id");
            var name = J.Str(raw, "title");
            if (vid.Length == 0 || MediaInfo.IsUnavailableTitle(name)) continue;
            if (MediaInfo.UnavailableAvailability.Contains(J.Str(raw, "availability"))) continue;
            var url = MediaInfo.EntryUrl(raw);
            outList.Add(new FoundEntry
            {
                Id = vid, Url = url, Title = name.Length > 0 ? name : vid, Duration = J.Num(raw, "duration"),
                Thumbnail = MediaInfo.PickThumbnail(raw), LiveStatus = J.Str(raw, "live_status"),
                IsShort = url.Contains("/shorts/"),
            });
        }
        return (title, outList);
    }

    /// <summary>
    /// 이번에 받을 영상을 고르고, 본 영상 ID 를 기록한다 (sub 이 바뀜).
    /// entries 는 채널이면 최신순, 재생목록이면 재생목록 순서.
    /// </summary>
    public static List<FoundEntry> SelectNew(Subscription sub, List<FoundEntry> entries)
    {
        bool Wanted(FoundEntry e)
        {
            if (sub.SkipShorts && e.IsShort) return false;
            if (e.LiveStatus is "is_upcoming" or "is_live") return false;   // 아직 받을 수 없음
            if (sub.SkipLive && e.LiveStatus is "was_live" or "post_live") return false;
            return true;
        }

        var seen = sub.Seen.ToHashSet();
        var order = new Dictionary<string, int>();
        for (int i = 0; i < entries.Count; i++) order.TryAdd(entries[i].Id, i);
        var fresh = entries.Where(e => !seen.Contains(e.Id)).ToList();
        List<FoundEntry> picked;
        if (!sub.Initialized)
        {
            sub.Initialized = true;
            if (sub.Initial == Subscription.InitialAll) picked = fresh.Where(Wanted).ToList();
            else if (sub.Initial == Subscription.InitialRecent)
            {
                var ordered = sub.Kind == "channel" ? fresh : Enumerable.Reverse(fresh).ToList();   // 재생목록은 끝이 최근
                picked = ordered.Where(Wanted).Take(RecentCount).ToList();
            }
            else picked = new();
        }
        else picked = fresh.Where(Wanted).ToList();
        // 고르지 않은 것도 '본 것'으로 기록 (단, 아직 시작 안 한 라이브는 다음에 다시 본다)
        sub.MarkSeen(fresh.Where(e => e.LiveStatus is not ("is_upcoming" or "is_live")).Select(e => e.Id));
        // 오래된 것부터 받도록: 채널은 최신순으로 오니 거꾸로, 재생목록은 원래 순서대로
        picked = sub.Kind == "channel"
            ? picked.OrderByDescending(e => order[e.Id]).ToList()
            : picked.OrderBy(e => order[e.Id]).ToList();
        return picked;
    }

    public static List<string> CheckArgs(Subscription sub, string? cookiesBrowser = "", Deps? deps = null)
    {
        var args = new List<string>
        {
            "--ignore-config", "--color", "never", "--encoding", "utf-8",
            "-J", "--flat-playlist", "--yes-playlist", "--ignore-errors",
        };
        if (sub.Kind == "channel") args.AddRange(new[] { "--playlist-end", ChannelRecent.ToString() });
        args.AddRange(DownloadOptions.CommonArgs(cookiesBrowser, deps));
        args.AddRange(new[] { "--", sub.Url });
        return args;
    }
}

/// <summary>구독 목록 (subscriptions.json).</summary>
public sealed class SubscriptionStore
{
    private readonly string _path = Path.Combine(Paths.DataDir(), "subscriptions.json");
    public List<Subscription> Items { get; private set; } = new();

    public SubscriptionStore() => Load();

    public void Load()
    {
        Items = new();
        try
        {
            if (JsonNode.Parse(File.ReadAllText(_path)) is not JsonArray arr) return;
            foreach (var o in arr.OfType<JsonObject>())
                if (J.Str(o, "url").Length > 0) Items.Add(Subscription.FromJson(o));
        }
        catch (Exception) { Items = new(); }
    }

    public void Save()
    {
        var arr = new JsonArray();
        foreach (var s in Items) arr.Add(s.ToJson());
        try { Paths.WriteAtomic(_path, arr.ToJsonString(Settings.WriteOptions)); }
        catch (Exception) { }
    }

    public Subscription? Get(string id) => Items.FirstOrDefault(s => s.Id == id);

    public Subscription? FindUrl(string url)
    {
        var norm = SubCore.ClassifyUrl(url).Url;
        return Items.FirstOrDefault(s => s.Url == norm);
    }

    public void Add(Subscription sub)
    {
        Items.Add(sub);
        Save();
    }

    public void Remove(string id)
    {
        Items.RemoveAll(s => s.Id == id);
        Save();
    }
}

/// <summary>구독을 하나씩 차례로 확인한다. 새 영상은 Found 로 알린다 (화면 스레드에서 쓴다).</summary>
public sealed class SubscriptionChecker
{
    public event Action<Subscription, List<FoundEntry>>? Found;
    public event Action<Subscription, bool, string>? Checked;
    public event Action? Started;
    public event Action? FinishedAll;

    public SubscriptionStore Store { get; }
    private readonly Func<Deps?> _deps;
    private readonly Func<string> _cookies;
    private readonly List<string> _pending = new();
    private Subscription? _current;
    private bool _running;
    private CancellationTokenSource _cts = new();

    public SubscriptionChecker(SubscriptionStore store, Func<Deps?> deps, Func<string> cookies)
    {
        Store = store;
        _deps = deps;
        _cookies = cookies;
    }

    public bool Busy => _running || _pending.Count > 0;

    public bool IsChecking(string id) => _current?.Id == id || _pending.Contains(id);

    /// <summary>subs 를 확인 대기열에 넣는다 (이미 있으면 무시).</summary>
    public void Check(IEnumerable<Subscription> subs)
    {
        foreach (var s in subs)
            if (!_pending.Contains(s.Id) && _current?.Id != s.Id) _pending.Add(s.Id);
        if (!_running && _pending.Count > 0) _ = RunAsync();
    }

    public void CheckEnabled() => Check(Store.Items.Where(s => s.Enabled).ToList());

    public void Stop()
    {
        _pending.Clear();
        _cts.Cancel();
        _cts = new CancellationTokenSource();
    }

    private async Task RunAsync()
    {
        _running = true;
        var ct = _cts.Token;
        Started?.Invoke();
        try
        {
            bool first = true;
            while (_pending.Count > 0 && !ct.IsCancellationRequested)
            {
                var sub = Store.Get(_pending[0]);
                _pending.RemoveAt(0);
                if (sub == null) continue;
                if (!first)
                {
                    try { await Task.Delay(SubCore.Gap, ct); }
                    catch (OperationCanceledException) { break; }
                }
                first = false;
                _current = sub;
                Checked?.Invoke(sub, true, "");   // 화면에 '확인 중' 표시
                await CheckOneAsync(sub, ct);
                _current = null;
            }
        }
        finally
        {
            _current = null;
            _running = false;
            FinishedAll?.Invoke();
        }
    }

    private async Task CheckOneAsync(Subscription sub, CancellationToken ct)
    {
        var deps = _deps();
        if (deps == null || !deps.YtDlp.Ok)
        {
            Done(sub, false, T("yt-dlp가 설치되어 있지 않아요. [도구 상태]에서 설치해 주세요."));
            return;
        }
        ProcResult r;
        try
        {
            r = await Proc.RunAsync(deps.YtDlp.Path!, SubCore.CheckArgs(sub, _cookies(), deps), SubCore.CheckTimeout, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (r.FailedToStart)
        {
            Done(sub, false, T("yt-dlp를 실행하지 못했어요. [도구 상태]에서 다시 설치해 주세요."));
            return;
        }
        if (r.TimedOut)
        {
            Done(sub, false, T("확인하는 데 너무 오래 걸려서 다음에 다시 확인해요."));
            return;
        }
        JsonObject? data = null;
        foreach (var line in Proc.JsonLinesFromEnd(r.StdOut))
        {
            try { data = JsonNode.Parse(line) as JsonObject; }
            catch (JsonException) { continue; }
            if (data != null) break;
        }
        if (data == null)
        {
            Done(sub, false, r.StdErr.Trim().Length > 0 ? Errors.Explain(r.StdErr) : T("정보를 읽지 못했어요."));
            return;
        }
        var (title, entries) = SubCore.ParseEntries(data);
        if (title.Length > 0 && sub.Title.Length == 0) sub.Title = title;
        if (sub.Folder.Length == 0) sub.Folder = sub.Title;
        var fresh = SubCore.SelectNew(sub, entries);
        sub.LastNew = fresh.Count;
        Done(sub, true, "", fresh);
    }

    private void Done(Subscription sub, bool ok, string message, List<FoundEntry>? fresh = null)
    {
        sub.LastChecked = Utils.NowIso();
        sub.LastError = ok ? "" : message;
        Store.Save();
        if (ok && fresh is { Count: > 0 }) Found?.Invoke(sub, fresh);
        Checked?.Invoke(sub, ok, message);
    }
}
