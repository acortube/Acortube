using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using static Acortube.Core.I18n;

namespace Acortube.Core;

/// <summary>다운로드 옵션 → yt-dlp 명령줄 인자 변환. JSON 모양은 예전 파이썬 판과 같다.</summary>
public sealed class DownloadOptions
{
    public static readonly string[] VideoContainers = { "mp4", "mkv", "webm" };

    public static IReadOnlyList<(string Key, string Label)> AudioFormats => new[]
    {
        ("mp3", "MP3"),
        ("m4a", "M4A (AAC)"),
        ("opus", "Opus"),
        ("flac", T("FLAC (무손실)")),
        ("wav", T("WAV (무압축)")),
        ("best", T("원본 그대로")),
    };

    public static IReadOnlyList<(string Key, string Label)> AudioQualities => new[]
    {
        ("0", T("최고 (VBR)")),
        ("320K", "320 kbps"),
        ("192K", "192 kbps"),
        ("128K", "128 kbps"),
    };

    public static readonly int[] HeightChoices = { 2160, 1440, 1080, 720, 480, 360, 240, 144 };
    /// <summary>음질(비트레이트)을 고를 수 있는 형식</summary>
    public static readonly HashSet<string> LossyAudio = new() { "mp3", "m4a", "opus" };
    private static readonly HashSet<string> ThumbAudio = new() { "mp3", "m4a", "opus", "flac", "best" };
    private static readonly HashSet<string> ThumbVideo = new() { "mp4", "mkv" };

    public static string HeightLabel(int h)
    {
        var names = new Dictionary<int, string>
        {
            [4320] = " (8K)", [2160] = " (4K)", [1440] = " (QHD)", [1080] = " (FHD)", [720] = " (HD)",
        };
        return $"{h}p{(names.TryGetValue(h, out var n) ? n : "")}";
    }

    public static string AudioFormatLabel(string key) =>
        AudioFormats.FirstOrDefault(f => f.Key == key).Label ?? key;

    [JsonPropertyName("mode")] public string Mode { get; set; } = "video";               // video | audio
    [JsonPropertyName("max_height")] public int MaxHeight { get; set; }                    // 0 = 최고
    [JsonPropertyName("container")] public string Container { get; set; } = "mp4";
    [JsonPropertyName("compat_h264")] public bool CompatH264 { get; set; }
    [JsonPropertyName("audio_format")] public string AudioFormat { get; set; } = "mp3";
    [JsonPropertyName("audio_quality")] public string AudioQuality { get; set; } = "0";
    [JsonPropertyName("sub_langs")] public string SubLangs { get; set; } = "";             // 쉼표. 비면 자막 없음
    [JsonPropertyName("auto_subs")] public bool AutoSubs { get; set; }
    [JsonPropertyName("dub_lang")] public string DubLang { get; set; } = "";               // 비면 원본 음성
    [JsonPropertyName("sub_mode")] public string SubMode { get; set; } = "embed";          // embed | file | both
    [JsonPropertyName("overwrite")] public bool Overwrite { get; set; }
    [JsonPropertyName("audio_tags")] public bool AudioTags { get; set; } = true;
    [JsonPropertyName("tag_values")] public Dictionary<string, string?>? TagValues { get; set; }
    [JsonPropertyName("tag_smart")] public bool TagSmart { get; set; }
    [JsonPropertyName("embed_thumbnail")] public bool EmbedThumbnail { get; set; } = true;
    [JsonPropertyName("embed_metadata")] public bool EmbedMetadata { get; set; } = true;
    [JsonPropertyName("output_dir")] public string OutputDir { get; set; } = ".";
    [JsonPropertyName("filename_template")] public string FilenameTemplate { get; set; } = "%(title)s [%(id)s].%(ext)s";
    [JsonPropertyName("subfolder")] public string Subfolder { get; set; } = "";
    [JsonPropertyName("index")] public int? Index { get; set; }
    [JsonPropertyName("index_width")] public int IndexWidth { get; set; } = 2;
    [JsonPropertyName("cookies_browser")] public string CookiesBrowser { get; set; } = "";
    [JsonPropertyName("rate_limit")] public string RateLimit { get; set; } = "";
    [JsonPropertyName("section_start")] public double? SectionStart { get; set; }
    [JsonPropertyName("section_end")] public double? SectionEnd { get; set; }

    public DownloadOptions Copy()
    {
        var c = (DownloadOptions)MemberwiseClone();
        c.TagValues = TagValues == null ? null : new Dictionary<string, string?>(TagValues);
        return c;
    }

    public DownloadOptions With(Action<DownloadOptions> change)
    {
        var c = Copy();
        change(c);
        return c;
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public JsonObject ToJson() => JsonSerializer.SerializeToNode(this, JsonOpts)!.AsObject();

    /// <summary>모르는 항목은 무시하고, 읽을 수 없는 값은 그 항목만 기본값으로.</summary>
    public static DownloadOptions FromJson(JsonNode? node)
    {
        if (node is not JsonObject obj) return new DownloadOptions();
        try
        {
            return obj.Deserialize<DownloadOptions>(JsonOpts) ?? new DownloadOptions();
        }
        catch (Exception)
        {
            var o = new DownloadOptions();
            foreach (var prop in typeof(DownloadOptions).GetProperties())
            {
                var name = prop.GetCustomAttributes(typeof(JsonPropertyNameAttribute), false)
                    .OfType<JsonPropertyNameAttribute>().FirstOrDefault()?.Name;
                if (name == null || !obj.TryGetPropertyValue(name, out var v)) continue;
                try { prop.SetValue(o, Coerce(v, prop.PropertyType, prop.GetValue(o))); }
                catch (Exception) { }
            }
            return o;
        }
    }

    /// <summary>값 하나를 그 항목의 형식으로 (true/1/"1", 720/"720" 등). 못 바꾸면 원래 값.</summary>
    private static object? Coerce(JsonNode? v, Type type, object? fallback)
    {
        if (v == null) return Nullable.GetUnderlyingType(type) != null || !type.IsValueType ? null : fallback;
        if (type == typeof(bool)) return Settings.Truthy(v);
        if (type == typeof(int)) return Settings.ToInt(v) ?? fallback;
        if (type == typeof(int?)) return Settings.ToInt(v);
        if (type == typeof(double?))
        {
            if (v is JsonValue jv && jv.TryGetValue<double>(out var d)) return d;
            return double.TryParse(Settings.ToStr(v), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var p) ? p : null;
        }
        if (type == typeof(string)) return v is JsonValue sv && sv.TryGetValue<string>(out var s) ? s : fallback;
        return v.Deserialize(type, JsonOpts);
    }

    [JsonIgnore] public bool HasSubs => SubLangs.Trim().Length > 0;
    [JsonIgnore] public bool HasDub => DubLang.Trim().Length > 0;

    /// <summary>음원에는 자막을 넣을 수 없으니 파일로만</summary>
    public string EffectiveSubMode() => Mode == "audio" ? "file" : SubMode;

    /// <summary>음성 트랙 선택 조건. 그 언어 트랙이 없는 영상은 원본 음성으로 받는다.</summary>
    public string DubSelector()
    {
        var lang = new string(DubLang.Trim().Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_').ToArray());
        return lang.Length > 0 ? $"[language^={lang}]" : "";
    }

    public string SubsSummary()
    {
        if (!HasSubs) return "";
        var mode = EffectiveSubMode() switch
        {
            "embed" => T("넣기"), "file" => T("파일"), "both" => T("넣기+파일"), _ => "",
        };
        return T("자막 {sub_langs} ({mode})", ("sub_langs", SubLangs), ("mode", mode));
    }

    /// <summary>큐에 표시할 짧은 설명.</summary>
    public string Summary()
    {
        string text;
        if (Mode == "audio")
        {
            text = T("음원 · {label}", ("label", AudioFormatLabel(AudioFormat)));
            if (!AudioTags) text += T(" · 태그 끔");
            else if (TagValues is { Count: > 0 }) text += T(" · 태그 편집");
            else if (TagSmart) text += T(" · 태그 자동정리");
            if (HasDub) text += T(" · 더빙 {dub_lang}", ("dub_lang", DubLang));
            if (HasSubs) text += " · " + SubsSummary();
        }
        else
        {
            var q = MaxHeight > 0 ? HeightLabel(MaxHeight) : T("최고 화질");
            text = T("영상 · {q} · {upper}", ("q", q), ("upper", Container.ToUpperInvariant()));
            if (CompatH264) text += " · H.264";
            if (!EmbedMetadata) text += T(" · 태그 끔");
            else if (TagValues is { Count: > 0 }) text += T(" · 태그 편집");
            if (HasDub) text += T(" · 더빙 {dub_lang}", ("dub_lang", DubLang));
            if (HasSubs) text += " · " + SubsSummary();
        }
        if (SectionStart != null || SectionEnd != null) text += T(" · 구간");
        return text;
    }

    public string OutputTemplate()
    {
        var template = string.IsNullOrEmpty(FilenameTemplate) ? "%(title)s [%(id)s].%(ext)s" : FilenameTemplate;
        if (SectionStart != null || SectionEnd != null)
        {
            int dot = template.LastIndexOf('.');
            if (dot >= 0 && template[(dot + 1)..].Contains("%(ext)s"))
                template = T("{stem} (구간 %(section_start)d-%(section_end)d).{ext}",
                    ("stem", template[..dot]), ("ext", template[(dot + 1)..]));
        }
        if (Index != null)
            template = Index.Value.ToString().PadLeft(Math.Max(IndexWidth, 2), '0') + " - " + template;
        if (!string.IsNullOrEmpty(Subfolder))
            template = Utils.SanitizeFilename(Subfolder).Replace("%", "%%") + "/" + template;
        return template;
    }

    public List<string> BuildArgs(string url, Deps? deps = null)
    {
        var args = new List<string>
        {
            "--ignore-config", "--newline", "--color", "never", "--encoding", "utf-8", "--progress",
            "--progress-template", ProgressParser.ProgressTemplate,
        };
        args.AddRange(ProgressParser.PrintArgs);
        args.AddRange(new[]
        {
            "--no-simulate", "--no-playlist", "--continue", "--no-mtime",
            "-P", OutputDir, "-o", OutputTemplate(),
        });

        if (Mode == "audio")
        {
            var sel = DubSelector();
            args.AddRange(new[] { "-f", sel.Length > 0 ? $"ba{sel}/ba/b" : "ba/b", "-x" });
            if (AudioFormat != "best") args.AddRange(new[] { "--audio-format", AudioFormat });
            if (LossyAudio.Contains(AudioFormat))
                args.AddRange(new[] { "--audio-quality", string.IsNullOrEmpty(AudioQuality) ? "0" : AudioQuality });
            if (AudioTags)
            {
                if (EmbedThumbnail && ThumbAudio.Contains(AudioFormat)) args.Add("--embed-thumbnail");
                args.Add("--embed-metadata");
                if (TagValues is { Count: > 0 }) args.AddRange(Tags.CustomArgs(TagValues));
                else if (TagSmart) args.AddRange(Tags.SmartArgs());
            }
            else
            {
                // 원본에 붙어 있던 정보까지 모두 비운 깨끗한 파일
                args.AddRange(new[] { "--postprocessor-args", "ExtractAudio:-map_metadata -1" });
            }
        }
        else
        {
            var sort = new List<string>();
            if (CompatH264) sort.Add("vcodec:h264");
            if (MaxHeight > 0) sort.Add($"res:{MaxHeight}");
            if (CompatH264) sort.Add("acodec:aac");
            if (Container == "mp4") sort.Add("ext:mp4:m4a");
            else if (Container == "webm") sort.Add("ext:webm:webm");
            var sel = DubSelector();
            args.AddRange(new[] { "-f", sel.Length > 0 ? $"bv*+ba{sel}/bv*+ba/b" : "bv*+ba/b" });
            if (sort.Count > 0) args.AddRange(new[] { "-S", string.Join(",", sort) });
            args.AddRange(new[] { "--merge-output-format", Container });
            if (EmbedThumbnail && ThumbVideo.Contains(Container)) args.Add("--embed-thumbnail");
        }

        args.AddRange(SubtitleArgs());

        if (Mode != "audio" && EmbedMetadata)
        {
            args.Add("--embed-metadata");
            if (TagValues is { Count: > 0 }) args.AddRange(Tags.CustomArgs(TagValues));
            else if (TagSmart) args.AddRange(Tags.SmartArgs());
        }
        if (Overwrite) args.Add("--force-overwrites");

        if (SectionStart != null || SectionEnd != null)
        {
            var start = Utils.FormatTimecode(SectionStart ?? 0);
            var end = SectionEnd != null ? Utils.FormatTimecode(SectionEnd.Value) : "inf";
            args.AddRange(new[] { "--download-sections", $"*{start}-{end}", "--force-keyframes-at-cuts" });
        }

        args.AddRange(CommonArgs(CookiesBrowser, deps));
        if (RateLimit.Trim().Length > 0) args.AddRange(new[] { "-r", RateLimit.Trim() });
        args.AddRange(new[] { "--", url });
        return args;
    }

    /// <summary>
    /// 자막 인자. --write-subs 를 항상 함께 넘긴다. yt-dlp 는 --write-subs 를 직접 지정하면 영상에 넣은 뒤에도
    /// 자막 파일을 남기고, 지정하지 않으면 지운다. 그래서 '넣기만' 일 때는 no-keep-subs 로 지우게 한다.
    /// </summary>
    public List<string> SubtitleArgs()
    {
        if (!HasSubs) return new();
        var langs = string.Join(",", SubLangs.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0));
        var args = new List<string> { "--write-subs", "--sub-langs", langs };
        if (AutoSubs) args.Add("--write-auto-subs");
        var mode = EffectiveSubMode();
        bool embed = mode is "embed" or "both" && Container is "mp4" or "mkv" or "webm";
        if (embed)
        {
            args.Add("--embed-subs");
            if (mode == "embed") args.AddRange(new[] { "--compat-options", "no-keep-subs" });
        }
        // WebM 은 vtt 자막만 넣을 수 있어서 '둘 다'일 때는 vtt 그대로 둔다
        if (mode is "file" or "both" && !(embed && Container == "webm"))
            args.AddRange(new[] { "--convert-subs", "srt" });
        return args;
    }

    /// <summary>정보 조회와 다운로드에 공통으로 붙는 인자.</summary>
    public static List<string> CommonArgs(string? cookiesBrowser = "", Deps? deps = null)
    {
        var args = new List<string>();
        if (!string.IsNullOrEmpty(cookiesBrowser)) args.AddRange(new[] { "--cookies-from-browser", cookiesBrowser });
        if (deps != null)
        {
            var loc = deps.FfmpegLocation();
            if (loc != null) args.AddRange(new[] { "--ffmpeg-location", loc });
            var js = deps.JsRuntimeArg();
            if (js != null) args.AddRange(new[] { "--js-runtimes", js });
        }
        return args;
    }

    public static List<string> InfoArgs(string url, bool playlist, string? cookiesBrowser = "", Deps? deps = null)
    {
        var args = new List<string>
        {
            "--ignore-config", "--color", "never", "--encoding", "utf-8", "-J", "--flat-playlist",
            playlist ? "--yes-playlist" : "--no-playlist",
        };
        args.AddRange(CommonArgs(cookiesBrowser, deps));
        args.AddRange(new[] { "--", url });
        return args;
    }
}
