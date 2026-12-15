using System.Text.Json;
using System.Text.RegularExpressions;

namespace Acortube.Tests;

/// <summary>다국어: 번역 누락·자리표시자·언어 전환 (파이썬판 test_i18n.py) + 버전 맞춤.</summary>
[Collection("global")]
public class I18nTests
{
    private static readonly Regex Placeholder = new(@"\{\w+\}|%\(\w+\)\w");
    private static readonly HashSet<string> ExtraOk = new() { "베타", "알파" };
    private static readonly HashSet<string> BilingualOk = new() { "언어 / Language" };

    private static Dictionary<string, string> English()
    {
        var path = Path.Combine(TestSetup.RepoRoot(), "src", "Acortube.Core", "Locales", "en.json");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))!;
    }

    /// <summary>소스의 T("…") 글 (주석은 빼고)</summary>
    private static HashSet<string> SourceKeys()
    {
        var keys = new HashSet<string>();
        var call = new Regex(@"\bT\(\s*""((?:[^""\\]|\\.)*)""");
        foreach (var f in Directory.EnumerateFiles(Path.Combine(TestSetup.RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
            foreach (var line in File.ReadLines(f))
            {
                if (line.TrimStart().StartsWith("//")) continue;
                foreach (Match m in call.Matches(line))
                    keys.Add(Regex.Unescape(m.Groups[1].Value));
            }
        }
        return keys;
    }

    [Fact]
    public void EveryTextHasEnglish()
    {
        var en = English();
        var missing = SourceKeys().Where(k => Regex.IsMatch(k, "[가-힣]") && !en.ContainsKey(k)).Order().ToList();
        Assert.True(missing.Count == 0, $"영어 번역이 없는 글 {missing.Count}개: {string.Join(" | ", missing.Take(5))}");
    }

    [Fact]
    public void PlaceholdersMatch()
    {
        var bad = English().Where(kv =>
            !Placeholder.Matches(kv.Key).Select(m => m.Value).Order().SequenceEqual(Placeholder.Matches(kv.Value).Select(m => m.Value).Order()))
            .Select(kv => kv.Key).ToList();
        Assert.True(bad.Count == 0, $"자리표시자가 다른 번역: {string.Join(" | ", bad.Take(5))}");
    }

    [Fact]
    public void TranslationsAreNotEmptyOrKorean()
    {
        var bad = English().Where(kv => kv.Value.Trim().Length == 0 || (Regex.IsMatch(kv.Value, "[가-힣]") && !BilingualOk.Contains(kv.Key)))
            .Select(kv => kv.Key).ToList();
        Assert.True(bad.Count == 0, $"비었거나 한글이 남은 번역: {string.Join(" | ", bad.Take(5))}");
    }

    [Fact]
    public void SwitchingLanguage()
    {
        try
        {
            Assert.Equal("ko", I18n.SetLanguage("ko"));
            Assert.Equal("설정", I18n.T("설정"));
            Assert.Equal("en", I18n.SetLanguage("en"));
            Assert.Equal("Settings", I18n.T("설정"));
            Assert.Equal("번역이 없는 문장", I18n.T("번역이 없는 문장"));
            Assert.Equal("ffmpeg installed", I18n.T("{name} 설치 완료", ("name", "ffmpeg")));
            Assert.Equal("ko", I18n.SetLanguage("zz"));
        }
        finally
        {
            I18n.SetLanguage("ko");
        }
    }

    [Fact]
    public void ResolvePreference()
    {
        Assert.Equal("ko", I18n.Resolve("ko"));
        Assert.Equal("en", I18n.Resolve("en"));
        Assert.True(I18n.IsSupported(I18n.Resolve("auto")));
        Assert.True(I18n.IsSupported(I18n.Resolve("nonsense")));
    }

    [Fact]
    public void SettingsRoundtripAndPythonFile()
    {
        var s = new Settings();
        Assert.Equal("auto", s.Language);
        s.Language = "en";
        s.Save();
        Assert.Equal("en", Settings.Load().Language);
        s.Language = "xx";
        s.Save();
        Assert.Equal("auto", Settings.Load().Language);
        // 파이썬판이 저장한 파일 (BOM, 모르는 항목, 문자열 숫자) 도 읽는다
        File.WriteAllText(Settings.FilePath(), "\uFEFF" + """{"language": "ko", "max_concurrent": "3", "splitter_sizes": "433,327", "close_to_tray": 1}""");
        var py = Settings.Load();
        Assert.Equal(3, py.MaxConcurrent);
        Assert.True(py.CloseToTray);
        new Settings().Save();
    }

    [Fact]
    public void VersionIsTheSameEverywhere()
    {
        var root = TestSetup.RepoRoot();
        var props = File.ReadAllText(Path.Combine(root, "Directory.Build.props"));
        Assert.Contains($"<Version>{AppInfo.Version}</Version>", props);
        var iss = File.ReadAllText(Path.Combine(root, "installer", "Acortube.iss"));
        Assert.Contains($"#define MyAppVersion \"{AppInfo.Version}\"", iss);
    }
}
