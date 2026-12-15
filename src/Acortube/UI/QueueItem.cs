using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>다운로드 목록의 한 줄 (납작한 행).</summary>
public sealed class QueueItem : Border
{
    private const int FreshMs = 9000;   // 방금 끝난 항목을 강조해서 보여주는 시간

    public DownloadJob Job { get; }
    public event Action<DownloadJob>? RemoveRequested;
    public event Action<DownloadJob>? RetryRequested;
    public event Action<DownloadJob>? OverwriteRequested;

    private readonly TextBlock _title, _meta;
    private readonly ProgressBar _bar;
    private readonly Button _overwrite, _retry, _cancel, _open, _more;
    private readonly Border _thumb;
    private string _lastState;
    private IDisposable? _freshTimer;

    /// <summary>'MP3 · 192k' / '1080p · MP4' 같은 형식 설명.</summary>
    public static List<string> FormatBits(DownloadJob job)
    {
        var o = job.Options;
        var bits = new List<string>();
        if (o.Mode == "audio")
        {
            bits.Add(DownloadOptions.AudioFormatLabel(o.AudioFormat).Split(' ')[0]);
            var q = (o.AudioQuality ?? "").ToUpperInvariant();
            if (q.EndsWith('K') && o.AudioFormat is "mp3" or "m4a" or "opus") bits.Add(q[..^1].TrimStart('0') + "k");
        }
        else
        {
            bits.Add(o.MaxHeight > 0 ? DownloadOptions.HeightLabel(o.MaxHeight).Split(' ')[0] : T("최고 화질"));
            bits.Add(o.Container.ToUpperInvariant());
        }
        return bits;
    }

    /// <summary>완료된 항목 아래 줄: 길이 · 크기 · 형식 · 저장 폴더.</summary>
    public static string DoneMeta(DownloadJob job)
    {
        var bits = new List<string>();
        if (job.Duration is > 0) bits.Add(Utils.HumanDuration(job.Duration));
        var path = job.FilePath;
        if (!string.IsNullOrEmpty(path) && File.Exists(path))
        {
            try { bits.Add(Utils.HumanSize(new FileInfo(path).Length)); } catch (Exception) { }
        }
        bits.AddRange(FormatBits(job));
        var folder = !string.IsNullOrEmpty(path)
            ? Path.GetFileName(Path.GetDirectoryName(path) ?? "")
            : Path.GetFileName(job.Options.OutputDir.TrimEnd('/', '\\'));
        if (!string.IsNullOrEmpty(folder)) bits.Add(folder);
        if (job.Skipped) bits.Insert(0, T("이미 받은 파일이라 건너뛰었어요"));
        return string.Join(" · ", bits);
    }

    public QueueItem(DownloadJob job)
    {
        Job = job;
        Classes.Add("queueItem");
        MinHeight = 62;
        Padding = new Thickness(12, 10, 6, 10);

        _thumb = new Border { Width = 72, Height = 40, CornerRadius = new CornerRadius(6), ClipToBounds = true, Background = Look.Brush(Look.Surface2) };
        _thumb.Child = Icons.Make(job.Options.Mode == "audio" ? "music" : "video", Look.Placeholder, 22);
        _thumb.VerticalAlignment = VerticalAlignment.Center;
        if (!string.IsNullOrEmpty(job.Thumbnail)) _ = LoadThumb(job.Thumbnail);

        _title = new TextBlock { Text = job.Title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        ToolTip.SetTip(_title, job.Title);
        _meta = new TextBlock { FontSize = 12, Foreground = Look.Brush(Look.Muted), TextTrimming = TextTrimming.CharacterEllipsis };
        _bar = new ProgressBar { Minimum = 0, Maximum = 1000, Margin = new Thickness(0, 4, 0, 0) };
        var mid = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, Children = { _title, _meta, _bar } };

        _overwrite = Kit.Btn(T("덮어쓰기"), "ghost", T("기존 파일을 덮어쓰고 새로 받기"), () => OverwriteRequested?.Invoke(Job));
        _retry = Kit.IconBtn("retry", T("다시 시도 (받던 부분부터 이어받기)"), () => RetryRequested?.Invoke(Job));
        _cancel = Kit.IconBtn("close", T("다운로드 취소"), () => Job.Cancel());
        _open = Kit.IconBtn("folder", T("파일 위치 열기"), Open);
        _more = Kit.IconBtn("kebab", T("더 보기"));
        _more.Click += (_, _) => MoreMenu();
        var btns = Kit.Row(0, _overwrite, _retry, _cancel, _open, _more);
        btns.VerticalAlignment = VerticalAlignment.Center;

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        grid.Children.Add(_thumb);
        Grid.SetColumn(mid, 1);
        grid.Children.Add(mid);
        Grid.SetColumn(btns, 2);
        grid.Children.Add(btns);
        Child = grid;

        _lastState = job.State;
        job.Changed += Refresh;
        DetachedFromVisualTree += (_, _) => { };
        Refresh();
    }

    public void Detach() => Job.Changed -= Refresh;

    private async Task LoadThumb(string url)
    {
        var bmp = await ThumbLoader.Load(url);
        if (bmp != null) _thumb.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
    }

    private void Open() => Utils.RevealInExplorer(Job.FilePath ?? Job.Options.OutputDir);

    private void SetFresh(bool on)
    {
        if (on) Classes.Add("fresh"); else Classes.Remove("fresh");
    }

    private void MoreMenu()
    {
        var j = Job;
        var items = new List<(string?, Action?, bool)>();
        if (j.State == JobState.Done)
        {
            items.Add((T("파일 위치 열기"), Open, true));
            if (j.Skipped) items.Add((T("덮어쓰고 다시 받기"), () => OverwriteRequested?.Invoke(j), true));
        }
        if (j.State is JobState.Failed or JobState.Canceled) items.Add((T("다시 시도"), () => RetryRequested?.Invoke(j), true));
        if (j.IsActive) items.Add((T("취소"), j.Cancel, true));
        if (j.Log.Count > 0)
            items.Add((T("로그 보기"), () =>
            {
                if (TopLevel.GetTopLevel(this) is Window w) _ = LogDialog.Show(w, T("로그 - {title}", ("title", j.Title)), j.Log);
            }, true));
        if (j.State != JobState.Running)
        {
            items.Add((null, null, true));
            items.Add((T("목록에서 지우기"), () => RemoveRequested?.Invoke(j), true));
        }
        Kit.ShowMenu(_more, items, PlacementMode.BottomEdgeAlignedRight);
    }

    public void Refresh()
    {
        var j = Job;
        var state = j.State;
        if (state == JobState.Done && _lastState != JobState.Done && !j.Skipped)
        {
            SetFresh(true);
            _freshTimer?.Dispose();
            _freshTimer = DispatcherTimer.RunOnce(() => SetFresh(false), TimeSpan.FromMilliseconds(FreshMs));
        }
        _lastState = state;
        string text, style;
        switch (state)
        {
            case JobState.Done:
                text = DoneMeta(j);
                style = j.Skipped ? Look.Warning : Look.Muted;
                break;
            case JobState.Failed:
                text = j.Error ?? j.Detail ?? T("실패");
                style = Look.Danger;
                break;
            case JobState.Canceled:
                text = string.IsNullOrEmpty(j.Detail) ? T("취소됨") : j.Detail;
                style = Look.Muted;
                break;
            case JobState.Queued:
                text = T("대기 중 · {join}", ("join", string.Join(" · ", FormatBits(j))));
                style = Look.Muted;
                break;
            default:
                text = j.Detail;
                style = Look.Muted;
                break;
        }
        _meta.Text = text;
        _meta.Foreground = Look.Brush(style);
        ToolTip.SetTip(_meta, state == JobState.Failed ? text : null);
        _bar.IsVisible = j.IsActive;
        if (state == JobState.Running && j.Fraction == null) _bar.IsIndeterminate = true;
        else
        {
            _bar.IsIndeterminate = false;
            _bar.Value = (j.Fraction ?? 0.0) * 1000;
        }
        foreach (var c in new[] { "done", "failed", "canceled" }) _bar.Classes.Remove(c);
        if (state is JobState.Done or JobState.Failed or JobState.Canceled) _bar.Classes.Add(state);
        _cancel.IsVisible = j.IsActive;
        _retry.IsVisible = state is JobState.Failed or JobState.Canceled;
        _open.IsVisible = state == JobState.Done;
        _overwrite.IsVisible = state == JobState.Done && j.Skipped;
    }
}
