using System.Globalization;
using System.Text.Json.Nodes;

namespace Acortube.Core;

/// <summary>yt-dlp JSON 을 파이썬처럼 너그럽게 읽는 도우미.</summary>
internal static class J
{
    public static JsonNode? Get(JsonObject? o, string key) =>
        o != null && o.TryGetPropertyValue(key, out var v) ? v : null;

    /// <summary>문자열 값 (없거나 null 이면 ""; 숫자 등은 문자열로).</summary>
    public static string Str(JsonObject? o, string key)
    {
        var n = Get(o, key);
        if (n is not JsonValue v) return "";
        if (v.TryGetValue<string>(out var s)) return s;
        if (v.TryGetValue<bool>(out var b)) return b ? "True" : "False";
        if (v.TryGetValue<double>(out var d)) return d.ToString(CultureInfo.InvariantCulture);
        return v.ToJsonString();
    }

    public static string? StrOrNull(JsonObject? o, string key)
    {
        var s = Str(o, key);
        return s.Length == 0 ? null : s;
    }

    /// <summary>파이썬 `a or b or c` 처럼 비어 있지 않은 첫 값.</summary>
    public static string First(JsonObject? o, params string[] keys)
    {
        foreach (var k in keys)
        {
            var s = Str(o, k);
            if (s.Length > 0) return s;
        }
        return "";
    }

    public static double? Num(JsonObject? o, string key)
    {
        var n = Get(o, key);
        if (n is not JsonValue v) return null;
        if (v.TryGetValue<bool>(out _)) return null;
        if (v.TryGetValue<double>(out var d)) return d;
        return null;
    }

    public static int? Int(JsonObject? o, string key)
    {
        var n = Get(o, key);
        if (n is not JsonValue v) return null;
        if (v.TryGetValue<bool>(out _)) return null;
        if (v.TryGetValue<long>(out var l)) return (int)l;
        return null;
    }

    public static bool Truthy(JsonObject? o, string key) => Settings.Truthy(Get(o, key));

    public static IEnumerable<JsonObject> Objects(JsonObject? o, string key) =>
        Get(o, key) is JsonArray a ? a.OfType<JsonObject>() : Enumerable.Empty<JsonObject>();
}
