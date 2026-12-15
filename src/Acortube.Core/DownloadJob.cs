using System.Diagnostics;
using System.Text.Json.Nodes;
using static Acortube.Core.I18n;

namespace Acortube.Core;

public static class JobState
{
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Done = "done";
    public const string Failed = "failed";
    public const string Canceled = "canceled";
}

/// <summary>다운로드 작업 하나 = yt-dlp 프로세스 하나. 이벤트는 만든 스레드(화면 스레드)에서 알린다.</summary>
public sealed class DownloadJob
{
    /// <summary>다운로드가 끝나고 합치기/변환하는 동안 보여줄 진행률</summary>
    public const double PostprocessFraction = 0.97;
    private const int LogLimit = 300;

    public event Action? Changed;
    public event Action<DownloadJob>? Finished;

    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Url { get; }
    public string Title { get; }
    public DownloadOptions Options { get; private set; }
    public string? Thumbnail { get; }
    public double? Duration { get; set; }

    public string State { get; private set; } = JobState.Queued;
    /// <summary>0~1 전체 진행률, null = 알 수 없음(막대 애니메이션)</summary>
    public double? Fraction { get; private set; }
    public string Detail { get; private set; } = T("대기 중");
    public string? FilePath { get; private set; }
    public string? Error { get; private set; }
    /// <summary>이미 있는 파일이라 건너뜀</summary>
    public bool Skipped { get; private set; }
    private readonly LinkedList<string> _log = new();
    /// <summary>받는 중에 생긴 임시 파일들 (정리용)</summary>
    public HashSet<string> PartialFiles { get; } = new();

    private readonly SynchronizationContext? _ctx;
    private readonly object _gate = new();
    private Process? _proc;
    private bool _cancelRequested;
    private List<double?> _streams = new();
    private int _streamIdx;
    private bool _dlStarted;
    private bool _sawDownload;
    private DateTime _startedAt = DateTime.Now;
    private int _generation;

    public DownloadJob(string url, string title, DownloadOptions options, string? thumbnail = null)
    {
        Url = url;
        Title = string.IsNullOrEmpty(title) ? url : title;
        Options = options;
        Thumbnail = thumbnail;
        _ctx = SynchronizationContext.Current;
    }

    public IReadOnlyList<string> Log
    {
        get { lock (_gate) return _log.ToList(); }
    }

    private void AddLog(string line)
    {
        lock (_gate)
        {
            _log.AddLast(line);
            while (_log.Count > LogLimit) _log.RemoveFirst();
        }
    }

    private void Post(Action a)
    {
        if (_ctx != null) _ctx.Post(_ => a(), null);
        else lock (_gate) a();
    }

    // ------------------------------------------------------------------
    // 저장/복원 (프로그램을 껐다 켜도 목록 유지)
    // ------------------------------------------------------------------
    public JsonObject ToJson()
    {
        var state = State is JobState.Queued or JobState.Running ? JobState.Queued : State;
        var partial = new JsonArray();
        foreach (var f in PartialFiles.OrderBy(x => x, StringComparer.Ordinal)) partial.Add(f);
        return new JsonObject
        {
            ["url"] = Url,
            ["title"] = Title,
            ["thumbnail"] = Thumbnail,
            ["duration"] = Duration,
            ["options"] = Options.ToJson(),
            ["state"] = state,
            ["error"] = Error,
            ["partial_files"] = partial,
        };
    }

    public static DownloadJob FromJson(JsonObject data)
    {
        var job = new DownloadJob(J.Str(data, "url"), J.Str(data, "title"),
            DownloadOptions.FromJson(J.Get(data, "options")), J.StrOrNull(data, "thumbnail"))
        {
            Duration = J.Num(data, "duration"),
        };
        if (J.Get(data, "partial_files") is JsonArray arr)
            foreach (var p in arr)
                if (p is JsonValue pv && pv.TryGetValue<string>(out var s)) job.PartialFiles.Add(s);
        var state = J.Str(data, "state");
        if (state is JobState.Failed or JobState.Canceled)
        {
            job.State = state;
            job.Error = J.StrOrNull(data, "error");
            job.Detail = job.Error ?? (state == JobState.Canceled ? T("취소됨 (다시 시도하면 이어받아요)") : T("실패"));
        }
        return job;
    }

    // ------------------------------------------------------------------
    /// <summary>같은 파일을 만들게 되는 작업끼리는 동시에 실행하지 않기 위한 키.</summary>
    public string ConflictKey()
    {
        var o = Options;
        var fmt = o.Mode == "audio" ? o.AudioFormat : o.Container;
        string dir;
        try { dir = Path.GetFullPath(o.OutputDir); } catch (Exception) { dir = o.OutputDir; }
        if (OperatingSystem.IsWindows()) dir = dir.ToLowerInvariant();
        return string.Join("\u0001", Url, dir, o.OutputTemplate(), o.Mode, fmt);
    }

    public bool IsActive => State is JobState.Queued or JobState.Running;

    public void Start(Deps deps)
    {
        if (State == JobState.Running) return;
        ResetRuntime();
        if (!deps.YtDlp.Ok)
        {
            Finish(JobState.Failed, T("yt-dlp가 설치되어 있지 않아요. [도구 상태]에서 설치해 주세요."));
            return;
        }
        State = JobState.Running;
        Detail = T("시작하는 중…");
        Fraction = null;
        Changed?.Invoke();

        var args = Options.BuildArgs(Url, deps);
        AddLog("$ yt-dlp " + string.Join(" ", args));
        var p = new Process { StartInfo = Proc.StartInfo(deps.YtDlp.Path!, args), EnableRaisingEvents = true };
        int gen = ++_generation;
        int pending = 3;   // stdout 끝, stderr 끝, 프로세스 끝을 모두 받은 뒤에 마무리
        void OneDone()
        {
            if (Interlocked.Decrement(ref pending) == 0)
            {
                int code;
                try { code = p.ExitCode; } catch (Exception) { code = -1; }
                Post(() => OnFinished(gen, code));
            }
        }
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) { OneDone(); return; }
            if (e.Data.Length > 0) { var line = e.Data; Post(() => { if (gen == _generation) HandleLine(line); }); }
        };
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null) { OneDone(); return; }
            if (e.Data.Length > 0) AddLog(e.Data);
        };
        p.Exited += (_, _) => OneDone();
        _proc = p;
        try
        {
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
        }
        catch (Exception)
        {
            _proc = null;
            p.Dispose();
            Finish(JobState.Failed, T("yt-dlp를 실행하지 못했어요. [도구 상태]에서 다시 설치해 주세요."));
        }
    }

    public void Cancel()
    {
        if (State == JobState.Queued)
        {
            Finish(JobState.Canceled);
            return;
        }
        if (State != JobState.Running) return;
        _cancelRequested = true;
        Detail = T("취소하는 중…");
        Changed?.Invoke();
        Proc.KillTree(_proc);
    }

    public void Requeue(bool overwrite = false)
    {
        if (State is not (JobState.Failed or JobState.Canceled or JobState.Done)) return;
        if (overwrite) Options = Options.With(o => o.Overwrite = true);
        ResetRuntime();
        State = JobState.Queued;
        Detail = T("대기 중");
        Fraction = null;
        Error = null;
        Changed?.Invoke();
    }

    /// <summary>완료되지 않은 작업의 임시 파일(.part, 조각, 중간 스트림, 자막) 삭제. 지운 개수 반환.</summary>
    public int DeletePartials()
    {
        if (State is JobState.Done or JobState.Running) return 0;
        var targets = new HashSet<string>();
        foreach (var f in PartialFiles)
        {
            var b = f.EndsWith(".part", StringComparison.Ordinal) ? f[..^5] : f;
            foreach (var cand in new[] { b, b + ".part", b + ".ytdl", f }) targets.Add(cand);
            try
            {
                var dir = Path.GetDirectoryName(b);
                var name = Path.GetFileName(b);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    foreach (var frag in Directory.GetFiles(dir))
                        if (Path.GetFileName(frag).StartsWith(name + ".part-Frag", StringComparison.Ordinal))
                            targets.Add(frag);
            }
            catch (Exception) { }
        }
        int removed = 0;
        foreach (var t in targets)
        {
            try
            {
                if (FilePath != null && Path.GetFullPath(t) == Path.GetFullPath(FilePath)) continue;
                if (File.Exists(t))
                {
                    File.Delete(t);
                    removed++;
                }
            }
            catch (Exception) { }
        }
        PartialFiles.Clear();
        return removed;
    }

    // ------------------------------------------------------------------
    private void ResetRuntime()
    {
        _cancelRequested = false;
        _streams = new();
        _streamIdx = 0;
        _dlStarted = false;
        _sawDownload = false;
        _startedAt = DateTime.Now;
        FilePath = null;
        Error = null;
        Skipped = false;
    }

    /// <summary>테스트용: 출력 한 줄을 처리한다.</summary>
    public void HandleLine(string line)
    {
        var parsed = ProgressParser.Parse(line);
        if (parsed == null)
        {
            AddLog(line);
            return;
        }
        switch (parsed.Kind)
        {
            case "progress":
                OnProgress(parsed.Progress!);
                break;
            case "streams":
                _dlStarted = true;
                _streams = parsed.Streams!;
                _streamIdx = 0;
                Detail = T("다운로드 준비 중…");
                Fraction = null;
                Changed?.Invoke();
                break;
            case "stage":
                if (parsed.Text == "postprocess")
                {
                    Detail = PostprocessLabel();
                    Fraction = _sawDownload ? PostprocessFraction : null;
                    Changed?.Invoke();
                }
                break;
            case "file":
                FilePath = parsed.Text;
                break;
        }
    }

    private string PostprocessLabel()
    {
        var o = Options;
        if (o.Mode == "audio") return T("음원으로 변환하는 중…");
        if (o.HasSubs || o.EmbedThumbnail) return T("영상·음성 합치고 정리하는 중…");
        return T("영상·음성 합치는 중…");
    }

    private void OnProgress(Progress p)
    {
        if (p.TmpFilename != null) PartialFiles.Add(p.TmpFilename);
        if (!_dlStarted) return;   // 자막/썸네일 같은 부가 파일 다운로드 - 진행률에는 반영하지 않음
        _sawDownload = true;
        if (p.Status == "finished")
        {
            _streamIdx++;
            if (_streams.Count > 0)
                Fraction = _streamIdx < _streams.Count
                    ? ProgressParser.OverallFraction(_streams, _streamIdx, 0.0) * PostprocessFraction
                    : PostprocessFraction;
            Changed?.Invoke();
            return;
        }
        if (p.Status != "downloading") return;
        var kind = p.StreamKind;
        int n = _streams.Count;
        string label = Options.Mode == "audio" ? T("음원 받는 중")
            : kind == "audio" ? T("음성 받는 중")
            : kind == "video" ? T("영상 받는 중")
            : T("받는 중");
        if (n > 1) label += $" ({Math.Min(_streamIdx + 1, n)}/{n})";
        var cur = p.Fraction;
        if (cur == null && _streams.Count == 0)
            Fraction = null;
        else
        {
            var totalFrac = ProgressParser.OverallFraction(_streams.Count > 0 ? _streams : new List<double?> { null }, _streamIdx, cur);
            Fraction = totalFrac * PostprocessFraction;
        }
        var bits = new List<string> { label };
        if (Fraction != null) bits.Add((Fraction.Value * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "%");
        if (p.Total is > 0) bits.Add($"{Utils.HumanSize(p.Downloaded)} / {Utils.HumanSize(p.Total)}");
        else if (p.Downloaded is > 0) bits.Add(Utils.HumanSize(p.Downloaded));
        var speed = Utils.HumanSpeed(p.Speed);
        if (speed.Length > 0) bits.Add(speed);
        var eta = Utils.HumanEta(p.Eta);
        if (eta.Length > 0) bits.Add(eta);
        Detail = string.Join(" · ", bits);
        Changed?.Invoke();
    }

    private void OnFinished(int gen, int exitCode)
    {
        if (gen != _generation) return;
        var p = _proc;
        _proc = null;
        p?.Dispose();
        if (State != JobState.Running) return;
        if (_cancelRequested) Finish(JobState.Canceled);
        else if (exitCode == 0)
        {
            Skipped = LooksSkipped();
            Finish(JobState.Done);
        }
        else Finish(JobState.Failed, Errors.Explain(string.Join("\n", Log)));
    }

    /// <summary>테스트용: 프로세스 없이 끝난 것처럼 처리.</summary>
    public void SimulateExit(int exitCode)
    {
        State = JobState.Running;
        OnFinished(_generation, exitCode);
    }

    /// <summary>받은 데이터가 없고 결과 파일이 이번 작업 전에 이미 있었으면 '건너뜀'.</summary>
    private bool LooksSkipped()
    {
        if (_sawDownload || Options.Overwrite || FilePath == null) return false;
        try
        {
            return File.Exists(FilePath) && File.GetLastWriteTime(FilePath) < _startedAt.AddSeconds(-1);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void Finish(string state, string? error = null)
    {
        State = state;
        Error = error;
        if (state == JobState.Done)
        {
            Fraction = 1.0;
            Detail = Skipped ? T("이미 받은 파일이 있어서 건너뛰었어요") : T("완료");
            PartialFiles.Clear();
        }
        else if (state == JobState.Canceled) Detail = T("취소됨 (다시 시도하면 이어받아요)");
        else Detail = error ?? T("실패");
        Changed?.Invoke();
        Finished?.Invoke(this);
    }
}
