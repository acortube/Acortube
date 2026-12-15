using System.Globalization;
using System.Text.Json;

namespace Acortube.Core;

/// <summary>
/// 다국어(i18n) 지원. 화면에 보이는 글은 한국어 원문을 그대로 키로 쓰는 <c>T("한국어 문장")</c> 으로 감싼다.
/// 번역이 없으면 한국어 원문이 그대로 나온다. 값이 들어가는 문장은 <c>T("{n}개 선택", ("n", 3))</c>.
/// 언어는 프로그램을 켤 때 한 번 정해진다. 우선순위: 환경변수 TUBEGET_LANG > 설정의 language > 시스템 언어.
/// </summary>
public static class I18n
{
    public static readonly IReadOnlyList<(string Code, string Name)> Languages = new[]
    {
        ("ko", "한국어"),
        ("en", "English"),
    };
    public const string DefaultLanguage = "ko";
    public const string Auto = "auto";

    private static Dictionary<string, string> _translations = new();
    private static string _current = DefaultLanguage;
    private static bool _initialized;

    public static string Current { get { EnsureInit(); return _current; } }

    public static bool IsSupported(string? code) => Languages.Any(l => l.Code == code);

    public static string SystemLanguage()
    {
        var name = CultureInfo.CurrentUICulture.Name;
        if (string.IsNullOrEmpty(name)) name = Environment.GetEnvironmentVariable("LANG") ?? "";
        return name.StartsWith("ko", StringComparison.OrdinalIgnoreCase) ? "ko" : "en";
    }

    public static string Resolve(string? preference) => IsSupported(preference) ? preference! : SystemLanguage();

    public static string SetLanguage(string code)
    {
        _initialized = true;
        _current = IsSupported(code) ? code : DefaultLanguage;
        _translations = _current == "en" ? Load("en") : new Dictionary<string, string>();
        return _current;
    }

    public static Dictionary<string, string> Load(string code)
    {
        var asm = typeof(I18n).Assembly;
        using var s = asm.GetManifestResourceStream($"Acortube.Core.Locales.{code}.json");
        if (s == null) return new();
        return JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? new();
    }

    private static string StoredPreference()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Paths.DataDir(), "settings.json")));
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("language", out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString() ?? Auto;
        }
        catch (Exception) { }
        return Auto;
    }

    private static void EnsureInit()
    {
        if (_initialized) return;
        var env = Environment.GetEnvironmentVariable("TUBEGET_LANG");
        SetLanguage(Resolve(string.IsNullOrEmpty(env) ? StoredPreference() : env));
    }

    /// <summary>한국어 원문 → 현재 언어의 글. 번역이 없으면 원문.</summary>
    public static string T(string text)
    {
        EnsureInit();
        if (_translations.Count == 0) return text;
        return _translations.TryGetValue(text, out var t) ? t : text;
    }

    /// <summary>자리표시자 {name} 을 채운 번역.</summary>
    public static string T(string text, params (string Name, object? Value)[] args)
    {
        var s = T(text);
        foreach (var (name, value) in args)
            s = s.Replace("{" + name + "}", Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
        return s;
    }
}
