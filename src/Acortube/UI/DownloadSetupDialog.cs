using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>
/// '바로 받기'를 끈 상태에서 링크를 넣으면 뜨는 창: 받기 전에 형식·화질·저장 위치·자막·태그를 모두 고른다.
/// [다운로드]를 누르면 고른 값이 결과로 남는다 (형식·화질·포맷·저장 위치는 다음에도 기본값으로 쓰인다).
/// </summary>
public sealed class DownloadSetupDialog : DialogWindow
{
    private readonly MediaInfo _info;
    private readonly ComboBox _mode, _quality, _format;
    private readonly TextBlock _qualityLabel, _subsText, _tagsText;
    private readonly CheckBox _compat;
    private readonly Grid _compatRow;
    private readonly TextBox _dir;
    private readonly List<object> _qualityKeys = new();
    private readonly List<string> _formatKeys = new();
    private readonly Settings _s;

    // 결과
    public string Mode => _mode.SelectedIndex == 1 ? "audio" : "video";
    public int VideoHeight { get; private set; }
    public string Container { get; private set; } = "mp4";
    public string AudioFormat { get; private set; } = "mp3";
    public string AudioQuality { get; private set; } = "0";
    public bool CompatH264 => _compat.IsOn();
    public string Dir => (_dir.Text ?? "").Trim();
    public List<string> SubLangs { get; private set; }
    public bool SubAuto { get; private set; }
    public string SubMode { get; private set; }
    public string Dub { get; private set; }
    public TagState Tags { get; private set; }
    public TagState VTags { get; private set; }

    public DownloadSetupDialog(MediaInfo info, Settings s, IReadOnlyList<string> subLangs, bool subAuto, string dub,
        TagState tags, TagState vtags, Action? subscribe = null) : base(T("다운로드 설정"), 600)
    {
        _info = info;
        _s = s;
        SubLangs = subLangs.ToList();
        SubAuto = subAuto;
        SubMode = s.SubMode;
        Dub = dub;
        Tags = tags;
        VTags = vtags;
        VideoHeight = s.MaxHeight;
        Container = s.Container;
        AudioFormat = s.AudioFormat;
        AudioQuality = string.IsNullOrEmpty(s.AudioQuality) ? "0" : s.AudioQuality;

        // ---- 영상 정보 -------------------------------------------------
        var thumb = new Border { Width = 160, Height = 90, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 14, 0) };
        thumb.Classes.Add("thumb");
        _ = LoadThumb(thumb);
        var title = new TextBlock
        {
            Text = info.Title, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
            MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var metaBits = new List<string>();
        if (info.Kind == "playlist") metaBits.Add(T("재생목록 · {n}개", ("n", info.Entries.Count)));
        if (info.Uploader.Length > 0) metaBits.Add(info.Uploader);
        if (info.Kind == "video" && info.Duration is > 0) metaBits.Add(Utils.HumanDuration(info.Duration));
        var head = new DockPanel();
        DockPanel.SetDock(thumb, Dock.Left);
        head.Children.Add(thumb);
        head.Children.Add(Kit.Col(6, title, Kit.Text(string.Join(" · ", metaBits), "muted", wrap: true)));

        // ---- 형식 --------------------------------------------------------
        _mode = new ComboBox { ItemsSource = new[] { T("영상"), T("오디오") }, HorizontalAlignment = HorizontalAlignment.Stretch };
        _quality = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _format = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _qualityLabel = Kit.Text(T("화질"), "muted");
        _qualityLabel.VerticalAlignment = VerticalAlignment.Center;
        var qRow = new Grid { ColumnDefinitions = new ColumnDefinitions("100,*") };
        Grid.SetColumn(_quality, 1);
        qRow.Children.Add(_qualityLabel);
        qRow.Children.Add(_quality);
        _compat = Kit.Check(T("편집 호환 (H.264) 우선"), s.CompatH264);
        _compatRow = new Grid { ColumnDefinitions = new ColumnDefinitions("100,*") };
        Grid.SetColumn(_compat, 1);
        _compatRow.Children.Add(_compat);

        // ---- 저장 위치 -----------------------------------------------------
        _dir = new TextBox { Text = s.DownloadDir };
        var browse = Kit.Btn(T("찾아보기"), click: Browse);
        browse.Margin = new Thickness(8, 0, 0, 0);
        var dirRow = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        dirRow.Children.Add(browse);
        dirRow.Children.Add(_dir);

        // ---- 자막·태그 (영상마다 다른 값이라 기존 고르기 창을 그대로 쓴다) -------------
        _subsText = Kit.Text("", wrap: true);
        _subsText.VerticalAlignment = VerticalAlignment.Center;
        _tagsText = Kit.Text("", wrap: true);
        _tagsText.VerticalAlignment = VerticalAlignment.Center;
        var subsRow = ChangeRow(_subsText, ChooseSubs);
        var tagsRow = ChangeRow(_tagsText, ChooseTags);

        _mode.SelectedIndex = s.Mode == "audio" ? 1 : 0;
        Fill();
        _mode.SelectionChanged += (_, _) => { Keep(); Fill(); };
        _format.SelectionChanged += (_, _) => UpdateEnabled();

        SetBody(new ScrollViewer
        {
            Content = Kit.Col(12, head,
                Kit.Group(T("형식"), Kit.FormRow(T("종류"), _mode, 100), qRow, Kit.FormRow(T("포맷"), _format, 100), _compatRow),
                Kit.Group(T("저장 위치"), dirRow),
                Kit.Group(T("자막/더빙"), subsRow),
                Kit.Group(T("태그"), tagsRow)),
        });
        if (subscribe != null)   // 채널·재생목록이면 구독(새 영상 자동 받기)도 여기서
        {
            var sub = Kit.Btn(T("구독하기 (새 영상 자동 받기)"), "ghost", T("새 영상이 올라오면 정해 둔 설정으로 자동으로 받아요."), () =>
            {
                Close(false);
                subscribe();
            });
            LeftButtons.Children.Add(sub);
        }
        var ok = AddOk(T("다운로드"), Accept);
        ok.MinWidth = 120;
        AddCancel();
    }

    private static DockPanel ChangeRow(TextBlock text, Action click)
    {
        var b = Kit.Btn(T("바꾸기…"), click: click);
        b.Margin = new Thickness(8, 0, 0, 0);
        var row = new DockPanel();
        DockPanel.SetDock(b, Dock.Right);
        row.Children.Add(b);
        row.Children.Add(text);
        return row;
    }

    private async Task LoadThumb(Border thumb)
    {
        var bmp = await ThumbLoader.Load(_info.Thumbnail);
        if (bmp != null) thumb.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
    }

    private bool Audio => _mode.SelectedIndex == 1;

    /// <summary>지금 고른 화질·포맷을 기억해 둔다 (종류를 바꿨다 돌아와도 유지).</summary>
    private void Keep()
    {
        int qi = _quality.SelectedIndex, fi = _format.SelectedIndex;
        if (qi >= 0 && qi < _qualityKeys.Count)
        {
            if (_qualityKeys[qi] is int h) VideoHeight = h;
            else if (_qualityKeys[qi] is string aq) AudioQuality = aq;
        }
        if (fi >= 0 && fi < _formatKeys.Count)
        {
            if (DownloadOptions.VideoContainers.Contains(_formatKeys[fi])) Container = _formatKeys[fi];
            else AudioFormat = _formatKeys[fi];
        }
    }

    private void Fill()
    {
        _qualityKeys.Clear();
        _formatKeys.Clear();
        var q = new List<string>();
        var f = new List<string>();
        if (Audio)
        {
            _qualityLabel.Text = T("음질");
            foreach (var (key, label) in DownloadOptions.AudioQualities) { _qualityKeys.Add(key); q.Add(label); }
            foreach (var (key, label) in DownloadOptions.AudioFormats) { _formatKeys.Add(key); f.Add(label); }
            if (_info.Kind == "video" && _info.AudioSize is > 0)
                q[0] += $"  ≈ {Utils.HumanSize(_info.AudioSize)}";
        }
        else
        {
            _qualityLabel.Text = T("화질");
            bool isVideo = _info.Kind == "video";
            var heights = isVideo && _info.Heights.Count > 0 ? _info.Heights : DownloadOptions.HeightChoices.ToList();
            var best = isVideo ? _info.EstimatedSize(0) : null;
            _qualityKeys.Add(0);
            q.Add(T("최고 화질") + (best is > 0 ? $"  ≈ {Utils.HumanSize(best)}" : ""));
            foreach (var h in heights)
            {
                var size = isVideo ? _info.EstimatedSize(h) : null;
                var label = DownloadOptions.HeightLabel(h);
                if (isVideo && size is > 0) label += $"  ≈ {Utils.HumanSize(size)}";
                else if (!isVideo) label = T("최대 {label}", ("label", label));
                _qualityKeys.Add(h);
                q.Add(label);
            }
            foreach (var c in DownloadOptions.VideoContainers) { _formatKeys.Add(c); f.Add(c.ToUpperInvariant()); }
        }
        _quality.ItemsSource = q;
        _format.ItemsSource = f;
        if (Audio)
        {
            _quality.SelectedIndex = Math.Max(0, _qualityKeys.IndexOf(AudioQuality));
            _format.SelectedIndex = Math.Max(0, _formatKeys.IndexOf(AudioFormat));
        }
        else
        {
            int idx = _qualityKeys.IndexOf(VideoHeight);
            if (idx < 0 && VideoHeight > 0)   // 그 화질이 없으면 그보다 낮은 것 중 가장 높은 것
            {
                var lower = _qualityKeys.OfType<int>().Where(h => h > 0 && h <= VideoHeight).ToList();
                idx = lower.Count > 0 ? _qualityKeys.IndexOf(lower.Max()) : 0;
            }
            _quality.SelectedIndex = Math.Max(0, idx);
            _format.SelectedIndex = Math.Max(0, _formatKeys.IndexOf(Container));
        }
        UpdateEnabled();
        UpdateSummaries();
    }

    private void UpdateEnabled()
    {
        bool audio = Audio;
        bool qOn = !audio || (_format.SelectedIndex >= 0 && _format.SelectedIndex < _formatKeys.Count
                              && DownloadOptions.LossyAudio.Contains(_formatKeys[_format.SelectedIndex]));
        _quality.IsEnabled = qOn;
        ToolTip.SetTip(_quality, qOn ? null : T("무손실·원본 형식은 음질을 고르지 않아요"));
        _compatRow.IsVisible = !audio;
    }

    private void UpdateSummaries()
    {
        _subsText.Text = Langs.Summarize(SubLangs, SubAuto, SubMode, Audio, Dub);
        var t = (Audio ? Tags : VTags).ButtonText();
        _tagsText.Text = t;
    }

    private async void ChooseSubs()
    {
        bool audio = Audio;
        var dlg = new SubtitleDialog(_info, SubLangs, SubAuto, SubMode, audio, Dub);
        if (!await dlg.ShowFor(this)) return;
        var (langs, auto, mode) = dlg.ResultSelection();
        SubLangs = langs;
        SubAuto = auto;
        Dub = dlg.ResultDub();
        if (!audio) SubMode = mode;
        UpdateSummaries();
    }

    private async void ChooseTags()
    {
        bool audio = Audio;
        var dlg = new TagDialog(_info, audio ? Tags : VTags, audio);
        if (!await dlg.ShowFor(this)) return;
        if (audio) Tags = dlg.Result(); else VTags = dlg.Result();
        UpdateSummaries();
    }

    private async void Browse()
    {
        var start = await StorageProvider.TryGetFolderFromPathAsync(Directory.Exists(Dir) ? Dir : _s.DownloadDir);
        var res = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = T("저장 위치 선택"), SuggestedStartLocation = start, AllowMultiple = false,
        });
        var path = res.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) _dir.Text = path;
    }

    private bool Accept()
    {
        Keep();
        if (Dir.Length == 0)
        {
            _dir.Focus();
            return false;
        }
        return true;
    }
}
