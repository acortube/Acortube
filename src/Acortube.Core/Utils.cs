using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using static Acortube.Core.I18n;

namespace Acortube.Core;

/// <summary>포맷팅/파일/URL 관련 작은 도우미들.</summary>
public static class Utils
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly Regex InvalidChars = new("[<>:\"/\\\\|?*\\x00-\\x1f]");
    private static readonly HashSet<string> Reserved = BuildReserved();

    private static HashSet<string> BuildReserved()
    {
        var s = new HashSet<string> { "CON", "PRN", "AUX", "NUL" };
        for (int i = 1; i < 10; i++) { s.Add("COM" + i); s.Add("LPT" + i); }
        return s;
    }

    public static string HumanSize(double? n)
    {
        if (n == null || n < 0) return "?";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double size = n.Value;
        foreach (var unit in units)
        {
            if (size < 1024 || unit == units[^1])
            {
                if (unit == "B") return $"{(long)size} {unit}";
                return size < 100 ? size.ToString("0.0", Inv) + " " + unit : size.ToString("0", Inv) + " " + unit;
            }
            size /= 1024;
        }
        return "?";
    }

    public static string HumanSpeed(double? bps) => bps is null or 0 ? "" : $"{HumanSize(bps)}/s";

    public static string HumanDuration(double? sec)
    {
        if (sec == null) return "";
        long s = (long)Math.Round(sec.Value, MidpointRounding.ToEven);
        long h = s / 3600, rem = s % 3600, m = rem / 60, ss = rem % 60;
        return h > 0 ? $"{h}:{m:00}:{ss:00}" : $"{m}:{ss:00}";
    }

    public static string HumanEta(double? sec) =>
        sec == null ? "" : T("남은 시간 {human_duration}", ("human_duration", HumanDuration(sec)));

    /// <summary>윈도우에서도 안전한 폴더/파일 이름으로 정리.</summary>
    public static string SanitizeFilename(string? name, int maxLen = 120)
    {
        name = InvalidChars.Replace(name ?? "", "_").Trim().TrimEnd('.', ' ');
        if (name.Length == 0) name = "untitled";
        if (Reserved.Contains(name.ToUpperInvariant().Split('.')[0])) name = "_" + name;
        if (name.Length > maxLen) name = name[..maxLen];
        name = name.TrimEnd('.', ' ');
        return name.Length == 0 ? "untitled" : name;
    }

    /// <summary>'90', '1:30', '01:02:03', '1:30.5' -> 초. 빈 값/잘못된 값은 null.</summary>
    public static double? ParseTimecode(string? text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0) return null;
        var parts = text.Split(':');
        if (parts.Length > 3) return null;
        double total = 0;
        foreach (var p in parts)
        {
            if (!double.TryParse(p, NumberStyles.Float, Inv, out var n) || n < 0) return null;
            total = total * 60 + n;
        }
        return total;
    }

    /// <summary>yt-dlp --download-sections 에 넘길 형식.</summary>
    public static string FormatTimecode(double sec)
    {
        long whole = (long)sec;
        double frac = sec - whole;
        long h = whole / 3600, rem = whole % 3600, m = rem / 60, s = rem % 60;
        var b = $"{h:00}:{m:00}:{s:00}";
        if (frac > 1e-6) b += frac.ToString("0.000", Inv)[1..];
        return b;
    }

    private static readonly Regex UrlRe = new(@"^https?://\S+$", RegexOptions.IgnoreCase);
    private static readonly Regex YtRe = new(
        @"^https?://(?:(?:www|m|music)\.)?(?:youtube\.com|youtu\.be|youtube-nocookie\.com)/\S*", RegexOptions.IgnoreCase);

    public static bool IsUrl(string? text) => UrlRe.IsMatch((text ?? "").Trim());
    public static bool IsYoutubeUrl(string? text) => YtRe.IsMatch((text ?? "").Trim());
    public static bool HasPlaylistParam(string? url) => Regex.IsMatch(url ?? "", @"[?&]list=[\w-]+");
    public static bool HasVideoParam(string? url) =>
        Regex.IsMatch(url ?? "", @"[?&]v=[\w-]+") || (url ?? "").Contains("youtu.be/");

    /// <summary>파일이면 선택된 상태로, 폴더면 그 폴더를 연다.</summary>
    public static void RevealInExplorer(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            bool isFile = File.Exists(path);
            string target = isFile || Directory.Exists(path) ? path : (Path.GetDirectoryName(path) ?? path);
            if (OperatingSystem.IsWindows())
            {
                var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
                if (isFile) { psi.ArgumentList.Add("/select,"); psi.ArgumentList.Add(path); }
                else psi.ArgumentList.Add(target);
                Process.Start(psi);
            }
            else if (OperatingSystem.IsMacOS())
            {
                var psi = new ProcessStartInfo("open");
                if (isFile) psi.ArgumentList.Add("-R");
                psi.ArgumentList.Add(isFile ? path : target);
                Process.Start(psi);
            }
            else
            {
                var psi = new ProcessStartInfo("xdg-open");
                psi.ArgumentList.Add(isFile ? (Path.GetDirectoryName(path) ?? path) : target);
                Process.Start(psi);
            }
        }
        catch (Exception) { }
    }

    /// <summary>파일이나 주소를 기본 프로그램으로 연다.</summary>
    public static void OpenWithShell(string target)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            else
            {
                var psi = new ProcessStartInfo(OperatingSystem.IsMacOS() ? "open" : "xdg-open");
                psi.ArgumentList.Add(target);
                Process.Start(psi);
            }
        }
        catch (Exception) { }
    }

    public static string NowIso() => DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", Inv);

    /// <summary>파이썬 isoformat 날짜 읽기 (실패하면 null).</summary>
    public static DateTime? ParseIso(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        return DateTime.TryParse(s, Inv, DateTimeStyles.AssumeLocal, out var d) ? d : null;
    }
}
