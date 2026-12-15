using System.Text.Json;
using System.Text.Json.Nodes;
using static Acortube.Core.I18n;

namespace Acortube.Core;

public sealed record FetchResult(MediaInfo? Info, string Url, string? Error, string Log);

/// <summary>영상/재생목록 정보 조회 (yt-dlp -J). 한 번에 하나만.</summary>
public sealed class InfoFetcher
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(120);
    private CancellationTokenSource? _cts;

    public bool Busy => _cts != null;

    public void Abort()
    {
        _cts?.Cancel();
        _cts = null;
    }

    /// <summary>취소되면 null.</summary>
    public async Task<FetchResult?> FetchAsync(string url, Deps deps, bool playlist, string cookiesBrowser = "")
    {
        Abort();
        if (!deps.YtDlp.Ok)
            return new FetchResult(null, url, T("yt-dlp가 설치되어 있지 않아요. [도구 상태]에서 설치해 주세요."), "");
        var cts = new CancellationTokenSource();
        _cts = cts;
        ProcResult r;
        try
        {
            r = await Proc.RunAsync(deps.YtDlp.Path!, DownloadOptions.InfoArgs(url, playlist, cookiesBrowser, deps), Timeout, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            if (_cts == cts) _cts = null;
        }
        if (cts.IsCancellationRequested) return null;
        if (r.FailedToStart)
            return new FetchResult(null, url, T("yt-dlp를 실행하지 못했어요. [도구 상태]에서 다시 설치해 주세요."), "");
        var errText = r.StdErr;
        if (r.TimedOut)
            return Fail(url, T("정보를 불러오는 데 너무 오래 걸려요. 인터넷 연결을 확인하고 다시 시도해 주세요."), errText);
        var outText = r.StdOut.Trim();
        if (r.ExitCode != 0 && outText.Length == 0)
            return Fail(url, Errors.Explain(errText), errText);
        // -J 는 한 줄짜리 JSON. 앞에 다른 출력이 섞였을 때를 대비해 마지막 JSON 줄을 사용
        JsonNode? data = null;
        string line = "";
        foreach (var l in Proc.JsonLinesFromEnd(outText))
        {
            try
            {
                data = JsonNode.Parse(l);
                line = l;
                break;
            }
            catch (JsonException) { }
        }
        if (data == null)
            return Fail(url, errText.Trim().Length > 0 ? Errors.Explain(errText) : T("정보를 읽지 못했어요."), errText);
        SaveDiag("last_info.json", line);
        try
        {
            return new FetchResult(MediaInfo.Parse(data), url, null, errText);
        }
        catch (Exception ex)
        {
            return Fail(url, T("정보를 해석하지 못했어요: {exc}", ("exc", ex.Message)), errText);
        }
    }

    private static FetchResult Fail(string url, string message, string log)
    {
        SaveDiag("last_error.txt", $"URL: {url}\n\n{log}");
        return new FetchResult(null, url, message, log);
    }

    /// <summary>문제가 생겼을 때 확인할 수 있게 마지막 조회 결과를 남겨둔다.</summary>
    private static void SaveDiag(string name, string text)
    {
        try { File.WriteAllText(Path.Combine(Paths.DataDir(), name), text, new System.Text.UTF8Encoding(false)); }
        catch (Exception) { }
    }
}
