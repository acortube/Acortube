using static Acortube.Core.I18n;

namespace Acortube.Core;

/// <summary>자막/더빙 언어 이름과 요약 (자막 선택 창과 툴바 칩에서 사용).</summary>
public static class Langs
{
    public static IReadOnlyDictionary<string, string> Names => new Dictionary<string, string>
    {
        ["ko"] = T("한국어"), ["en"] = T("영어"), ["ja"] = T("일본어"), ["zh"] = T("중국어"), ["zh-Hans"] = T("중국어(간체)"),
        ["zh-Hant"] = T("중국어(번체)"), ["zh-CN"] = T("중국어(간체)"), ["zh-TW"] = T("중국어(번체)"), ["es"] = T("스페인어"),
        ["fr"] = T("프랑스어"), ["de"] = T("독일어"), ["ru"] = T("러시아어"), ["pt"] = T("포르투갈어"), ["it"] = T("이탈리아어"),
        ["vi"] = T("베트남어"), ["th"] = T("태국어"), ["id"] = T("인도네시아어"), ["ar"] = T("아랍어"), ["hi"] = T("힌디어"),
        ["tr"] = T("튀르키예어"), ["nl"] = T("네덜란드어"), ["pl"] = T("폴란드어"), ["uk"] = T("우크라이나어"), ["sv"] = T("스웨덴어"),
        ["ms"] = T("말레이어"), ["fil"] = T("필리핀어"), ["tl"] = T("타갈로그어"),
    };

    public static readonly string[] Common = { "ko", "en", "ja", "zh-Hans", "zh-Hant", "es", "fr", "de", "ru", "pt", "vi", "th", "id" };
    private static readonly string[] Priority = { "ko", "en", "ja" };

    public static IReadOnlyList<(string Key, string Label, string Desc)> Modes => new[]
    {
        ("embed", T("영상에 넣기"), T("영상 파일 안에 자막 트랙으로 들어가요. 플레이어에서 켜고 끌 수 있어요.")),
        ("file", T(".srt 파일로 따로 저장"), T("영상 옆에 '제목.ko.srt' 처럼 따로 저장돼요. 편집 프로그램에서 쓰기 좋아요.")),
        ("both", T("둘 다"), T("영상에도 넣고 .srt 파일도 남겨요.")),
    };

    private static string? Name(string code) => Names.TryGetValue(code, out var n) ? n : null;

    public static string BaseName(string code) => Name(code.Split('-')[0]) ?? code;

    public static string Label(string code, string name = "")
    {
        var b = code.Split('-')[0];
        bool isOrig = code.EndsWith("-orig", StringComparison.Ordinal);
        var ko = Name(code) ?? Name(code.Replace("-orig", "")) ?? Name(b);
        var label = ko ?? (name.Length > 0 ? name : code);
        if (isOrig) label += T(" (원본 음성)");
        return $"{label}  [{code}]";
    }

    /// <summary>원본 음성 자막 먼저, 그다음 한국어·영어·일본어, 나머지는 이름순.</summary>
    public static (int Orig, int Pri, string Name) AutoSortKey(string code, string name)
    {
        bool orig = code.EndsWith("-orig", StringComparison.Ordinal) || name.ToLowerInvariant().Contains("original");
        var b = code.Split('-')[0];
        int pri = Array.IndexOf(Priority, b);
        if (pri < 0) pri = Priority.Length;
        return (orig ? 0 : 1, pri, (name.Length > 0 ? name : code).ToLowerInvariant());
    }

    public static IEnumerable<KeyValuePair<string, string>> SortAuto(IEnumerable<KeyValuePair<string, string>> items) =>
        items.OrderBy(kv => AutoSortKey(kv.Key, kv.Value).Orig)
            .ThenBy(kv => AutoSortKey(kv.Key, kv.Value).Pri)
            .ThenBy(kv => AutoSortKey(kv.Key, kv.Value).Name, StringComparer.Ordinal);

    public static IEnumerable<KeyValuePair<string, string>> SortManual(IEnumerable<KeyValuePair<string, string>> items) =>
        items.OrderBy(kv => AutoSortKey(kv.Key, kv.Value).Pri)
            .ThenBy(kv => AutoSortKey(kv.Key, kv.Value).Name, StringComparer.Ordinal);

    public static string DubName(string code) => Name(code) ?? Name(code.Split('-')[0]) ?? code;

    public static string Summarize(IReadOnlyList<string> langs, bool auto, string mode, bool audio, string dub = "")
    {
        if (langs.Count == 0)
            return dub.Length > 0 ? T("자막 없음 · 더빙 {dub_name}", ("dub_name", DubName(dub))) : T("자막: 없음");
        var names = langs.Select(BaseName).ToList();
        var shown = string.Join(", ", names.Take(3)) + (names.Count > 3 ? T(" 외 {v}개", ("v", names.Count - 3)) : "");
        var m = audio ? T("파일") : mode switch { "embed" => T("넣기"), "file" => T("파일"), "both" => T("넣기+파일"), _ => "" };
        var text = T("자막: {shown} ({m})", ("shown", shown), ("m", m));
        return dub.Length > 0 ? T("{text} · 더빙 {dub_name}", ("text", text), ("dub_name", DubName(dub))) : text;
    }

    /// <summary>설정의 기본 언어 중 이 영상에 있는 자막을 미리 골라둔다.</summary>
    public static (List<string> Langs, bool UsedAuto) DefaultSelection(MediaInfo info, string defaultLangs, bool allowAuto)
    {
        var wanted = (defaultLangs ?? "").Split(',').Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        if (wanted.Count == 0 || info.Kind != "video") return (new(), false);
        var picked = new List<string>();
        bool usedAuto = false;
        foreach (var w in wanted)
        {
            var match = info.Subtitles.Select(kv => kv.Key).FirstOrDefault(c => c == w || c.Split('-')[0] == w);
            if (match != null)
            {
                picked.Add(match);
                continue;
            }
            if (allowAuto)
            {
                var codes = info.AutoCaptions.Select(kv => kv.Key).ToList();
                var amatch = codes.FirstOrDefault(c => c == w || c == $"{w}-orig") ?? codes.FirstOrDefault(c => c.Split('-')[0] == w);
                if (amatch != null && !picked.Contains(amatch))
                {
                    picked.Add(amatch);
                    usedAuto = true;
                }
            }
        }
        return (picked, usedAuto);
    }
}

/// <summary>영상 하나의 태그 설정 (음원/영상).</summary>
public sealed class TagState
{
    public TagState(bool on = true, bool cover = true, Dictionary<string, string?>? values = null, bool smart = false)
    {
        On = on; Cover = cover; Values = values; Smart = smart;
    }

    public bool On { get; }
    public bool Cover { get; }
    /// <summary>영상: 직접 정한 값 / 재생목록: null</summary>
    public Dictionary<string, string?>? Values { get; }
    /// <summary>재생목록: 영상마다 자동 정리</summary>
    public bool Smart { get; }

    public static TagState ForInfo(MediaInfo? info, bool on, bool cover, bool clean)
    {
        if (info is { Kind: "video" })
        {
            var values = clean ? Tags.GuessTags(info) : Tags.RawTags(info);
            return new TagState(on, cover, values.ToDictionary(kv => kv.Key, kv => (string?)kv.Value), false);
        }
        return new TagState(on, cover, null, clean);
    }

    public string ButtonText()
    {
        if (!On) return T("태그: 끔");
        if (Values is { Count: > 0 })
        {
            var s = Tags.Summary(Values);
            return T("태그: ") + (s.Length > 0 ? s : T("켬"));
        }
        return Smart ? T("태그: 켬 (자동 정리)") : T("태그: 켬");
    }
}
