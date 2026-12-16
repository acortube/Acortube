using System.IO.Compression;
using System.Text.Json.Nodes;

namespace Acortube.Tests;

/// <summary>구독 자동 백업 (파이썬판 test_subscriptions.py).</summary>
[Collection("global")]
public class SubscriptionTests
{
    [Fact]
    public void ClassifyChannelUrls()
    {
        Assert.Equal(("channel", "https://www.youtube.com/@ajr/videos"), SubCore.ClassifyUrl("https://www.youtube.com/@ajr"));
        Assert.Equal(("channel", "https://www.youtube.com/@ajr/videos"), SubCore.ClassifyUrl("youtube.com/@ajr/featured"));
        Assert.Equal(("channel", "https://www.youtube.com/@ajr/shorts"), SubCore.ClassifyUrl("https://m.youtube.com/@ajr/shorts"));
        Assert.Equal(("channel", "https://www.youtube.com/channel/UC123/videos"), SubCore.ClassifyUrl("https://www.youtube.com/channel/UC123/"));
    }

    [Fact]
    public void ClassifyPlaylistAndOthers()
    {
        Assert.Equal(("playlist", "https://www.youtube.com/playlist?list=PLabc"),
            SubCore.ClassifyUrl("https://www.youtube.com/playlist?list=PLabc&si=x"));
        Assert.Equal("playlist", SubCore.ClassifyUrl("https://www.youtube.com/watch?v=abc&list=PLxyz").Kind);
        Assert.Null(SubCore.ClassifyUrl("https://www.youtube.com/watch?v=abc").Kind);          // 영상 하나
        Assert.Null(SubCore.ClassifyUrl("https://www.youtube.com/watch?v=abc&list=RDabc").Kind);  // 믹스
        Assert.Null(SubCore.ClassifyUrl("https://youtu.be/abc").Kind);
        Assert.Null(SubCore.ClassifyUrl("https://example.com/@x").Kind);
    }

    private static FoundEntry E(int i, bool isShort = false, string live = "") => new()
    {
        Id = $"v{i}", Url = $"https://www.youtube.com/watch?v=v{i}", Title = $"T{i}", IsShort = isShort, LiveStatus = live,
    };

    private static List<FoundEntry> L(params FoundEntry[] e) => e.ToList();

    [Fact]
    public void FirstCheckFutureOnlyMarksEverythingSeen()
    {
        var sub = new Subscription { Url = "u", Kind = "channel", Initial = Subscription.InitialFuture };
        Assert.Empty(SubCore.SelectNew(sub, L(E(3), E(2), E(1))));
        Assert.Equal(new[] { "v1", "v2", "v3" }, sub.Seen.Order());
        Assert.True(sub.Initialized);
        // 다음 확인: 새로 올라온 것만, 최신순으로 와도 오래된 것부터
        Assert.Equal(new[] { "v4", "v5" }, SubCore.SelectNew(sub, L(E(5), E(4), E(3), E(2))).Select(e => e.Id));
        Assert.Empty(SubCore.SelectNew(sub, L(E(5), E(4))));   // 두 번 받지 않음
    }

    [Fact]
    public void FirstCheckRecentAndAll()
    {
        var ch = new Subscription { Url = "u", Kind = "channel", Initial = Subscription.InitialRecent };
        var newestFirst = Enumerable.Range(1, 10).Reverse().Select(i => E(i)).ToList();
        Assert.Equal(new[] { "v6", "v7", "v8", "v9", "v10" }, SubCore.SelectNew(ch, newestFirst).Select(e => e.Id));
        var pl = new Subscription { Url = "u", Kind = "playlist", Initial = Subscription.InitialRecent };
        var oldestFirst = Enumerable.Range(1, 10).Select(i => E(i)).ToList();
        Assert.Equal(new[] { "v6", "v7", "v8", "v9", "v10" }, SubCore.SelectNew(pl, oldestFirst).Select(e => e.Id));
        var all = new Subscription { Url = "u", Kind = "playlist", Initial = Subscription.InitialAll };
        Assert.Equal(10, SubCore.SelectNew(all, oldestFirst).Count);
    }

    [Fact]
    public void FiltersShortsAndLive()
    {
        var sub = new Subscription { Url = "u", Kind = "channel", Initialized = true };
        var entries = L(E(1, isShort: true), E(2, live: "was_live"), E(3, live: "is_upcoming"), E(4));
        Assert.Equal(new[] { "v4" }, SubCore.SelectNew(sub, entries).Select(e => e.Id));
        Assert.DoesNotContain("v3", sub.Seen);   // 예정된 라이브는 다음에 다시 본다
        Assert.Subset(sub.Seen.ToHashSet(), new HashSet<string> { "v1", "v2", "v4" });
        var keep = new Subscription { Url = "u", Kind = "channel", Initialized = true, SkipShorts = false, SkipLive = false };
        Assert.Equal(new[] { "v1", "v2", "v4" }, SubCore.SelectNew(keep, entries).Select(e => e.Id).Order());
    }

    [Fact]
    public void SeenIsCapped()
    {
        var sub = new Subscription { Url = "u", Kind = "channel" };
        sub.MarkSeen(Enumerable.Range(0, SubCore.SeenLimit + 50).Select(i => $"x{i}"));
        Assert.Equal(SubCore.SeenLimit, sub.Seen.Count);
        Assert.Equal($"x{SubCore.SeenLimit + 49}", sub.Seen[^1]);
    }

    [Fact]
    public void ParseEntriesSkipsPrivateAndCleansTitle()
    {
        var data = JsonNode.Parse("""
        {"title": "AJR - Videos", "entries": [
          {"id": "a", "title": "Song", "url": "https://www.youtube.com/watch?v=a"},
          {"id": "b", "title": "[Private video]"},
          {"id": "c", "title": "Short", "url": "https://www.youtube.com/shorts/c"},
          {"_type": "playlist", "id": "tab"}]}
        """)!.AsObject();
        var (title, entries) = SubCore.ParseEntries(data);
        Assert.Equal("AJR", title);
        Assert.Equal(new[] { "a", "c" }, entries.Select(e => e.Id));
        Assert.True(entries[1].IsShort);
    }

    [Fact]
    public void StoreRoundtrip()
    {
        var store = new SubscriptionStore();
        var sub = new Subscription
        {
            Url = "https://www.youtube.com/@x/videos", Kind = "channel", Title = "X",
            Options = new JsonObject { ["mode"] = "audio" },
        };
        store.Add(sub);
        var again = new SubscriptionStore();
        var got = again.Get(sub.Id);
        Assert.NotNull(got);
        Assert.Equal("X", got!.Title);
        Assert.Equal("""{"mode":"audio"}""", got.Options.ToJsonString());
        Assert.NotNull(again.FindUrl("https://www.youtube.com/@x"));
        again.Remove(sub.Id);
        Assert.Null(new SubscriptionStore().Get(sub.Id));
    }

    [Fact]
    public void ReadsPythonSavedFile()
    {
        // 파이썬판 0.3.0 이 저장한 모양 그대로
        var o = JsonNode.Parse("""
        {"url": "https://www.youtube.com/@p/videos", "kind": "channel", "title": "P", "folder": "P",
         "options": {"mode": "video", "max_height": 0}, "enabled": true, "initial": "future", "initialized": true,
         "skip_shorts": true, "skip_live": true, "seen": ["a", "b"], "id": "abc123def456",
         "created": "2026-12-13T22:24:41", "last_checked": "2026-12-13T22:24:43", "last_new": 0, "last_error": ""}
        """)!.AsObject();
        var s = Subscription.FromJson(o);
        Assert.Equal("abc123def456", s.Id);
        Assert.Equal(new[] { "a", "b" }, s.Seen);
        Assert.True(s.Initialized);
        Assert.Equal(o.ToJsonString(), s.ToJson().ToJsonString());
    }

    /// <summary>-J 결과로 payload 를 내보내는 가짜 yt-dlp.</summary>
    private static string FakeYtdlp(string dir, string payload)
    {
        var json = Path.Combine(dir, "payload.json");
        File.WriteAllText(json, JsonNode.Parse(payload)!.ToJsonString() + "\n");   // yt-dlp -J 처럼 한 줄
        if (OperatingSystem.IsWindows())
        {
            var exe = Path.Combine(dir, "fake_ytdlp.cmd");
            File.WriteAllText(exe, $"@type \"{json}\"\r\n");
            return exe;
        }
        var sh = Path.Combine(dir, "fake_ytdlp");
        File.WriteAllText(sh, $"#!/bin/sh\ncat '{json}'\n");
        File.SetUnixFileMode(sh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return sh;
    }

    [Fact]
    public async Task CheckerFindsNewVideos()
    {
        var tmp = TestSetup.TempDir();
        var payload = """
        {"title": "Chan - Videos", "entries": [
          {"id": "n2", "title": "New 2", "url": "https://www.youtube.com/watch?v=n2"},
          {"id": "n1", "title": "New 1", "url": "https://www.youtube.com/watch?v=n1"},
          {"id": "old", "title": "Old", "url": "https://www.youtube.com/watch?v=old"}]}
        """;
        var deps = new Deps { YtDlp = new Tool("yt-dlp", FakeYtdlp(tmp, payload)) { Version = "2026.10.26" } };
        var store = new SubscriptionStore();
        var sub = new Subscription
        {
            Url = "https://www.youtube.com/@chan/videos", Kind = "channel", Initialized = true, Seen = new() { "old" },
        };
        store.Add(sub);

        var found = new List<(string, List<string>)>();
        var checkedList = new List<(bool, string)>();
        var checker = new SubscriptionChecker(store, () => deps, () => "");
        checker.Found += (s, n) => found.Add((s.Id, n.Select(e => e.Id).ToList()));
        checker.Checked += (s, ok, msg) => { if (msg.Length > 0 || ok) checkedList.Add((ok, msg)); };
        var done = new TaskCompletionSource();
        checker.FinishedAll += () => done.TrySetResult();
        checker.Check(new[] { sub });
        var finished = await Task.WhenAny(done.Task, Task.Delay(20000));
        checker.Stop();

        Assert.Same(done.Task, finished);
        Assert.Contains(checkedList, c => c.Item1);
        Assert.Equal(new[] { (sub.Id, new List<string> { "n1", "n2" }) }.Select(x => (x.Item1, string.Join(",", x.Item2))),
            found.Select(x => (x.Item1, string.Join(",", x.Item2))));
        var saved = new SubscriptionStore().Get(sub.Id)!;
        Assert.Equal("Chan", saved.Title);
        Assert.Equal("Chan", saved.Folder);
        Assert.Subset(saved.Seen.ToHashSet(), new HashSet<string> { "n1", "n2", "old" });
        Assert.NotEmpty(saved.LastChecked);
        Assert.Equal(2, saved.LastNew);
    }
}

/// <summary>데이터 폴더 이름 변경 (TubeGet → Acortube), 파이썬판 test_rename.py.</summary>
public class MigrationTests
{
    private const string OurSettings = """{"download_dir": "C:/x", "filename_template": "%(title)s.%(ext)s", "mode": "video"}""";

    [Fact]
    public void OldFolderIsMoved()
    {
        var root = TestSetup.TempDir();
        string old = Path.Combine(root, "TubeGet"), @new = Path.Combine(root, "Acortube");
        Directory.CreateDirectory(Path.Combine(old, "bin"));
        File.WriteAllText(Path.Combine(old, "settings.json"), OurSettings);
        Assert.Equal(@new, Paths.Migrate(old, @new));
        Assert.Equal(OurSettings, File.ReadAllText(Path.Combine(@new, "settings.json")));
        Assert.True(Directory.Exists(Path.Combine(@new, "bin")));
        Assert.False(Directory.Exists(old));
        Assert.Equal(@new, Paths.Migrate(old, @new));
    }

    [Fact]
    public void NewInstallUsesNewFolder()
    {
        var root = TestSetup.TempDir();
        Assert.Equal(Path.Combine(root, "Acortube"), Paths.Migrate(Path.Combine(root, "TubeGet"), Path.Combine(root, "Acortube")));
    }

    [Fact]
    public void ExistingNewFolderWins()
    {
        var root = TestSetup.TempDir();
        string old = Path.Combine(root, "TubeGet"), @new = Path.Combine(root, "Acortube");
        Directory.CreateDirectory(old);
        Directory.CreateDirectory(@new);
        Assert.Equal(@new, Paths.Migrate(old, @new));
        Assert.True(Directory.Exists(old));
    }

    [Fact]
    public void OtherProgramsFolderIsLeftAlone()
    {
        var root = TestSetup.TempDir();
        string old = Path.Combine(root, "TubeGet"), @new = Path.Combine(root, "Acortube");
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "settings.json"), """{"theme": "light", "server": "x"}""");
        File.WriteAllBytes(Path.Combine(old, "other.db"), new byte[] { 1 });
        Assert.Equal(@new, Paths.Migrate(old, @new));
        Assert.True(File.Exists(Path.Combine(old, "other.db")));
    }
}

/// <summary>macOS 도구 설치 주소와 여러 파일짜리 설치, 파이썬판 test_macos.py.</summary>
public class InstallerTests
{
    [Fact]
    public void MacFfmpegSpecAppleSilicon()
    {
        var spec = Deps.DownloadSpecFor("ffmpeg", "mac", "arm64")!;
        Assert.EndsWith("/macos/arm64/release/ffmpeg.zip", spec.Url);
        Assert.Equal(new[] { "ffmpeg" }, spec.Members);
        Assert.EndsWith("/macos/arm64/release/ffprobe.zip", spec.Extra![0].Url);
        Assert.Equal(new[] { "ffprobe" }, spec.Extra[0].Members);
    }

    [Fact]
    public void MacFfmpegSpecIntel()
    {
        var spec = Deps.DownloadSpecFor("ffmpeg", "mac", "x64")!;
        Assert.Contains("/macos/amd64/", spec.Url);
        Assert.Contains("/macos/amd64/", spec.Extra![0].Url);
    }

    [Fact]
    public void OtherToolSpecs()
    {
        Assert.EndsWith("/yt-dlp_macos", Deps.DownloadSpecFor("yt-dlp", "mac", "arm64")!.Url);
        Assert.EndsWith("deno-aarch64-apple-darwin.zip", Deps.DownloadSpecFor("deno", "mac", "arm64")!.Url);
        Assert.Equal(new[] { "deno" }, Deps.DownloadSpecFor("deno", "mac", "arm64")!.Members);
        Assert.Equal(new[] { "deno.exe" }, Deps.DownloadSpecFor("deno", "windows", "x64")!.Members);
        Assert.Equal(new[] { "ffmpeg.exe", "ffprobe.exe" }, Deps.DownloadSpecFor("ffmpeg", "windows", "x64")!.Members);
        var lx = Deps.DownloadSpecFor("ffmpeg", "linux", "x64")!;
        Assert.EndsWith("/ffmpeg-master-latest-linux64-gpl.tar.xz", lx.Url);
        Assert.Equal("tar.xz", lx.Archive);
        Assert.Equal(new[] { "ffmpeg", "ffprobe" }, lx.Members);
        Assert.EndsWith("/ffmpeg-master-latest-linuxarm64-gpl.tar.xz", Deps.DownloadSpecFor("ffmpeg", "linux", "arm64")!.Url);
    }

    private static string Zip(string path, string name, byte[] data)
    {
        using (var zf = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var s = zf.CreateEntry(name).Open();
            s.Write(data);
        }
        return new Uri(path).AbsoluteUri;
    }

    [Fact]
    public async Task InstallFromTarXz()
    {
        // 리눅스 ffmpeg 압축과 같은 모양: 폴더/bin/ffmpeg-t, 폴더/bin/ffprobe-t
        var tmp = TestSetup.TempDir();
        var src = Path.Combine(tmp, "src");
        var bin = Path.Combine(src, "ffmpeg-master-latest-linux64-gpl", "bin");
        Directory.CreateDirectory(bin);
        File.WriteAllText(Path.Combine(bin, "ffmpeg-t"), "ff");
        File.WriteAllText(Path.Combine(bin, "ffprobe-t"), "fp");
        File.WriteAllText(Path.Combine(src, "ffmpeg-master-latest-linux64-gpl", "LICENSE.txt"), "x");
        var archive = Path.Combine(tmp, "ffmpeg.tar.xz");
        var psi = new System.Diagnostics.ProcessStartInfo("tar") { UseShellExecute = false };
        foreach (var a in new[] { "-cJf", archive, "-C", src, "ffmpeg-master-latest-linux64-gpl" }) psi.ArgumentList.Add(a);
        using (var p = System.Diagnostics.Process.Start(psi)!) { p.WaitForExit(); Assert.Equal(0, p.ExitCode); }

        var inst = new DepInstaller(new[] { "ffmpeg" });
        await inst.InstallPartAsync("ffmpeg", new DownloadSpec(new Uri(archive).AbsoluteUri, "tar.xz", new[] { "ffmpeg-t", "ffprobe-t" }));
        Assert.Equal("ff", File.ReadAllText(Path.Combine(Paths.BinDir(), "ffmpeg-t")));
        Assert.Equal("fp", File.ReadAllText(Path.Combine(Paths.BinDir(), "ffprobe-t")));
        Assert.False(File.Exists(Path.Combine(Paths.BinDir(), "LICENSE.txt")));
    }

    [Fact]
    public async Task InstallWithExtraParts()
    {
        var tmp = TestSetup.TempDir();
        var a = Zip(Path.Combine(tmp, "ffmpeg.zip"), "ffmpeg-x", "ff"u8.ToArray());
        var b = Zip(Path.Combine(tmp, "ffprobe.zip"), "sub/ffprobe-x", "fp"u8.ToArray());
        var spec = new DownloadSpec(a, "zip", new[] { "ffmpeg-x" }, Extra: new[] { new DownloadSpec(b, "zip", new[] { "ffprobe-x" }) });
        var inst = new DepInstaller(new[] { "ffmpeg" });
        foreach (var part in new[] { spec }.Concat(spec.Extra!)) await inst.InstallPartAsync("ffmpeg", part);
        Assert.Equal("ff", File.ReadAllText(Path.Combine(Paths.BinDir(), "ffmpeg-x")));
        Assert.Equal("fp", File.ReadAllText(Path.Combine(Paths.BinDir(), "ffprobe-x")));
    }
}
