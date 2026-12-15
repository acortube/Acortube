namespace Acortube.Core;

/// <summary>다운로드 큐: 동시 실행 수 제한과 상태 관리. 화면 스레드에서만 쓴다.</summary>
public sealed class QueueManager
{
    public event Action<DownloadJob>? JobAdded;
    public event Action<DownloadJob>? JobRemoved;
    public event Action<DownloadJob>? JobFinished;
    public event Action? CountsChanged;
    /// <summary>성공 수, 실패 수 (이번 묶음)</summary>
    public event Action<int, int>? AllDone;

    public List<DownloadJob> Jobs { get; } = new();
    private readonly Func<Deps?> _depsProvider;
    public int MaxConcurrent { get; private set; }
    public bool Paused { get; private set; }
    private int _batchOk, _batchFail;
    /// <summary>목록에서 지웠지만 프로세스가 아직 끝나지 않은 작업</summary>
    private readonly List<DownloadJob> _dying = new();

    public QueueManager(Func<Deps?> depsProvider, int maxConcurrent = 2)
    {
        _depsProvider = depsProvider;
        MaxConcurrent = maxConcurrent;
    }

    public void Add(DownloadJob job)
    {
        job.Finished += OnJobFinished;
        job.Changed += RaiseCounts;
        Jobs.Add(job);
        JobAdded?.Invoke(job);
        RaiseCounts();
        Pump();
    }

    private void RaiseCounts() => CountsChanged?.Invoke();

    public void Remove(DownloadJob job, bool deletePartials = false)
    {
        if (!Jobs.Contains(job)) return;
        job.Finished -= OnJobFinished;
        bool wasRunning = job.State == JobState.Running;
        if (job.IsActive) job.Cancel();
        Jobs.Remove(job);
        job.Changed -= RaiseCounts;
        JobRemoved?.Invoke(job);
        RaiseCounts();
        if (wasRunning)
        {
            // 프로세스가 완전히 끝난 뒤에 파일을 지워야 함 (윈도우는 쓰는 중인 파일을 못 지움)
            _dying.Add(job);
            void Gone(DownloadJob j)
            {
                j.Finished -= Gone;
                if (deletePartials) j.DeletePartials();
                _dying.Remove(j);
                Pump();
            }
            job.Finished += Gone;
        }
        else if (deletePartials)
        {
            job.DeletePartials();
        }
        Pump();
    }

    public void Retry(DownloadJob job, bool overwrite = false)
    {
        job.Requeue(overwrite);
        RaiseCounts();
        Pump();
    }

    public void CancelAll()
    {
        bool wasPaused = Paused;
        Paused = true;   // 취소 도중 다음 작업이 시작되지 않게
        try
        {
            foreach (var j in Jobs.ToList()) if (j.State == JobState.Queued) j.Cancel();
            foreach (var j in Jobs.ToList()) if (j.State == JobState.Running) j.Cancel();
        }
        finally
        {
            Paused = wasPaused;
        }
    }

    public void ClearFinished(bool deletePartials = false)
    {
        foreach (var j in Jobs.Where(j => j.State is JobState.Done or JobState.Canceled or JobState.Failed).ToList())
            Remove(j, deletePartials && j.State != JobState.Done);
    }

    public void SetMaxConcurrent(int n)
    {
        MaxConcurrent = Math.Max(1, n);
        Pump();
    }

    public void SetPaused(bool paused)
    {
        Paused = paused;
        if (!paused) Pump();
    }

    public Dictionary<string, int> Counts()
    {
        var c = new Dictionary<string, int>
        {
            [JobState.Queued] = 0, [JobState.Running] = 0, [JobState.Done] = 0, [JobState.Failed] = 0, [JobState.Canceled] = 0,
        };
        foreach (var j in Jobs) c[j.State] = c.GetValueOrDefault(j.State) + 1;
        return c;
    }

    public int RunningCount() => Jobs.Count(j => j.State == JobState.Running);
    public bool HasActive() => Jobs.Any(j => j.IsActive);

    public void Pump()
    {
        if (Paused) return;
        if (!Jobs.Any(j => j.State == JobState.Queued))
        {
            RaiseCounts();
            return;
        }
        var deps = _depsProvider();
        if (deps == null || !deps.YtDlp.Ok)
        {
            // 도구 확인 전이거나 yt-dlp 가 없으면 대기 상태로 둔다 (설치되면 다시 시작)
            RaiseCounts();
            return;
        }
        while (RunningCount() < MaxConcurrent)
        {
            var busy = Jobs.Where(j => j.State == JobState.Running).Select(j => j.ConflictKey())
                .Concat(_dying.Where(j => j.State == JobState.Running).Select(j => j.ConflictKey()))
                .ToHashSet();
            var next = Jobs.FirstOrDefault(j => j.State == JobState.Queued && !busy.Contains(j.ConflictKey()));
            if (next == null) break;
            next.Start(deps);
        }
        RaiseCounts();
    }

    private void OnJobFinished(DownloadJob job)
    {
        if (job.State == JobState.Done) _batchOk++;
        else if (job.State == JobState.Failed) _batchFail++;
        JobFinished?.Invoke(job);
        Pump();
        if (!HasActive())
        {
            int ok = _batchOk, fail = _batchFail;
            _batchOk = _batchFail = 0;
            if (ok > 0 || fail > 0) AllDone?.Invoke(ok, fail);
        }
        RaiseCounts();
    }
}
