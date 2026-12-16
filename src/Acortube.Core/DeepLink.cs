using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Acortube.Core;

/// <summary>
/// acortube:// 링크 (브라우저 확장·웹 페이지에서 앱으로 영상 보내기).
///   acortube://download?url=https%3A%2F%2Fwww.youtube.com%2Fwatch%3Fv%3D...   (확장이 만드는 모양)
///   acortube://https://www.youtube.com/watch?v=...                            (손으로 쓰기 쉬운 모양)
/// 영상 주소는 http(s) 만 받는다. 그 밖의 것은 무시해서 웹 페이지가 엉뚱한 것을 시키지 못하게 한다.
/// </summary>
public static class DeepLink
{
    public const string Scheme = "acortube";
    private const int MaxLength = 4096;

    /// <summary>앱으로 보낼 링크 만들기.</summary>
    public static string Make(string url) => $"{Scheme}://download?url={Uri.EscapeDataString(url)}";

    /// <summary>acortube: 링크에서 영상 주소를 꺼낸다. 아니면 null.</summary>
    public static string? Parse(string? link)
    {
        var s = (link ?? "").Trim().Trim('"');
        if (s.Length == 0 || s.Length > MaxLength) return null;
        if (!s.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase)) return null;
        var rest = s[(Scheme.Length + 1)..].TrimStart('/');

        string candidate;
        if (rest.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("https:", StringComparison.OrdinalIgnoreCase)
            || rest.StartsWith("http//", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("https//", StringComparison.OrdinalIgnoreCase))
        {
            candidate = rest;   // acortube://https://... (브라우저가 콜론을 떼기도 한다)
        }
        else if (rest.StartsWith("http%3a", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("https%3a", StringComparison.OrdinalIgnoreCase))
        {
            candidate = SafeUnescape(rest);
        }
        else
        {
            var q = rest.IndexOf('?');
            if (q < 0) return null;
            candidate = "";
            foreach (var part in rest[(q + 1)..].Split('&'))
            {
                var eq = part.IndexOf('=');
                if (eq <= 0) continue;
                if (!part[..eq].Equals("url", StringComparison.OrdinalIgnoreCase)) continue;
                candidate = SafeUnescape(part[(eq + 1)..].Replace('+', ' '));
                break;
            }
        }
        candidate = candidate.Trim();
        // 브라우저가 acortube://https//www... 처럼 콜론을 떼는 경우
        if (candidate.StartsWith("https//", StringComparison.OrdinalIgnoreCase)) candidate = "https://" + candidate[7..];
        else if (candidate.StartsWith("http//", StringComparison.OrdinalIgnoreCase)) candidate = "http://" + candidate[6..];
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        return Utils.IsUrl(candidate) ? candidate : null;
    }

    /// <summary>명령줄 인수 중 첫 acortube: 링크의 영상 주소.</summary>
    public static string? FromArgs(IEnumerable<string>? args)
    {
        if (args == null) return null;
        foreach (var a in args)
        {
            var url = Parse(a);
            if (url != null) return url;
        }
        return null;
    }

    /// <summary>확장 프로그램 소스 폴더 이름 (앱 저장소 옆: D:\Acortube\Acortube-Extension).</summary>
    public const string ExtensionSourceName = "Acortube-Extension";

    /// <summary>
    /// 브라우저 확장 폴더 (manifest.json 이 있는 곳). 설치판·포터블은 실행 파일 옆 browser-extension,
    /// 맥은 Acortube.app/Contents/Resources/browser-extension, 개발판은 저장소 옆 Acortube-Extension. 없으면 null.
    /// </summary>
    public static string? ExtensionDir(string? baseDir = null)
    {
        var start = baseDir ?? AppContext.BaseDirectory;
        var candidates = new List<string>
        {
            Path.Combine(start, "browser-extension"),
            Path.Combine(start, "..", "Resources", "browser-extension"),
        };
        var d = new DirectoryInfo(start);
        for (int i = 0; i < 8 && d != null; i++, d = d.Parent)
            candidates.Add(Path.Combine(d.FullName, ExtensionSourceName));
        foreach (var c in candidates)
        {
            if (File.Exists(Path.Combine(c, "manifest.json"))) return Path.GetFullPath(c);
        }
        return null;
    }

    private static string SafeUnescape(string s)
    {
        try { return Uri.UnescapeDataString(s); }
        catch (Exception) { return s; }
    }

    // ------------------------------------------------------------------
    // Windows: acortube:// 를 이 프로그램에 연결 (설치 프로그램도 등록하지만,
    // 포터블·개발판은 직접 등록해야 한다). 맥은 Info.plist 로 등록된다.
    // ------------------------------------------------------------------
    private const string ClassKey = @"Software\Classes\" + Scheme;

    /// <summary>지금 acortube:// 를 여는 실행 파일 (없으면 null).</summary>
    [SupportedOSPlatform("windows")]
    public static string? RegisteredExe()
    {
        try
        {
            using var k = Registry.ClassesRoot.OpenSubKey($@"{Scheme}\shell\open\command");
            return ExeFromCommand(k?.GetValue("") as string);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static bool SamePath(string a, string b)
    {
        try { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }
        catch (Exception) { return false; }
    }

    /// <summary>"C:\...\Acortube.exe" "%1" 에서 실행 파일 경로.</summary>
    public static string? ExeFromCommand(string? command)
    {
        var c = (command ?? "").Trim();
        if (c.Length == 0) return null;
        if (c.StartsWith('"'))
        {
            var end = c.IndexOf('"', 1);
            return end > 1 ? c[1..end] : null;
        }
        var sp = c.IndexOf(' ');
        return sp > 0 ? c[..sp] : c;
    }

    /// <summary>
    /// acortube:// 를 이 실행 파일에 연결 (현재 사용자만). 이미 이 파일이면 그대로 둔다.
    /// force 가 아니면 다른 실행 파일이 살아 있을 때도 그대로 둔다. 연결을 바꿨으면 true.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static bool EnsureRegistered(string exePath, bool force = false)
    {
        try
        {
            var cur = RegisteredExe();
            if (cur != null && SamePath(cur, exePath)) return false;   // 이미 이 프로그램
            if (!force && cur != null && File.Exists(cur)) return false;   // 다른 Acortube 가 맡고 있음
            using var root = Registry.CurrentUser.CreateSubKey(ClassKey);
            root.SetValue("", "URL:Acortube");
            root.SetValue("URL Protocol", "");
            using (var icon = root.CreateSubKey("DefaultIcon")) icon.SetValue("", $"\"{exePath}\",0");
            using (var cmd = root.CreateSubKey(@"shell\open\command")) cmd.SetValue("", $"\"{exePath}\" \"%1\"");
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
