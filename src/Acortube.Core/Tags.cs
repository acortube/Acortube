using System.Text.RegularExpressions;
using static Acortube.Core.I18n;

namespace Acortube.Core;

/// <summary>음원 태그(제목·아티스트·앨범·연도) 추측과 yt-dlp 인자 만들기.</summary>
public static class Tags
{
    // (Official Video), [MV], (Lyrics), 【Official Audio】 같은 꼬리표
    private const string TailWords = @"(?:official\s*)?(?:music\s*)?(?:video|audio|mv|m/v|lyrics?|lyric\s*video|visuali[sz]er"
                                     + @"|performance\s*video|hd|4k)";
    /// <summary>yt-dlp(파이썬 정규식)에도 그대로 넘기는 패턴.</summary>
    public const string CleanReText = @"(?i)\s*[\(\[【]" + TailWords + @"[^\)\]】]*[\)\]】]";
    private static readonly Regex CleanRe = new(CleanReText);
    private static readonly Regex SplitRe = new(@"^(.+?)\s+[-–—]\s+(.+)$");
    private static readonly Regex TopicRe = new(@"\s*-\s*Topic$");

    public static readonly string[] Fields = { "title", "artist", "album", "year" };

    public static string Label(string field) => field switch
    {
        "title" => T("제목"),
        "artist" => T("아티스트"),
        "album" => T("앨범"),
        "year" => T("연도"),
        _ => field,
    };

    private static readonly Dictionary<string, string> MetaKey = new()
    {
        ["title"] = "meta_title", ["artist"] = "meta_artist", ["album"] = "meta_album", ["year"] = "meta_date",
    };

    public static string CleanTitle(string? text) =>
        Regex.Replace(CleanRe.Replace(text ?? "", ""), @"\s{2,}", " ").Trim(' ', '-', '|');

    /// <summary>yt-dlp 가 기본으로 넣는 값 (정리 전).</summary>
    public static Dictionary<string, string> RawTags(MediaInfo info)
    {
        var year = "";
        if (info.ReleaseYear is > 0) year = info.ReleaseYear.Value.ToString();
        else if (!string.IsNullOrEmpty(info.UploadDate)) year = info.UploadDate[..Math.Min(4, info.UploadDate.Length)];
        return new Dictionary<string, string>
        {
            ["title"] = Or(info.Track, info.Title),
            ["artist"] = Or(info.Artist, info.Uploader),
            ["album"] = info.Album ?? "",
            ["year"] = year,
        };
    }

    private static string Or(string? a, string? b) => !string.IsNullOrEmpty(a) ? a : (b ?? "");

    /// <summary>제목에서 '아티스트 - 곡명'을 나누고 꼬리표를 지운 추천 값.</summary>
    public static Dictionary<string, string> GuessTags(MediaInfo info)
    {
        var tags = RawTags(info);
        if (string.IsNullOrEmpty(info.Track))
        {
            var m = SplitRe.Match(info.Title ?? "");
            if (m.Success)
            {
                tags["artist"] = m.Groups[1].Value.Trim();
                tags["title"] = m.Groups[2].Value.Trim();
            }
        }
        tags["title"] = CleanTitle(tags["title"]);
        tags["artist"] = TopicRe.Replace(tags["artist"], "").Trim();
        return tags;
    }

    /// <summary>--parse-metadata 의 FROM 자리에 넣을 '글자 그대로' 템플릿.</summary>
    internal static string Literal(string? value)
    {
        value = (value ?? "").Replace("\r", " ").Replace("\n", " ").TrimEnd('\\');
        return "#" + value.Replace("%", "%%").Replace(":", "\\:");
    }

    public static List<string> CustomArgs(IReadOnlyDictionary<string, string?> values)
    {
        var args = new List<string>();
        foreach (var f in Fields)
        {
            if (!values.TryGetValue(f, out var raw) || raw == null) continue;
            var v = raw.Trim();
            var key = MetaKey[f];
            if (v.Length > 0)
                args.AddRange(new[] { "--parse-metadata", $"{Literal(v)}:#(?P<{key}>.*)" });
            else
                args.AddRange(new[] { "--parse-metadata", $":(?P<{key}>)" });   // 빈 값 = 그 태그 안 넣음
        }
        return args;
    }

    /// <summary>재생목록처럼 영상마다 값을 볼 수 없을 때: yt-dlp 가 영상마다 자동으로 정리.</summary>
    public static List<string> SmartArgs() => new()
    {
        "--parse-metadata", "%(track,title)s:%(meta_title)s",
        "--parse-metadata", "%(artist,creator,uploader)s:%(meta_artist)s",
        "--parse-metadata", "title:(?P<meta_artist>.+?) [-–—] (?P<meta_title>.+)",
        "--replace-in-metadata", "meta_title", CleanReText, "",
        "--replace-in-metadata", "meta_artist", @" - Topic$", "",
    };

    public static string Summary(IReadOnlyDictionary<string, string?>? values)
    {
        if (values == null || values.Count == 0) return "";
        var bits = new[] { "artist", "title" }
            .Select(k => values.TryGetValue(k, out var v) ? v : null)
            .Where(v => !string.IsNullOrEmpty(v));
        return string.Join(" / ", bits);
    }
}
