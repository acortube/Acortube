using System.Diagnostics;
using System.Text;

namespace Acortube.Core;

/// <summary>외부 프로그램(yt-dlp 등) 실행 공통 처리.</summary>
public static class Proc
{
    public static ProcessStartInfo StartInfo(string program, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        psi.Environment["PYTHONUTF8"] = "1";
        return psi;
    }

    /// <summary>yt-dlp 와 그 자식(ffmpeg 등)을 모두 종료.</summary>
    public static void KillTree(Process? p)
    {
        if (p == null) return;
        try
        {
            if (!p.HasExited) p.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            try { p.Kill(); } catch (Exception) { }
        }
    }

    /// <summary>실행해서 출력을 모두 받는다 (취소/시간 초과 시 프로세스 트리 종료).</summary>
    public static async Task<ProcResult> RunAsync(string program, IEnumerable<string> args, TimeSpan timeout,
        CancellationToken ct = default)
    {
        using var p = new Process { StartInfo = StartInfo(program, args) };
        try
        {
            if (!p.Start()) return new ProcResult(-1, "", "", false, true);
        }
        catch (Exception ex)
        {
            return new ProcResult(-1, "", ex.Message, false, true);
        }
        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        bool timedOut = false;
        try
        {
            await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = !ct.IsCancellationRequested;
            KillTree(p);
            try { await p.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
            catch (Exception) { }
            if (ct.IsCancellationRequested)
            {
                ct.ThrowIfCancellationRequested();
            }
        }
        string so = "", se = "";
        try { so = await outTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); } catch (Exception) { }
        try { se = await errTask.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); } catch (Exception) { }
        int code = -1;
        try { code = p.ExitCode; } catch (Exception) { }
        return new ProcResult(code, so, se, timedOut, false);
    }

    /// <summary>프로그램 --version 처럼 짧게 실행해서 stdout 첫 줄 (실패하면 null).</summary>
    public static string? FirstLine(string program, string flag, int timeoutMs = 30000)
    {
        try
        {
            using var p = new Process { StartInfo = StartInfo(program, new[] { flag }) };
            p.Start();
            var outTask = p.StandardOutput.ReadToEndAsync();
            var errTask = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs))
            {
                KillTree(p);
                return null;
            }
            var text = outTask.Result.Trim();
            _ = errTask.Result;
            if (p.ExitCode != 0 && text.Length == 0) return null;
            return text.Length > 0 ? text.Split('\n')[0].Trim() : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>JSON 이 한 줄로 오는 출력에서 마지막 JSON 줄.</summary>
    public static IEnumerable<string> JsonLinesFromEnd(string output)
    {
        var lines = output.Split('\n');
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            var l = lines[i].Trim();
            if (l.StartsWith('{')) yield return l;
        }
    }
}

public sealed record ProcResult(int ExitCode, string StdOut, string StdErr, bool TimedOut, bool FailedToStart);
