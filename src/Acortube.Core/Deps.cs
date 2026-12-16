using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using static Acortube.Core.I18n;

namespace Acortube.Core;

/// <summary>외부 도구 하나 (yt-dlp, ffmpeg, JS 런타임).</summary>
public sealed class Tool
{
    public Tool(string name, string? path = null, bool managed = false)
    {
        Name = name; Path = path; Managed = managed;
    }

    public string Name { get; }
    public string? Path { get; set; }
    public string? Version { get; set; }
    /// <summary>Acortube bin 폴더에 설치된 것인지</summary>
    public bool Managed { get; set; }
    public bool Ok => !string.IsNullOrEmpty(Path);
}

/// <summary>사용할 수 있는 외부 도구들.</summary>
public sealed class Deps
{
    public Tool YtDlp { get; set; } = new("yt-dlp");
    public Tool Ffmpeg { get; set; } = new("ffmpeg");
    /// <summary>deno / node / bun 중 사용 가능한 것</summary>
    public Tool? Js { get; set; }

    /// <summary>yt-dlp 가 PATH 에서 못 찾는 경우에만 위치를 알려준다.</summary>
    public string? FfmpegLocation() =>
        Ffmpeg.Ok && Ffmpeg.Managed ? System.IO.Path.GetDirectoryName(Ffmpeg.Path) : null;

    public string? JsRuntimeArg() => Js is { Ok: true } ? $"{Js.Name}:{Js.Path}" : null;

    public List<string> MissingRequired()
    {
        var missing = new List<string>();
        if (!YtDlp.Ok) missing.Add("yt-dlp");
        if (!Ffmpeg.Ok) missing.Add("ffmpeg");
        if (Js == null) missing.Add("deno");
        return missing;
    }

    public static string Exe => OperatingSystem.IsWindows() ? ".exe" : "";

    private static string[] Candidates(string name) => name switch
    {
        "yt-dlp" => OperatingSystem.IsWindows()
            ? new[] { "yt-dlp.exe" }
            : new[] { "yt-dlp", OperatingSystem.IsMacOS() ? "yt-dlp_macos" : "yt-dlp_linux" },
        _ => new[] { name + Exe },
    };

    public static string Label(string key) => key switch
    {
        "yt-dlp" => T("yt-dlp (다운로드 엔진)"),
        "ffmpeg" => T("ffmpeg (영상·음성 합치기/변환)"),
        "deno" => T("Deno (유튜브 JS 처리)"),
        _ => key,
    };

    private static List<string> SearchDirs()
    {
        var dirs = new[] { Paths.BinDir(), System.IO.Path.Combine(Paths.AppRoot(), "bin") };
        var outList = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in dirs)
        {
            var key = System.IO.Path.GetFullPath(d).TrimEnd(System.IO.Path.DirectorySeparatorChar);
            if (seen.Add(key)) outList.Add(d);
        }
        return outList;
    }

    private static bool IsExecutable(string p)
    {
        if (!File.Exists(p)) return false;
        if (OperatingSystem.IsWindows()) return true;
        try
        {
            var mode = File.GetUnixFileMode(p);
            return (mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
        }
        catch (Exception) { return false; }
    }

    public static Tool FindTool(string name)
    {
        var managedDir = System.IO.Path.GetFullPath(Paths.BinDir()).TrimEnd(System.IO.Path.DirectorySeparatorChar);
        foreach (var d in SearchDirs())
        {
            foreach (var cand in Candidates(name))
            {
                var p = System.IO.Path.Combine(d, cand);
                if (IsExecutable(p))
                {
                    var parent = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(p)) ?? "";
                    return new Tool(name, p, string.Equals(parent, managedDir, StringComparison.OrdinalIgnoreCase));
                }
            }
        }
        foreach (var cand in Candidates(name))
        {
            var found = Which(cand);
            if (found != null) return new Tool(name, found);
        }
        return new Tool(name);
    }

    /// <summary>PATH 에서 실행 파일 찾기. 맥 앱은 PATH 가 짧아서 Homebrew 위치도 본다.</summary>
    public static string? Which(string cand)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        var dirs = path.Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (!OperatingSystem.IsWindows())
            foreach (var extra in new[] { "/opt/homebrew/bin", "/usr/local/bin" })
                if (!dirs.Contains(extra)) dirs.Add(extra);
        foreach (var d in dirs)
        {
            try
            {
                var p = System.IO.Path.Combine(d.Trim('"'), cand);
                if (IsExecutable(p)) return p;
            }
            catch (Exception) { }
        }
        return null;
    }

    public static string? ToolVersion(Tool tool)
    {
        if (tool.Path == null) return null;
        if (tool.Name is "ffmpeg" or "ffprobe")
        {
            var l = Proc.FirstLine(tool.Path, "-version");
            if (l == null) return null;
            var m = Regex.Match(l, @"version\s+(\S+)");
            return m.Success ? m.Groups[1].Value : l;
        }
        var line = Proc.FirstLine(tool.Path, "--version");
        if (line == null) return null;
        if (tool.Name == "deno")
        {
            var m = Regex.Match(line, @"deno\s+(\S+)");
            return m.Success ? m.Groups[1].Value : line;
        }
        return tool.Name == "node" ? line.TrimStart('v') : line;
    }

    public static int[] VersionTuple(string? v) =>
        Regex.Matches(v ?? "", @"\d+").Take(3).Select(m => int.TryParse(m.Value, out var i) ? i : 0).ToArray();

    /// <summary>도구를 찾고 버전까지 확인 (블로킹 - 백그라운드에서 호출).</summary>
    public static Deps CheckAll()
    {
        var deps = new Deps { YtDlp = FindTool("yt-dlp"), Ffmpeg = FindTool("ffmpeg") };
        deps.YtDlp.Version = ToolVersion(deps.YtDlp);
        if (deps.YtDlp.Path != null && deps.YtDlp.Version == null)
            deps.YtDlp.Path = null;   // 실행이 안 되는 깨진 파일
        deps.Ffmpeg.Version = ToolVersion(deps.Ffmpeg);

        // JS 런타임: deno 우선, 없으면 node(22+) / bun
        foreach (var name in new[] { "deno", "node", "bun" })
        {
            var t = FindTool(name);
            if (!t.Ok) continue;
            t.Version = ToolVersion(t);
            if (t.Version == null) continue;
            var vt = VersionTuple(t.Version);
            int major = vt.Length > 0 ? vt[0] : 0;
            if (name == "deno" && major < 2) continue;
            if (name == "node" && major < 22) continue;
            deps.Js = t;
            break;
        }
        return deps;
    }

    // ------------------------------------------------------------------
    // 자동 설치용 다운로드 주소 (GitHub 'latest' 릴리스)
    // ------------------------------------------------------------------
    public static string Arch() =>
        RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64";

    /// <summary>설치 가능한 도구면 내려받을 곳, 아니면 null.</summary>
    public static DownloadSpec? DownloadSpecFor(string name) =>
        DownloadSpecFor(name, OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "mac" : "linux", Arch());

    /// <summary>운영체제(windows/mac/linux)와 CPU(arm64/x64)를 정해서 (테스트용).</summary>
    internal static DownloadSpec? DownloadSpecFor(string name, string os, string arch)
    {
        const string gh = "https://github.com";
        bool win = os == "windows", mac = os == "mac";
        if (name == "yt-dlp")
        {
            if (win) return new($"{gh}/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe", null, SaveAs: "yt-dlp.exe");
            if (mac) return new($"{gh}/yt-dlp/yt-dlp/releases/latest/download/yt-dlp_macos", null, SaveAs: "yt-dlp");
            var asset = arch == "arm64" ? "yt-dlp_linux_aarch64" : "yt-dlp_linux";
            return new($"{gh}/yt-dlp/yt-dlp/releases/latest/download/{asset}", null, SaveAs: "yt-dlp");
        }
        if (name == "deno")
        {
            string asset = win
                ? (arch == "arm64" ? "deno-aarch64-pc-windows-msvc.zip" : "deno-x86_64-pc-windows-msvc.zip")
                : mac
                    ? (arch == "arm64" ? "deno-aarch64-apple-darwin.zip" : "deno-x86_64-apple-darwin.zip")
                    : (arch == "arm64" ? "deno-aarch64-unknown-linux-gnu.zip" : "deno-x86_64-unknown-linux-gnu.zip");
            return new($"{gh}/denoland/deno/releases/latest/download/{asset}", "zip", new[] { win ? "deno.exe" : "deno" });
        }
        if (name == "ffmpeg")
        {
            var b = $"{gh}/yt-dlp/FFmpeg-Builds/releases/download/latest";
            if (win)
            {
                var asset = arch == "arm64" ? "ffmpeg-master-latest-winarm64-gpl.zip" : "ffmpeg-master-latest-win64-gpl.zip";
                return new($"{b}/{asset}", "zip", new[] { "ffmpeg.exe", "ffprobe.exe" });
            }
            if (mac)
            {
                // macOS: Martin Riedl 정적 빌드 (Intel / Apple Silicon). ffmpeg 와 ffprobe 가 따로 된 zip
                var m = "https://ffmpeg.martin-riedl.de/redirect/latest/macos/" + (arch == "arm64" ? "arm64" : "amd64");
                return new($"{m}/release/ffmpeg.zip", "zip", new[] { "ffmpeg" },
                    Extra: new[] { new DownloadSpec($"{m}/release/ffprobe.zip", "zip", new[] { "ffprobe" }) });
            }
            // 리눅스: yt-dlp 가 만드는 빌드 (glibc 말고는 다른 라이브러리가 필요 없음). tar.xz 안의 bin/ffmpeg, bin/ffprobe
            var linux = arch == "arm64" ? "ffmpeg-master-latest-linuxarm64-gpl.tar.xz" : "ffmpeg-master-latest-linux64-gpl.tar.xz";
            return new($"{b}/{linux}", "tar.xz", new[] { "ffmpeg", "ffprobe" });
        }
        return null;
    }

    public static string ManualHint(string name) =>
        name == "ffmpeg"
            ? (OperatingSystem.IsMacOS() ? T("macOS 는 터미널에서 'brew install ffmpeg' 로 설치해 주세요.") : "sudo apt install ffmpeg")
            : "";
}

/// <summary>도구를 내려받을 주소. Archive 가 null 이면 실행 파일 하나를 SaveAs 이름으로 저장.</summary>
public sealed record DownloadSpec(string Url, string? Archive, string[]? Members = null, string? SaveAs = null,
    DownloadSpec[]? Extra = null);
