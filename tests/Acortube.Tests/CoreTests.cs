using System.Text.Json.Nodes;
using Acortube.UI;

namespace Acortube.Tests;

/// <summary>핵심 로직 (파이썬판 test_core.py 를 옮긴 것).</summary>
[Collection("global")]
public class CoreTests
{
    private static string After(List<string> args, string flag) => args[args.IndexOf(flag) + 1];
    private static Progress P(string line) => ProgressParser.Parse(line)!.Progress!;
    private static MediaInfo Info(string json) => MediaInfo.Parse(JsonNode.Parse(json));

    [Fact]
    public void ProgressBytes()
    {
        var r = ProgressParser.Parse("TGP|downloading|512|1024|NA|2048.5|3|NA|NA|avc1.640028|none")!;
        Assert.Equal("progress", r.Kind);
        var p = r.Progress!;
        Assert.Equal(0.5, p.Fraction);
        Assert.Equal(2048.5, p.Speed);
        Assert.Equal(3, p.Eta);
        Assert.Equal("video", p.StreamKind);
    }

    [Fact]
    public void ProgressEstimateAndFragments()
    {
        var p = P("TGP|downloading|100|NA|400|NA|NA|NA|NA|none|opus");
        Assert.Equal(0.25, p.Fraction);
        Assert.Equal("audio", p.StreamKind);
        p = P("TGP|downloading|NA|NA|NA|NA|NA|3|6|avc1|mp4a");
        Assert.Equal(0.5, p.Fraction);
        Assert.Equal("both", p.StreamKind);
        Assert.Equal(1.0, P("TGP|finished|10|10|NA|NA|NA|NA|NA|NA|NA").Fraction);
    }

    [Fact]
    public void StageAndFileLines()
    {
        Assert.Equal(new ParsedLine("stage", Text: "postprocess"), ProgressParser.Parse("TGS|postprocess"));
        Assert.Equal(new ParsedLine("file", Text: @"C:\Videos\a b [x].mp4"), ProgressParser.Parse(@"TGF|C:\Videos\a b [x].mp4"));
        Assert.Null(ProgressParser.Parse("[download] something"));
    }

    [Fact]
    public void ProgressTmpFilenameWithPipe()
    {
        var p = P(@"TGP|downloading|1|2|NA|NA|NA|NA|NA|avc1|none|C:\v\a|b.f137.mp4.part");
        Assert.Equal(@"C:\v\a|b.f137.mp4.part", p.TmpFilename);
        Assert.Equal(0.5, p.Fraction);
    }

    [Fact]
    public void StreamsLine()
    {
        Assert.Equal(new double?[] { 954476, 177461 }, ProgressParser.Parse("TGR|954476|177461|1131937")!.Streams);
        Assert.Equal(new double?[] { 5000 }, ProgressParser.Parse("TGR|NA|NA|5000")!.Streams);
        Assert.Equal(new double?[] { null, 300 }, ProgressParser.Parse("TGR|NA|300|NA")!.Streams);
    }

    [Fact]
    public void OverallFraction()
    {
        Assert.Equal(0.45, ProgressParser.OverallFraction(new double?[] { 900, 100 }, 0, 0.5)!.Value, 9);
        Assert.Equal(0.95, ProgressParser.OverallFraction(new double?[] { 900, 100 }, 1, 0.5)!.Value, 9);
        Assert.Equal(0.85, ProgressParser.OverallFraction(new double?[] { null, 100 }, 1, 0.0)!.Value, 9);
        Assert.Equal(0.3, ProgressParser.OverallFraction(new double?[] { null }, 0, 0.3)!.Value, 9);
    }

    [Fact]
    public void BuildArgsVideoDefault()
    {
        var a = new DownloadOptions { OutputDir = "/tmp/out" }.BuildArgs("https://youtu.be/abc");
        Assert.Equal(new[] { "--", "https://youtu.be/abc" }, a.TakeLast(2));
        Assert.Equal("bv*+ba/b", After(a, "-f"));
        Assert.Equal("mp4", After(a, "--merge-output-format"));
        Assert.Equal("ext:mp4:m4a", After(a, "-S"));
        Assert.Contains("--embed-thumbnail", a);
        Assert.Contains("--embed-metadata", a);
        Assert.Contains("--no-playlist", a);
        Assert.Contains("--ignore-config", a);
    }

    [Fact]
    public void BuildArgsVideo1080CompatSubsMkv()
    {
        var a = new DownloadOptions
        {
            OutputDir = "/o", MaxHeight = 1080, CompatH264 = true, Container = "mkv", AutoSubs = true, SubLangs = "ko",
        }.BuildArgs("u");
        Assert.Equal("vcodec:h264,res:1080,acodec:aac", After(a, "-S"));
        Assert.Equal("mkv", After(a, "--merge-output-format"));
        Assert.Contains("--embed-subs", a);
        Assert.Contains("--write-auto-subs", a);
        Assert.Equal("ko", After(a, "--sub-langs"));
    }

    [Fact]
    public void BuildArgsWebmNoThumbnail() =>
        Assert.DoesNotContain("--embed-thumbnail", new DownloadOptions { Container = "webm" }.BuildArgs("u"));

    [Fact]
    public void BuildArgsAudio()
    {
        var a = new DownloadOptions { Mode = "audio", AudioFormat = "mp3", AudioQuality = "320K" }.BuildArgs("u");
        Assert.Equal("ba/b", After(a, "-f"));
        Assert.Contains("-x", a);
        Assert.Equal("mp3", After(a, "--audio-format"));
        Assert.Equal("320K", After(a, "--audio-quality"));
        Assert.DoesNotContain("--merge-output-format", a);
        a = new DownloadOptions { Mode = "audio", AudioFormat = "wav" }.BuildArgs("u");
        Assert.DoesNotContain("--audio-quality", a);
        Assert.DoesNotContain("--embed-thumbnail", a);
        a = new DownloadOptions { Mode = "audio", AudioFormat = "best" }.BuildArgs("u");
        Assert.DoesNotContain("--audio-format", a);
    }

    [Fact]
    public void SectionsAndTemplate()
    {
        var a = new DownloadOptions { SectionStart = 90, Subfolder = "My: \"Mix\" 100%", Index = 3 }.BuildArgs("u");
        Assert.Equal("*00:01:30-inf", After(a, "--download-sections"));
        var tpl = After(a, "-o");
        Assert.StartsWith("My_ _Mix_ 100%%/03 - ", tpl);
        Assert.Contains("(구간 %(section_start)d-%(section_end)d).%(ext)s", tpl);
    }

    [Fact]
    public void CookiesAndRate()
    {
        var a = new DownloadOptions { CookiesBrowser = "firefox", RateLimit = " 5M " }.BuildArgs("u");
        Assert.Equal("firefox", After(a, "--cookies-from-browser"));
        Assert.Equal("5M", After(a, "-r"));
        var b = DownloadOptions.InfoArgs("u", playlist: true, cookiesBrowser: "edge");
        Assert.Contains("--yes-playlist", b);
        Assert.Contains("-J", b);
        Assert.Contains("--flat-playlist", b);
    }

    [Fact]
    public void ParseVideoInfo()
    {
        var info = Info("""
        {"id": "abc", "title": "노래", "uploader": "AJR", "duration": 200,
         "thumbnail": "https://i.ytimg.com/vi_webp/abc/maxresdefault.webp",
         "thumbnails": [
           {"url": "https://i.ytimg.com/vi/abc/hqdefault.jpg", "width": 480, "preference": -7},
           {"url": "https://i.ytimg.com/vi_webp/abc/maxresdefault.webp", "width": 1920, "preference": 0}],
         "formats": [
           {"format_id": "sb0", "ext": "mhtml", "vcodec": "none", "acodec": "none", "height": 90},
           {"format_id": "140", "vcodec": "none", "acodec": "mp4a.40.2", "filesize": 3000000},
           {"format_id": "137", "vcodec": "avc1", "acodec": "none", "height": 1080, "filesize": 50000000},
           {"format_id": "248", "vcodec": "vp9", "acodec": "none", "height": 1080, "filesize_approx": 40000000},
           {"format_id": "136", "vcodec": "avc1", "acodec": "none", "height": 720, "filesize": 20000000},
           {"format_id": "18", "vcodec": "avc1", "acodec": "mp4a", "height": 360}]}
        """);
        Assert.Equal("video", info.Kind);
        Assert.Equal(new[] { 1080, 720, 360 }, info.Heights);
        Assert.EndsWith("hqdefault.jpg", info.Thumbnail);
        Assert.Equal(53_000_000, info.EstimatedSize(0));
        Assert.Equal(23_000_000, info.EstimatedSize(900));
        Assert.Equal(3_000_000, info.EstimatedSize(0, "audio"));
    }

    [Fact]
    public void ParsePlaylistInfo()
    {
        var info = Info("""
        {"_type": "playlist", "id": "PL1", "title": "My Mix", "entries": [
          {"_type": "url", "ie_key": "Youtube", "id": "a1", "url": "https://www.youtube.com/watch?v=a1", "title": "One", "duration": 61},
          {"_type": "url", "ie_key": "Youtube", "id": "a2", "url": "a2", "title": "[Private video]"},
          {"_type": "url", "ie_key": "Youtube", "id": "a3", "title": "Three"}]}
        """);
        Assert.Equal("playlist", info.Kind);
        Assert.Equal(3, info.Entries.Count);
        Assert.False(info.Entries[1].Available);
        Assert.Equal("https://www.youtube.com/watch?v=a3", info.Entries[2].Url);
        Assert.Equal("https://www.youtube.com/watch?v=a2", info.Entries[1].Url);
    }

    [Fact]
    public void ParseChannelTabs()
    {
        var info = Info("""
        {"_type": "playlist", "title": "Chan", "entries": [
          {"_type": "url", "ie_key": "YoutubeTab", "url": "https://www.youtube.com/@x/videos", "title": "Videos"}]}
        """);
        Assert.True(info.NestedTabs);
        Assert.Empty(info.Entries);
    }

    [Fact]
    public void ErrorsExplain()
    {
        Assert.Contains("Deno", Errors.Explain("WARNING: [youtube] No supported JavaScript runtime could be found.\nERROR: something"));
        Assert.Contains("비공개", Errors.Explain("ERROR: [youtube] abc: Private video. Sign in if you've been granted access"));
        Assert.Contains("봇", Errors.Explain("ERROR: [youtube] x: Sign in to confirm you’re not a bot. Use --cookies"));
        Assert.Contains("VPN", Errors.Explain("ERROR: [youtube] x: Sign in to confirm you’re not a bot. Use --cookies"));
        Assert.Contains("켜져 있어서", Errors.Explain("ERROR: Could not copy Chrome cookie database. See  https://github.com/yt-dlp/yt-dlp/issues/7271"));
        Assert.Contains("암호화", Errors.Explain("WARNING: cannot decrypt v20 cookies: AppBound encryption is not supported\nERROR: [youtube] x: Sign in to confirm you’re not a bot."));
        Assert.Contains("403", Errors.Explain("ERROR: unable to download video data: HTTP Error 403: Forbidden"));
        Assert.StartsWith("다운로드에 실패했어요: weird thing happened",
            Errors.Explain("ERROR: [generic] weird thing happened; please report this issue on https://x"));
    }

    [Fact]
    public void UtilsWork()
    {
        Assert.Equal(90, Utils.ParseTimecode("1:30"));
        Assert.Equal(3723, Utils.ParseTimecode("01:02:03"));
        Assert.Null(Utils.ParseTimecode("abc"));
        Assert.Null(Utils.ParseTimecode(""));
        Assert.Equal("00:01:30", Utils.FormatTimecode(90));
        Assert.Equal("00:00:01.500", Utils.FormatTimecode(1.5));
        Assert.Equal("a_b___c__d_e_f_g_", Utils.SanitizeFilename("a<b>:\"c\"/d\\e|f?g*"));
        Assert.Equal("_CON", Utils.SanitizeFilename("CON"));
        Assert.Equal("untitled", Utils.SanitizeFilename("  ...  "));
        Assert.True(Utils.IsYoutubeUrl("https://youtu.be/abc"));
        Assert.True(Utils.HasPlaylistParam("https://www.youtube.com/watch?v=a&list=PLx"));
    }

    [Fact]
    public void SubtitleModes()
    {
        var b = new DownloadOptions { SubLangs = "en, ko", Container = "mp4" };
        var a = b.With(o => o.SubMode = "embed").SubtitleArgs();
        Assert.Equal(new[] { "--write-subs", "--sub-langs", "en,ko" }, a.Take(3));
        Assert.Contains("--embed-subs", a);
        Assert.Contains(a, x => x.Contains("no-keep-subs"));
        Assert.DoesNotContain("--convert-subs", a);
        a = b.With(o => o.SubMode = "file").SubtitleArgs();
        Assert.DoesNotContain("--embed-subs", a);
        Assert.Equal("srt", After(a, "--convert-subs"));
        a = b.With(o => o.SubMode = "both").SubtitleArgs();
        Assert.Contains("--embed-subs", a);
        Assert.DoesNotContain(a, x => x.Contains("no-keep-subs"));
        Assert.Contains("--convert-subs", a);
        a = b.With(o => { o.SubMode = "both"; o.Container = "webm"; }).SubtitleArgs();
        Assert.Contains("--embed-subs", a);
        Assert.DoesNotContain("--convert-subs", a);
        a = b.With(o => { o.Mode = "audio"; o.SubMode = "embed"; o.AutoSubs = true; }).SubtitleArgs();
        Assert.DoesNotContain("--embed-subs", a);
        Assert.Contains("--convert-subs", a);
        Assert.Contains("--write-auto-subs", a);
        Assert.Empty(new DownloadOptions().SubtitleArgs());
        Assert.Contains("--force-overwrites", new DownloadOptions { Overwrite = true }.BuildArgs("u"));
    }

    [Fact]
    public void OptionsRoundtrip()
    {
        var o = new DownloadOptions { Mode = "audio", SubLangs = "ko", Index = 3, SectionStart = 1.5 };
        var d = o.ToJson();
        d["unknown_future_field"] = 1;
        Assert.Equal(o.ToJson().ToJsonString(), DownloadOptions.FromJson(d).ToJson().ToJsonString());
        // 파이썬판이 저장한 값(문자열 숫자, 0/1 등)도 읽는다
        var py = DownloadOptions.FromJson(JsonNode.Parse("""{"mode": "video", "max_height": "720", "overwrite": 1, "index": null}"""));
        Assert.Equal(720, py.MaxHeight);
        Assert.True(py.Overwrite);
        Assert.Null(py.Index);
    }

    [Fact]
    public void ParseSubtitles()
    {
        var info = Info("""
        {"id": "x", "title": "t", "formats": [],
         "subtitles": {"en": [{"ext": "vtt", "name": "English"}], "live_chat": [{"ext": "json"}]},
         "automatic_captions": {"ko": [{"ext": "vtt", "name": "Korean"}], "fr": []}}
        """);
        Assert.Equal(new[] { KeyValuePair.Create("en", "English") }, info.Subtitles);
        Assert.Equal(new[] { KeyValuePair.Create("ko", "Korean") }, info.AutoCaptions);
    }

    private static MediaInfo V(string title = "", string uploader = "", string track = "", string artist = "",
        string album = "", string uploadDate = "", int? year = null) => new()
    {
        Kind = "video", Title = title, Uploader = uploader, Track = track, Artist = artist, Album = album,
        UploadDate = uploadDate, ReleaseYear = year,
    };

    [Fact]
    public void GuessTags()
    {
        var g = Tags.GuessTags(V("AJR - Way Less Sad (Official Video)", "AJR", uploadDate: "20210512"));
        Assert.Equal(new Dictionary<string, string> { ["title"] = "Way Less Sad", ["artist"] = "AJR", ["album"] = "", ["year"] = "2021" }, g);
        g = Tags.GuessTags(V("아이유(IU) – 밤편지 [MV] 【Lyrics】", "이지금 [IU Official]"));
        Assert.Equal("아이유(IU)", g["artist"]);
        Assert.Equal("밤편지", g["title"]);
        g = Tags.GuessTags(V("Bang!", "AJR - Topic", "Bang!", "AJR", "Neotheater", year: 2019));
        Assert.Equal(new Dictionary<string, string> { ["title"] = "Bang!", ["artist"] = "AJR", ["album"] = "Neotheater", ["year"] = "2019" }, g);
        g = Tags.GuessTags(V("Just A Song (Audio)", "Some Artist - Topic"));
        Assert.Equal("Some Artist", g["artist"]);
        Assert.Equal("Just A Song", g["title"]);
        Assert.Equal("A - B (MV)", Tags.RawTags(V("A - B (MV)", "ch"))["title"]);
    }

    [Fact]
    public void TagArgs()
    {
        var a = Tags.CustomArgs(new Dictionary<string, string?> { ["title"] = "AJR: 100% 진짜", ["artist"] = "AJR", ["album"] = "", ["year"] = "2019" });
        Assert.Equal("#AJR\\: 100%% 진짜:#(?P<meta_title>.*)", a[1]);
        Assert.Contains(":(?P<meta_album>)", a);
        Assert.Contains("#2019:#(?P<meta_date>.*)", a);
        var on = new DownloadOptions { Mode = "audio", TagValues = new() { ["title"] = "x" } }.BuildArgs("u");
        Assert.Contains("--embed-metadata", on);
        Assert.Contains("--embed-thumbnail", on);
        Assert.Contains("#x:#(?P<meta_title>.*)", on);
        var off = new DownloadOptions { Mode = "audio", AudioTags = false }.BuildArgs("u");
        Assert.DoesNotContain("--embed-metadata", off);
        Assert.DoesNotContain("--embed-thumbnail", off);
        Assert.Equal("ExtractAudio:-map_metadata -1", After(off, "--postprocessor-args"));
        Assert.Contains("--replace-in-metadata", new DownloadOptions { Mode = "audio", TagSmart = true }.BuildArgs("u"));
        Assert.EndsWith("태그 끔", new DownloadOptions { Mode = "audio", AudioTags = false }.Summary());
        Assert.Contains("--embed-metadata", new DownloadOptions { Mode = "video", AudioTags = false }.BuildArgs("u"));
    }

    [Fact]
    public void DubArgsAndParse()
    {
        var o = new DownloadOptions { DubLang = "ko" };
        Assert.Equal("bv*+ba[language^=ko]/bv*+ba/b", After(o.BuildArgs("https://x/y"), "-f"));
        Assert.Equal("ba[language^=en-US]/ba/b", After(new DownloadOptions { Mode = "audio", DubLang = "en-US" }.BuildArgs("https://x/y"), "-f"));
        Assert.Equal("bv*+ba/b", After(new DownloadOptions().BuildArgs("https://x/y"), "-f"));
        Assert.Equal("[language^=kox]", new DownloadOptions { DubLang = "ko]/x[" }.DubSelector());
        Assert.Contains("더빙 ko", o.Summary());
        Assert.Equal("ko", DownloadOptions.FromJson(o.ToJson()).DubLang);
        var info = Info("""
        {"id": "a", "title": "t", "formats": [
          {"format_id": "1", "vcodec": "none", "acodec": "aac", "language": "en", "format_note": "English - original (default)"},
          {"format_id": "2", "vcodec": "none", "acodec": "aac", "language": "ko", "format_note": "Korean - dubbed-auto"},
          {"format_id": "3", "vcodec": "none", "acodec": "aac"}]}
        """);
        Assert.Equal(new[] { KeyValuePair.Create("en", "original"), KeyValuePair.Create("ko", "dubbed") }, info.Dubs);
        Assert.Equal("en", info.DubOriginal);
    }

    [Fact]
    public void VideoTagArgs()
    {
        var a = new DownloadOptions { TagValues = new() { ["title"] = "곡", ["artist"] = "A", ["album"] = "", ["year"] = "2020" } }.BuildArgs("u");
        Assert.Contains("--embed-metadata", a);
        Assert.Equal(4, a.Count(x => x == "--parse-metadata"));
        var off = new DownloadOptions { EmbedMetadata = false }.BuildArgs("u");
        Assert.DoesNotContain("--embed-metadata", off);
        Assert.DoesNotContain("--parse-metadata", off);
        Assert.Contains("태그 끔", new DownloadOptions { EmbedMetadata = false }.Summary());
    }

    [Fact]
    public void VersionAndAboutText()
    {
        Assert.Equal("0.3.3", AppInfo.Version);
        Assert.Equal("베타", AppInfo.Stage);
        Assert.Equal("0.3.3 (베타)", AppInfo.VersionText());
        var d = new Deps
        {
            YtDlp = new Tool("yt-dlp", "/x/yt-dlp", managed: true) { Version = "2026.10.26" },
            Ffmpeg = new Tool("ffmpeg"),
        };
        Assert.Equal("2026.10.26 · Acortube 폴더", AboutDialog.ToolLine(d.YtDlp));
        Assert.Equal("없음", AboutDialog.ToolLine(d.Ffmpeg));
        var t = AboutDialog.ReportText(d);
        Assert.StartsWith("Acortube 0.3.3 (베타)", t);
        Assert.Contains("yt-dlp: 2026.10.26", t);
        Assert.Contains("ffmpeg: 없음", t);
    }

    [Fact]
    public void PlaylistRanges()
    {
        Assert.Equal(new[] { 1, 2, 3, 5, 9, 10 }, PlaylistDialog.ParseRanges("1-3, 5, 9-", 10)!.Order());
        Assert.Equal(new[] { 1, 2 }, PlaylistDialog.ParseRanges("-2", 10)!.Order());
        Assert.Equal(new[] { 3, 4, 5 }, PlaylistDialog.ParseRanges("5-3", 10)!.Order());
        Assert.Empty(PlaylistDialog.ParseRanges("20", 10)!);
        Assert.Null(PlaylistDialog.ParseRanges("a-b", 10));
    }

    [Fact]
    public void QueueRowText()
    {
        var job = new DownloadJob("u", "t", new DownloadOptions { Mode = "audio", AudioFormat = "mp3", AudioQuality = "192K" });
        Assert.Equal(new[] { "MP3", "192k" }, QueueItem.FormatBits(job));
        job = new DownloadJob("u", "t", new DownloadOptions { MaxHeight = 1080, Container = "mkv" });
        Assert.Equal(new[] { "1080p", "MKV" }, QueueItem.FormatBits(job));
    }
}
