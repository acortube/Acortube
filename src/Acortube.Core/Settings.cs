using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using static Acortube.Core.I18n;

namespace Acortube.Core;

/// <summary>사용자 설정 (settings.json, 예전 파이썬 판과 같은 형식).</summary>
public sealed class Settings
{
    public static IReadOnlyList<(string Label, string Template)> FilenamePresets => new[]
    {
        (T("제목 [영상ID]"), "%(title)s [%(id)s].%(ext)s"),
        (T("제목"), "%(title)s.%(ext)s"),
        (T("채널 - 제목"), "%(uploader)s - %(title)s.%(ext)s"),
        (T("업로드 날짜 제목"), "%(upload_date>%Y-%m-%d)s %(title)s.%(ext)s"),
    };

    public static IReadOnlyList<(string Key, string Label)> CookieBrowsers => new[]
    {
        ("", T("사용 안 함")),
        ("firefox", T("Firefox (가장 잘 됨)")),
        ("chrome", "Chrome"),
        ("edge", "Edge"),
        ("whale", "Whale"),
        ("brave", "Brave"),
        ("opera", "Opera"),
        ("vivaldi", "Vivaldi"),
        ("chromium", "Chromium"),
        ("safari", "Safari (macOS)"),
    };

    [JsonPropertyName("language")] public string Language { get; set; } = "auto";
    /// <summary>화면 테마: dark(기본) / light / auto(시스템 설정 따라가기)</summary>
    [JsonPropertyName("theme")] public string Theme { get; set; } = "dark";
    public static readonly string[] Themes = { "dark", "light", "auto" };
    [JsonPropertyName("download_dir")] public string DownloadDir { get; set; } = Paths.DefaultDownloadDir();
    [JsonPropertyName("max_concurrent")] public int MaxConcurrent { get; set; } = 2;

    // 메인 창 옵션 (마지막 선택이 기억됨)
    [JsonPropertyName("mode")] public string Mode { get; set; } = "video";
    [JsonPropertyName("max_height")] public int MaxHeight { get; set; }
    [JsonPropertyName("container")] public string Container { get; set; } = "mp4";
    [JsonPropertyName("compat_h264")] public bool CompatH264 { get; set; }
    [JsonPropertyName("audio_format")] public string AudioFormat { get; set; } = "mp3";
    [JsonPropertyName("embed_thumbnail")] public bool EmbedThumbnail { get; set; } = true;
    [JsonPropertyName("sub_mode")] public string SubMode { get; set; } = "embed";
    [JsonPropertyName("auto_download")] public bool AutoDownload { get; set; }

    // 설정 창
    [JsonPropertyName("audio_quality")] public string AudioQuality { get; set; } = "0";
    [JsonPropertyName("embed_metadata")] public bool EmbedMetadata { get; set; } = true;
    [JsonPropertyName("sub_default_langs")] public string SubDefaultLangs { get; set; } = "";
    [JsonPropertyName("sub_default_auto")] public bool SubDefaultAuto { get; set; }
    [JsonPropertyName("dub_default")] public string DubDefault { get; set; } = "";
    [JsonPropertyName("overwrite_existing")] public bool OverwriteExisting { get; set; }
    [JsonPropertyName("audio_tags_default")] public bool AudioTagsDefault { get; set; } = true;
    [JsonPropertyName("audio_tag_clean")] public bool AudioTagClean { get; set; } = true;
    [JsonPropertyName("delete_partials_on_remove")] public bool DeletePartialsOnRemove { get; set; } = true;
    [JsonPropertyName("filename_template")] public string FilenameTemplate { get; set; } = "%(title)s [%(id)s].%(ext)s";
    [JsonPropertyName("cookies_browser")] public string CookiesBrowser { get; set; } = "";
    [JsonPropertyName("rate_limit")] public string RateLimit { get; set; } = "";
    [JsonPropertyName("playlist_folder")] public bool PlaylistFolder { get; set; } = true;
    [JsonPropertyName("playlist_numbering")] public bool PlaylistNumbering { get; set; } = true;
    [JsonPropertyName("prefer_playlist")] public bool PreferPlaylist { get; set; }
    [JsonPropertyName("auto_update_ytdlp")] public bool AutoUpdateYtdlp { get; set; } = true;
    [JsonPropertyName("clipboard_autofetch")] public bool ClipboardAutofetch { get; set; }
    [JsonPropertyName("notify_on_finish")] public bool NotifyOnFinish { get; set; } = true;
    [JsonPropertyName("last_update_check")] public string LastUpdateCheck { get; set; } = "";
    [JsonPropertyName("splitter_sizes")] public string SplitterSizes { get; set; } = "";
    [JsonPropertyName("options_collapsed")] public bool OptionsCollapsed { get; set; }

    // 구독 (자동 백업)
    [JsonPropertyName("subs_auto_check")] public bool SubsAutoCheck { get; set; } = true;
    [JsonPropertyName("subs_interval_hours")] public int SubsIntervalHours { get; set; } = 3;
    [JsonPropertyName("subs_last_check")] public string SubsLastCheck { get; set; } = "";
    [JsonPropertyName("close_to_tray")] public bool CloseToTray { get; set; }

    public static string FilePath() => Path.Combine(Paths.DataDir(), "settings.json");

    internal static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static IEnumerable<(PropertyInfo Prop, string Key)> Props() =>
        typeof(Settings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => (p, p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name))
            .Where(x => x.Item2 != null)
            .Select(x => (x.p, x.Item2!));

    /// <summary>값이 이상하면 그 항목만 기본값으로 둔다 (파이썬 판과 같은 관대한 읽기).</summary>
    public static Settings Load()
    {
        var s = new Settings();
        JsonObject? raw;
        try
        {
            raw = JsonNode.Parse(File.ReadAllText(FilePath())) as JsonObject;
        }
        catch (Exception)
        {
            return s;
        }
        if (raw == null) return s;
        foreach (var (prop, key) in Props())
        {
            if (!raw.TryGetPropertyValue(key, out var node)) continue;
            var t = prop.PropertyType;
            if (t == typeof(bool)) prop.SetValue(s, Truthy(node));
            else if (t == typeof(int))
            {
                var v = ToInt(node);
                if (v != null) prop.SetValue(s, v.Value);
            }
            else if (t == typeof(string)) prop.SetValue(s, ToStr(node));
        }
        s.MaxConcurrent = Math.Clamp(s.MaxConcurrent, 1, 5);
        if (s.Language != Auto && !IsSupported(s.Language)) s.Language = Auto;
        if (Array.IndexOf(Themes, s.Theme) < 0) s.Theme = "dark";
        if (s.Mode is not ("video" or "audio")) s.Mode = "video";
        if (s.SubMode is not ("embed" or "file" or "both")) s.SubMode = "embed";
        return s;
    }

    public void Save()
    {
        try
        {
            Paths.WriteAtomic(FilePath(), JsonSerializer.Serialize(this, WriteOptions));
        }
        catch (Exception) { }
    }

    internal static bool Truthy(JsonNode? n)
    {
        if (n == null) return false;
        if (n is JsonValue v)
        {
            if (v.TryGetValue<bool>(out var b)) return b;
            if (v.TryGetValue<double>(out var d)) return d != 0;
            if (v.TryGetValue<string>(out var s)) return s.Length > 0;
        }
        if (n is JsonArray a) return a.Count > 0;
        if (n is JsonObject o) return o.Count > 0;
        return false;
    }

    internal static int? ToInt(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        if (v.TryGetValue<bool>(out var b)) return b ? 1 : 0;
        if (v.TryGetValue<long>(out var l)) return (int)l;
        if (v.TryGetValue<double>(out var d)) return (int)d;
        if (v.TryGetValue<string>(out var s) && int.TryParse(s.Trim(), out var i)) return i;
        return null;
    }

    internal static string ToStr(JsonNode? n)
    {
        if (n == null) return "None";
        if (n is JsonValue v)
        {
            if (v.TryGetValue<string>(out var s)) return s;
            if (v.TryGetValue<bool>(out var b)) return b ? "True" : "False";
        }
        return n.ToJsonString();
    }
}
