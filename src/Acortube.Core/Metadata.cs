using System.Text.Json.Nodes;
using static Acortube.Core.I18n;

namespace Acortube.Core;

public sealed class Entry
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Url { get; init; } = "";
    public double? Duration { get; init; }
    public string Uploader { get; init; } = "";
    public string? Thumbnail { get; init; }
    public bool Available { get; init; } = true;
}

/// <summary>`yt-dlp -J --flat-playlist` 결과(JSON) 해석.</summary>
public sealed class MediaInfo
{
    public string Kind { get; set; } = "video";       // "video" | "playlist"
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Uploader { get; set; } = "";
    public double? Duration { get; set; }
    public string? Thumbnail { get; set; }
    public string Url { get; set; } = "";
    public bool IsLive { get; set; }
    public List<int> Heights { get; set; } = new();
    public Dictionary<int, long> SizeByHeight { get; set; } = new();
    public long? AudioSize { get; set; }
    public List<Entry> Entries { get; set; } = new();
    /// <summary>채널 주소처럼 탭 목록만 온 경우</summary>
    public bool NestedTabs { get; set; }
    public string Track { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public int? ReleaseYear { get; set; }
    public string UploadDate { get; set; } = "";
    /// <summary>올린 자막: 코드 → 이름 (순서 유지)</summary>
    public List<KeyValuePair<string, string>> Subtitles { get; set; } = new();
    /// <summary>자동 생성 자막: 코드 → 이름</summary>
    public List<KeyValuePair<string, string>> AutoCaptions { get; set; } = new();
    /// <summary>음성 트랙(더빙): 언어 코드 → 설명 ("original" / "dubbed" / "")</summary>
    public List<KeyValuePair<string, string>> Dubs { get; set; } = new();
    public string DubOriginal { get; set; } = "";

    /// <summary>대략적인 파일 크기 (영상 + 음성).</summary>
    public long? EstimatedSize(int height, string mode = "video")
    {
        if (mode == "audio") return AudioSize;
        if (SizeByHeight.Count == 0) return null;
        int h;
        if (height > 0)
        {
            var cands = SizeByHeight.Keys.Where(x => x <= height).ToList();
            h = cands.Count > 0 ? cands.Max() : SizeByHeight.Keys.Min();
        }
        else h = SizeByHeight.Keys.Max();
        if (!SizeByHeight.TryGetValue(h, out var v)) return null;
        return v + (AudioSize ?? 0);
    }

    private static readonly HashSet<string> UnavailableTitles = new() { "[private video]", "[deleted video]", "[unavailable video]" };
    internal static readonly HashSet<string> UnavailableAvailability = new() { "private", "needs_auth", "premium_only", "subscriber_only" };

    internal static bool IsUnavailableTitle(string title) => UnavailableTitles.Contains(title.Trim().ToLowerInvariant());

    /// <summary>JPEG 를 우선해서 적당히 큰 썸네일 고르기.</summary>
    public static string? PickThumbnail(JsonObject data)
    {
        string? best = null;
        (bool, double, double)? bestKey = null;
        foreach (var t in J.Objects(data, "thumbnails"))
        {
            var url = J.Str(t, "url");
            if (url.Length == 0) continue;
            bool isJpg = url.Split('?')[0].ToLowerInvariant().Contains(".jpg");
            double width = J.Num(t, "width") ?? 0;
            // 너무 큰 것(maxres)보다 640 근처가 로딩이 빠름
            double sizeScore = width != 0 ? -Math.Abs(width - 480) : -1000;
            var key = (isJpg, sizeScore, J.Num(t, "preference") ?? 0);
            if (bestKey == null || Compare(key, bestKey.Value) > 0)
            {
                best = url;
                bestKey = key;
            }
        }
        return best ?? J.StrOrNull(data, "thumbnail");
    }

    private static int Compare((bool, double, double) a, (bool, double, double) b)
    {
        int c = a.Item1.CompareTo(b.Item1);
        if (c != 0) return c;
        c = a.Item2.CompareTo(b.Item2);
        return c != 0 ? c : a.Item3.CompareTo(b.Item3);
    }

    public static string EntryUrl(JsonObject e)
    {
        var url = J.First(e, "url", "webpage_url");
        var ie = J.Str(e, "ie_key").ToLowerInvariant();
        var vid = J.Str(e, "id");
        if ((url.Length == 0 || !url.StartsWith("http", StringComparison.Ordinal)) && vid.Length > 0 && ie is "youtube" or "")
            url = $"https://www.youtube.com/watch?v={vid}";
        return url;
    }

    private static List<KeyValuePair<string, string>> SubNames(JsonNode? raw)
    {
        var outList = new List<KeyValuePair<string, string>>();
        if (raw is not JsonObject o) return outList;
        foreach (var (code, fmts) in o)
        {
            if (string.IsNullOrEmpty(code) || code == "live_chat" || fmts is not JsonArray arr || arr.Count == 0) continue;
            var name = "";
            foreach (var f in arr.OfType<JsonObject>())
            {
                var n = J.Str(f, "name");
                if (n.Length > 0) { name = n; break; }
            }
            outList.Add(new(code, name));
        }
        return outList;
    }

    public static MediaInfo Parse(JsonNode? node)
    {
        if (node is not JsonObject data) throw new FormatException(T("잘못된 정보 형식"));
        var type = J.Str(data, "_type");
        if (type is "playlist" or "multi_video")
        {
            var info = new MediaInfo
            {
                Kind = "playlist",
                Id = J.Str(data, "id"),
                Title = J.First(data, "title", "id") is { Length: > 0 } t ? t : T("재생목록"),
                Uploader = J.First(data, "uploader", "channel"),
                Thumbnail = PickThumbnail(data),
                Url = J.First(data, "webpage_url", "original_url"),
            };
            int tabs = 0;
            foreach (var raw in J.Objects(data, "entries"))
            {
                var ie = J.Str(raw, "ie_key").ToLowerInvariant();
                if (J.Str(raw, "_type") == "playlist" || ie == "youtubetab")
                {
                    tabs++;
                    continue;
                }
                var title = J.First(raw, "title", "id");
                if (title.Length == 0) title = T("(제목 없음)");
                var url = EntryUrl(raw);
                if (url.Length == 0) continue;
                info.Entries.Add(new Entry
                {
                    Id = J.Str(raw, "id"),
                    Title = title,
                    Url = url,
                    Duration = J.Num(raw, "duration"),
                    Uploader = J.First(raw, "uploader", "channel"),
                    Thumbnail = PickThumbnail(raw),
                    Available = !IsUnavailableTitle(title) && !UnavailableAvailability.Contains(J.Str(raw, "availability")),
                });
            }
            info.NestedTabs = tabs > 0 && info.Entries.Count == 0;
            if (info.Thumbnail == null && info.Entries.Count > 0) info.Thumbnail = info.Entries[0].Thumbnail;
            return info;
        }

        var liveStatus = J.Str(data, "live_status");
        var v = new MediaInfo
        {
            Kind = "video",
            Id = J.Str(data, "id"),
            Title = J.First(data, "title", "id") is { Length: > 0 } vt ? vt : T("(제목 없음)"),
            Uploader = J.First(data, "uploader", "channel"),
            Duration = J.Num(data, "duration"),
            Thumbnail = PickThumbnail(data),
            Url = J.First(data, "webpage_url", "original_url"),
            IsLive = J.Truthy(data, "is_live") || liveStatus is "is_live" or "is_upcoming",
            Track = J.Str(data, "track"),
            Artist = J.First(data, "artist", "creator"),
            Album = J.Str(data, "album"),
            ReleaseYear = J.Int(data, "release_year"),
            UploadDate = J.Str(data, "upload_date"),
        };

        var heights = new HashSet<int>();
        var sizes = new Dictionary<int, long>();
        long? audioBest = null;
        var dubs = new List<KeyValuePair<string, string>>();
        void SetDub(string lang, string value, bool overwrite)
        {
            int i = dubs.FindIndex(d => d.Key == lang);
            if (i < 0) dubs.Add(new(lang, value));
            else if (overwrite) dubs[i] = new(lang, value);
        }
        foreach (var f in J.Objects(data, "formats"))
        {
            if (J.Str(f, "ext") == "mhtml" || J.Str(f, "protocol").StartsWith("mhtml", StringComparison.Ordinal))
                continue;   // 스토리보드
            var vcodec = J.Str(f, "vcodec");
            var acodec = J.Str(f, "acodec");
            var sizeD = J.Num(f, "filesize") is > 0 and var fs ? fs : J.Num(f, "filesize_approx");
            long? size = sizeD is > 0 ? (long)sizeD.Value : null;
            var h = J.Int(f, "height");
            if (vcodec.Length > 0 && vcodec != "none" && h is > 0)
            {
                heights.Add(h.Value);
                if (size != null) sizes[h.Value] = Math.Max(sizes.GetValueOrDefault(h.Value, 0), size.Value);
            }
            else if (vcodec == "none" && acodec.Length > 0 && acodec != "none")
            {
                var lang = J.Str(f, "language");
                if (J.Get(f, "language") is JsonValue lv && lv.TryGetValue<string>(out _) && lang.Length > 0 && lang != "und")
                {
                    var note = J.Str(f, "format_note").ToLowerInvariant();
                    SetDub(lang, note.Contains("dubbed") ? "dubbed" : "", overwrite: false);
                    if (note.Contains("original"))
                    {
                        v.DubOriginal = lang;
                        SetDub(lang, "original", overwrite: true);
                    }
                }
                if (size != null) audioBest = Math.Max(audioBest ?? 0, size.Value);
            }
        }
        // 형식 목록이 없으면(일부 사이트) height 필드라도 사용
        if (heights.Count == 0 && J.Int(data, "height") is { } hh) heights.Add(hh);
        v.Subtitles = SubNames(J.Get(data, "subtitles"));
        v.AutoCaptions = SubNames(J.Get(data, "automatic_captions"));
        v.Heights = heights.OrderByDescending(x => x).ToList();
        v.SizeByHeight = sizes;
        v.AudioSize = audioBest;
        v.Dubs = dubs;
        return v;
    }
}
