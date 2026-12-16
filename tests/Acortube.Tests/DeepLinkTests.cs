using Acortube.Core;

namespace Acortube.Tests;

/// <summary>acortube:// 링크 (브라우저 확장 → 앱).</summary>
public class DeepLinkTests
{
    private const string Watch = "https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PL123&t=42s";

    [Fact]
    public void MakeAndParseRoundtrip()
    {
        var link = DeepLink.Make(Watch);
        Assert.StartsWith("acortube://download?url=https%3A%2F%2F", link);
        Assert.Equal(Watch, DeepLink.Parse(link));
    }

    [Theory]
    [InlineData("acortube://https://youtu.be/dQw4w9WgXcQ", "https://youtu.be/dQw4w9WgXcQ")]
    [InlineData("acortube:https://youtu.be/dQw4w9WgXcQ", "https://youtu.be/dQw4w9WgXcQ")]
    [InlineData("ACORTUBE://download?url=https%3A%2F%2Fyoutu.be%2Fabc", "https://youtu.be/abc")]
    [InlineData("acortube://download/?x=1&url=https%3A%2F%2Fyoutu.be%2Fabc", "https://youtu.be/abc")]
    [InlineData("\"acortube://https%3A%2F%2Fyoutu.be%2Fabc\"", "https://youtu.be/abc")]
    [InlineData("acortube://https//youtu.be/abc", "https://youtu.be/abc")]
    [InlineData("acortube://download?url=https%3A%2F%2Fwww.youtube.com%2Fshorts%2Fabc%2F", "https://www.youtube.com/shorts/abc/")]
    public void ParsesVariants(string link, string expected) => Assert.Equal(expected, DeepLink.Parse(link));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://youtu.be/abc")]                                   // 그냥 주소는 링크가 아님
    [InlineData("acortube://download")]
    [InlineData("acortube://download?url=")]
    [InlineData("acortube://download?url=file%3A%2F%2F%2FC%3A%2Fx.exe")]   // http(s) 만
    [InlineData("acortube://download?url=javascript%3Aalert(1)")]
    [InlineData("acortube://download?url=https%3A%2F%2Fa%20b.com%2F")]     // 공백
    [InlineData("tubeget://https://youtu.be/abc")]
    public void RejectsOthers(string? link) => Assert.Null(DeepLink.Parse(link));

    [Fact]
    public void RejectsTooLong() =>
        Assert.Null(DeepLink.Parse("acortube://https://youtu.be/" + new string('a', 5000)));

    [Fact]
    public void FromArgsPicksFirstLink()
    {
        Assert.Null(DeepLink.FromArgs(null));
        Assert.Null(DeepLink.FromArgs(new[] { "--foo", "bar" }));
        Assert.Equal("https://youtu.be/abc", DeepLink.FromArgs(new[] { "--foo", "acortube://https://youtu.be/abc", "acortube://https://youtu.be/zzz" }));
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\Acortube\\Acortube.exe\" \"%1\"", "C:\\Program Files\\Acortube\\Acortube.exe")]
    [InlineData("C:\\Apps\\Acortube.exe \"%1\"", "C:\\Apps\\Acortube.exe")]
    [InlineData("C:\\Apps\\Acortube.exe", "C:\\Apps\\Acortube.exe")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ExeFromCommand(string? command, string? expected) => Assert.Equal(expected, DeepLink.ExeFromCommand(command));

    [Fact]
    public void SamePathIgnoresCaseAndDots()
    {
        var exe = Path.Combine(Path.GetTempPath(), "Acortube", "Acortube.exe");
        Assert.True(DeepLink.SamePath(exe, Path.Combine(Path.GetTempPath(), "Acortube", ".", "Acortube.exe")));
        Assert.False(DeepLink.SamePath(exe, Path.Combine(Path.GetTempPath(), "Other", "Acortube.exe")));
        if (OperatingSystem.IsWindows()) Assert.True(DeepLink.SamePath(exe, exe.ToUpperInvariant()));
    }

    [Fact]
    public void SingleInstanceMessage()
    {
        Assert.Equal("activate", SingleInstance.Message(null));
        Assert.Null(SingleInstance.UrlFromMessage("activate"));
        Assert.Null(SingleInstance.UrlFromMessage(null));
        Assert.Equal(Watch, SingleInstance.UrlFromMessage(SingleInstance.Message(Watch)));
        Assert.Null(SingleInstance.UrlFromMessage("open\nnot a url"));
    }

    [Fact]
    public void FindsExtensionFolderInRepo()
    {
        // 개발판과 같은 방법: 위로 올라가며 저장소 옆 Acortube-Extension 을 찾는다 (CI 는 저장소 안에 받아 둔다)
        var dir = DeepLink.ExtensionDir();
        Assert.NotNull(dir);
        Assert.True(File.Exists(Path.Combine(dir!, "manifest.json")));
        Assert.True(File.Exists(Path.Combine(dir!, "background.js")));
        Assert.True(File.Exists(Path.Combine(dir!, "content.js")));
    }

    [Fact]
    public void ExtensionMessagesMatch()
    {
        // 확장의 ko/en 문구 키가 같아야 한다 (한쪽만 빠지면 빈 메뉴가 뜬다)
        var dir = DeepLink.ExtensionDir()!;
        static HashSet<string> Keys(string f) =>
            System.Text.Json.JsonDocument.Parse(File.ReadAllText(f)).RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
        var en = Keys(Path.Combine(dir, "_locales", "en", "messages.json"));
        var ko = Keys(Path.Combine(dir, "_locales", "ko", "messages.json"));
        Assert.Equal(en.OrderBy(x => x), ko.OrderBy(x => x));
        var manifest = File.ReadAllText(Path.Combine(dir, "manifest.json"));
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(manifest, "__MSG_(\\w+)__"))
            Assert.Contains(m.Groups[1].Value, en);
        foreach (var js in new[] { "background.js", "content.js" })
        {
            var code = File.ReadAllText(Path.Combine(dir, js));
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(code, "getMessage\\(\"(\\w+)\"\\)"))
                Assert.Contains(m.Groups[1].Value, en);
        }
    }
}

public class LinuxDesktopTests
{
    [Fact]
    public void DesktopFileOpensLinksWithThisProgram()
    {
        var text = Acortube.UI.LinuxDesktop.Content("/home/me/Apps/Acortube 0.4/Acortube", "/home/me/.config/acortube/acortube.png");
        Assert.StartsWith("[Desktop Entry]\n", text);
        Assert.Contains("Exec=\"/home/me/Apps/Acortube 0.4/Acortube\" %u\n", text);
        Assert.Contains("MimeType=x-scheme-handler/acortube;\n", text);
        Assert.Contains("Icon=/home/me/.config/acortube/acortube.png\n", text);
    }

    [Theory]
    [InlineData("/opt/a/Acortube", "\"/opt/a/Acortube\"")]
    [InlineData("/opt/$x/a\"b", "\"/opt/\\$x/a\\\"b\"")]
    [InlineData("/opt/back\\slash`", "\"/opt/back\\\\slash\\`\"")]
    public void ExecPathIsQuoted(string path, string expected) =>
        Assert.Equal(expected, Acortube.UI.LinuxDesktop.Quote(path));
}
