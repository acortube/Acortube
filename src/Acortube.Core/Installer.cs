using System.Diagnostics;
using System.IO.Compression;
using static Acortube.Core.I18n;

namespace Acortube.Core;

/// <summary>GitHub 최신 릴리스에서 도구를 받아 Acortube 전용 bin 폴더에 설치.</summary>
public sealed class DepInstaller
{
    private readonly List<string> _names;
    private readonly CancellationTokenSource _cts = new();

    /// <summary>도구 이름, 받은 바이트, 전체 바이트(0=모름)</summary>
    public event Action<string, double, double>? Progress;
    public event Action<string>? Message;

    public DepInstaller(IEnumerable<string> names) => _names = names.ToList();

    public void Cancel() => _cts.Cancel();

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var c = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        c.DefaultRequestHeaders.UserAgent.ParseAdd($"{AppInfo.Name}/{AppInfo.Version}");
        return c;
    }

    /// <summary>(성공 여부, 요약)</summary>
    public async Task<(bool Ok, string Summary)> RunAsync()
    {
        var installed = new List<string>();
        var failed = new List<string>();
        foreach (var name in _names)
        {
            if (_cts.IsCancellationRequested) break;
            var spec = Deps.DownloadSpecFor(name);
            if (spec == null)
            {
                failed.Add(T("{name}: 이 운영체제에서는 자동 설치를 지원하지 않아요", ("name", name)));
                continue;
            }
            try
            {
                Message?.Invoke(T("{name} 내려받는 중…", ("name", name)));
                foreach (var part in new[] { spec }.Concat(spec.Extra ?? Array.Empty<DownloadSpec>()))
                    await InstallPartAsync(name, part).ConfigureAwait(false);
                installed.Add(name);
                Message?.Invoke(T("{name} 설치 완료", ("name", name)));
            }
            catch (OperationCanceledException)
            {
                failed.Add(T("{name}: 취소됨", ("name", name)));
                break;
            }
            catch (Exception ex)
            {
                failed.Add($"{name}: {ex.Message}");
                Message?.Invoke(T("{name} 설치 실패: {exc}", ("name", name), ("exc", ex.Message)));
            }
        }
        var summary = new List<string>();
        if (installed.Count > 0) summary.Add(T("설치됨: ") + string.Join(", ", installed));
        if (failed.Count > 0) summary.Add(T("실패: ") + string.Join(" / ", failed));
        return (failed.Count == 0, summary.Count > 0 ? string.Join("\n", summary) : T("변경 없음"));
    }

    private async Task DownloadAsync(string name, string url, string dest)
    {
        var ct = _cts.Token;
        if (url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))   // 테스트: 로컬 파일
        {
            File.Copy(new Uri(url).LocalPath, dest, overwrite: true);
            return;
        }
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        double total = resp.Content.Headers.ContentLength ?? 0;
        await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var fh = File.Create(dest);
        var buf = new byte[256 * 1024];
        double done = 0;
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        while (true)
        {
            idle.CancelAfter(TimeSpan.FromSeconds(60));   // 60초 동안 아무것도 안 오면 끊김
            int n;
            try { n = await src.ReadAsync(buf, idle.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new IOException(T("다운로드가 중간에 끊겼어요"));
            }
            if (n == 0) break;
            await fh.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
            done += n;
            Progress?.Invoke(name, done, total);
        }
        if (total > 0 && done < total) throw new IOException(T("다운로드가 중간에 끊겼어요"));
    }

    internal async Task InstallPartAsync(string name, DownloadSpec spec)
    {
        var targetDir = Paths.BinDir();
        var tmp = Path.Combine(targetDir, "tmp" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmp);
        try
        {
            var fname = spec.Url.Split('/').Last();
            var downloaded = Path.Combine(tmp, fname);
            await DownloadAsync(name, spec.Url, downloaded).ConfigureAwait(false);
            Message?.Invoke(T("{name} 설치하는 중…", ("name", name)));

            if (spec.Archive == null)
            {
                Place(downloaded, Path.Combine(targetDir, spec.SaveAs!));
                return;
            }
            var members = spec.Members ?? Array.Empty<string>();
            var extracted = new Dictionary<string, string>();
            var outDir = Path.Combine(tmp, "x");
            Directory.CreateDirectory(outDir);
            if (spec.Archive == "tar.xz")
            {
                // 리눅스 ffmpeg: tar.xz 는 .NET 만으로 못 풀어서 시스템의 tar 로 푼다 (리눅스는 기본으로 있음)
                await UntarAsync(downloaded, outDir).ConfigureAwait(false);
                foreach (var p in Directory.EnumerateFiles(outDir, "*", SearchOption.AllDirectories))
                {
                    var b = Path.GetFileName(p);
                    if (members.Contains(b) && !extracted.ContainsKey(b)) extracted[b] = p;
                }
            }
            else
            {
                using var zf = ZipFile.OpenRead(downloaded);
                foreach (var entry in zf.Entries)
                {
                    var b = entry.Name;   // 폴더 경로를 뺀 파일 이름
                    if (b.Length == 0 || !members.Contains(b) || extracted.ContainsKey(b)) continue;
                    var p = Path.Combine(outDir, b);
                    entry.ExtractToFile(p, overwrite: true);
                    extracted[b] = p;
                }
            }
            var missing = members.Where(m => !extracted.ContainsKey(m)).ToList();
            if (missing.Count > 0)
                throw new IOException(T("압축 파일에서 {names} 을(를) 찾지 못했어요", ("names", string.Join(", ", missing))));
            foreach (var (b, p) in extracted)
                Place(p, Path.Combine(targetDir, b));
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch (Exception) { }
        }
    }

    /// <summary>tar.xz 풀기 (시스템 tar: 리눅스 GNU tar, 윈도우·맥 bsdtar).</summary>
    private async Task UntarAsync(string archive, string outDir)
    {
        var psi = new ProcessStartInfo("tar") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "-xJf", archive, "-C", outDir }) psi.ArgumentList.Add(a);
        Process p;
        try { p = Process.Start(psi) ?? throw new IOException("tar"); }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new IOException(T("압축을 풀 'tar' 프로그램이 없어요. 패키지 관리자로 tar 와 xz 를 설치해 주세요."));
        }
        using (p)
        {
            var err = p.StandardError.ReadToEndAsync();
            _ = p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync(_cts.Token).ConfigureAwait(false);
            if (p.ExitCode != 0)
                throw new IOException(T("압축을 풀지 못했어요: {err}", ("err", (await err.ConfigureAwait(false)).Trim())));
        }
    }

    /// <summary>실행 권한을 주고 기존 파일을 안전하게 교체.</summary>
    private static void Place(string src, string dest)
    {
        if (!OperatingSystem.IsWindows())
        {
            var mode = File.GetUnixFileMode(src);
            File.SetUnixFileMode(src, mode | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute
                                      | UnixFileMode.UserRead | UnixFileMode.UserWrite);
            if (OperatingSystem.IsMacOS()) ClearQuarantine(src);
        }
        var old = dest + ".old";
        if (File.Exists(dest))
        {
            try
            {
                if (File.Exists(old)) File.Delete(old);
                File.Move(dest, old);
            }
            catch (Exception) { }
        }
        File.Move(src, dest, overwrite: true);
        try { if (File.Exists(old)) File.Delete(old); }
        catch (Exception) { }   // 윈도우에서 실행 중이면 다음 기회에 정리
    }

    private static void ClearQuarantine(string path)
    {
        try
        {
            var psi = new ProcessStartInfo("xattr") { UseShellExecute = false, CreateNoWindow = true };
            psi.ArgumentList.Add("-d");
            psi.ArgumentList.Add("com.apple.quarantine");
            psi.ArgumentList.Add(path);
            using var p = Process.Start(psi);
            p?.WaitForExit(5000);
        }
        catch (Exception) { }
    }

    /// <summary>이전 업데이트에서 남은 *.old 파일 정리.</summary>
    public static void CleanupOldFiles()
    {
        try
        {
            foreach (var p in Directory.GetFiles(Paths.BinDir(), "*.old"))
            {
                try { File.Delete(p); } catch (Exception) { }
            }
        }
        catch (Exception) { }
    }
}

/// <summary>Acortube 전용 yt-dlp 를 `yt-dlp -U` 로 업데이트.</summary>
public static class YtdlpUpdater
{
    /// <summary>(성공 여부, 마지막 줄). output 으로 줄마다 알린다.</summary>
    public static async Task<(bool Ok, string Last)> RunAsync(string ytdlpPath, Action<string>? output = null)
    {
        var psi = Proc.StartInfo(ytdlpPath, new[] { "--ignore-config", "-U" });
        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var last = "";
        var gate = new object();
        void OnLine(string? line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            lock (gate) last = line;
            output?.Invoke(line);
        }
        p.OutputDataReceived += (_, e) => OnLine(e.Data);
        p.ErrorDataReceived += (_, e) => OnLine(e.Data);
        try
        {
            p.Start();
        }
        catch (Exception)
        {
            return (false, T("실행 실패"));
        }
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try
        {
            await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Proc.KillTree(p);
            return (false, last);
        }
        p.WaitForExit();   // 남은 출력 이벤트까지 받기
        return (p.ExitCode == 0, last);
    }
}
