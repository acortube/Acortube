using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>
/// 구독 저장 폴더: [찾아보기]로 고르면 그 폴더에 바로, 이름만 두면 기본 저장 위치 안의 그 이름 폴더에 받는다.
/// </summary>
public sealed class SubFolderBox : StackPanel
{
    private readonly TextBox _box;
    private readonly TextBlock _hint;
    private readonly string _baseDir;

    public SubFolderBox(string folder, string baseDir)
    {
        _baseDir = baseDir;
        Spacing = 6;
        _box = new TextBox { Text = folder, Watermark = T("비우면 채널·재생목록 이름") };
        var browse = Kit.Btn(T("찾아보기"), click: Browse);
        browse.Margin = new Thickness(8, 0, 0, 0);
        var row = new DockPanel();
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(browse);
        row.Children.Add(_box);
        _hint = Kit.Text("", "small", wrap: true);
        _box.TextChanged += (_, _) => UpdateHint();
        Children.Add(row);
        Children.Add(_hint);
        UpdateHint();
    }

    public string Value => (_box.Text ?? "").Trim();

    private void UpdateHint()
    {
        var v = Value;
        _hint.Text = Path.IsPathRooted(v)
            ? T("이 폴더에 바로 받아요.")
            : T("{base} 안의 이 폴더에 받아요.", ("base", _baseDir));
    }

    private async void Browse()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var v = Value;
        var startPath = Path.IsPathRooted(v) && Directory.Exists(v) ? v : _baseDir;
        var start = await top.StorageProvider.TryGetFolderFromPathAsync(startPath);
        var res = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = T("저장 폴더 선택"), SuggestedStartLocation = start, AllowMultiple = false,
        });
        var path = res.FirstOrDefault()?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(path)) _box.Text = path;
    }
}

/// <summary>자막 언어 여러 개 고르기: 버튼을 누르면 자주 쓰는 언어 목록이 체크박스로 펼쳐진다.</summary>
public sealed class LangPicker : Button
{
    private readonly List<(string Code, CheckBox Box)> _boxes = new();
    private readonly TextBlock _label = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    public event Action? Changed;

    // Button 을 물려받았으니 Button 모양(템플릿)을 그대로 쓴다
    protected override Type StyleKeyOverride => typeof(Button);

    public LangPicker(string codes)
    {
        Classes.Add("picker");
        var chosen = codes.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var all = Langs.Common.ToList();
        foreach (var c in chosen) if (!all.Contains(c)) all.Add(c);   // 예전에 직접 쓴 코드도 남긴다
        var list = new StackPanel { Spacing = 2 };
        foreach (var code in all)
        {
            var cb = new CheckBox { Content = Langs.Label(code), IsChecked = chosen.Contains(code), MinWidth = 220 };
            cb.IsCheckedChanged += (_, _) => { UpdateLabel(); Changed?.Invoke(); };
            _boxes.Add((code, cb));
            list.Children.Add(cb);
        }
        var none = Kit.Btn(T("모두 끄기"), "ghost", click: () => { foreach (var (_, b) in _boxes) b.IsChecked = false; });
        none.HorizontalAlignment = HorizontalAlignment.Left;
        var content = Kit.Col(8, new ScrollViewer { Content = list, MaxHeight = 320 }, none);
        Flyout = new Flyout { Content = content, Placement = PlacementMode.BottomEdgeAlignedLeft };
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var chevron = Icons.Make("chevron", Look.Muted, 14);
        var dock = new DockPanel();
        DockPanel.SetDock(chevron, Dock.Right);
        dock.Children.Add(chevron);
        dock.Children.Add(_label);
        Content = dock;
        UpdateLabel();
    }

    public string Value => string.Join(",", _boxes.Where(b => b.Box.IsOn()).Select(b => b.Code));

    private void UpdateLabel()
    {
        var names = _boxes.Where(b => b.Box.IsOn()).Select(b => Langs.BaseName(b.Code)).ToList();
        _label.Text = names.Count == 0 ? T("자막 없음") : string.Join(", ", names);
        _label.Foreground = Look.Brush(names.Count == 0 ? Look.Muted : Look.Text);
        Avalonia.Automation.AutomationProperties.SetName(this, T("자막 언어") + ": " + _label.Text);
    }
}

/// <summary>더빙 언어 하나 고르기: 버튼을 누르면 언어 목록이 펼쳐진다 (자막 고르기와 같은 모양).</summary>
public sealed class DubPicker : Button
{
    private readonly List<string> _codes = new() { "" };
    private readonly List<string> _labels = new();
    private readonly ChoiceList _list;
    private readonly TextBlock _label = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    protected override Type StyleKeyOverride => typeof(Button);

    public DubPicker(string current)
    {
        Classes.Add("picker");
        _labels.Add(T("원본 음성 (기본)"));
        foreach (var c in Langs.Common) { _codes.Add(c); _labels.Add(Langs.Label(c)); }
        current = (current ?? "").Trim();
        if (current.Length > 0 && !_codes.Contains(current)) { _codes.Add(current); _labels.Add(Langs.Label(current)); }
        _list = new ChoiceList(_labels, Math.Max(0, _codes.IndexOf(current)), 320) { MinWidth = 240 };
        var flyout = new Flyout { Content = _list, Placement = PlacementMode.BottomEdgeAlignedLeft };
        _list.Changed += () => { UpdateLabel(); flyout.Hide(); };
        Flyout = flyout;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        var chevron = Icons.Make("chevron", Look.Muted, 14);
        var dock = new DockPanel();
        DockPanel.SetDock(chevron, Dock.Right);
        dock.Children.Add(chevron);
        dock.Children.Add(_label);
        Content = dock;
        UpdateLabel();
    }

    public string Value => _codes[Math.Max(0, _list.SelectedIndex)];

    private void UpdateLabel()
    {
        int i = Math.Max(0, _list.SelectedIndex);
        _label.Text = i == 0 ? T("원본 음성 (기본)") : Langs.DubName(_codes[i]);
        Avalonia.Automation.AutomationProperties.SetName(this, T("더빙 언어") + ": " + _label.Text);
    }
}

/// <summary>
/// 구독마다 받을 설정: 툴바에서 고르는 것 전부 (형식, 자막·더빙, 태그).
/// 영상마다 다른 값(직접 쓴 태그, 구간)은 구독에 맞지 않아 넣지 않는다.
/// </summary>
public sealed class SubOptionsPanel : StackPanel
{
    private readonly ComboBox _mode, _quality, _format, _subMode;
    private readonly TextBlock _qualityLabel, _subModeHint;
    private readonly CheckBox _compat, _autoSubs, _tags, _smart, _cover;
    private readonly LangPicker _subLangs;
    private readonly DubPicker _dub;
    private readonly Grid _compatRow;
    private readonly List<object> _qualityKeys = new();
    private readonly List<string> _formatKeys = new();
    private static readonly string[] SubModes = { "embed", "file", "both" };
    private readonly DownloadOptions _start;

    public SubOptionsPanel(DownloadOptions start)
    {
        _start = start;
        Spacing = 12;
        Grid.SetIsSharedSizeScope(this, true);   // 이름 칸 폭을 가장 긴 이름에 맞춰 모든 묶음이 같이 정렬
        bool audio = start.Mode == "audio";

        // 형식
        _mode = new ComboBox { ItemsSource = new[] { T("영상"), T("오디오") }, HorizontalAlignment = HorizontalAlignment.Stretch };
        _quality = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _format = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _qualityLabel = Kit.Text(T("화질"), "muted");
        _qualityLabel.VerticalAlignment = VerticalAlignment.Center;
        _compat = Kit.Check(T("편집 호환 (H.264) 우선"), start.CompatH264);
        _qualityLabel.Margin = new Thickness(0, 0, 12, 0);
        var qRow = Kit.LabelGrid();
        Grid.SetColumn(_quality, 1);
        qRow.Children.Add(_qualityLabel);
        qRow.Children.Add(_quality);
        _compatRow = Kit.Indented(_compat);

        // 자막·더빙
        _subLangs = new LangPicker(start.SubLangs);
        _autoSubs = Kit.Check(T("올린 자막이 없으면 자동 생성 자막 받기"), start.AutoSubs);
        _subMode = new ComboBox
        {
            ItemsSource = new[] { T("영상에 넣기"), T(".srt 파일로 따로 저장"), T("둘 다") },
            SelectedIndex = Math.Max(0, Array.IndexOf(SubModes, start.SubMode)), HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        _subModeHint = Kit.Text(T("음원 파일에는 자막을 넣을 수 없어서 .srt 파일로 저장돼요."), "small", wrap: true);
        _dub = new DubPicker(start.DubLang);
        var autoRow = Kit.Indented(_autoSubs);

        // 태그
        _tags = Kit.Check(T("태그 넣기"), audio ? start.AudioTags : start.EmbedMetadata);
        _smart = Kit.Check(T("태그 자동 정리 ('아티스트 - 곡명' 나누기, 꼬리표 지우기)"), start.TagSmart);
        _cover = Kit.Check("", start.EmbedThumbnail);
        _tags.IsCheckedChanged += (_, _) => UpdateEnabled();

        _mode.SelectedIndex = audio ? 1 : 0;
        Fill(start);
        _mode.SelectionChanged += (_, _) => Fill(Result());
        _format.SelectionChanged += (_, _) => UpdateEnabled();

        Children.Add(Kit.Group(T("형식"),
            Kit.FormRow(T("종류"), _mode, 0), qRow, Kit.FormRow(T("포맷"), _format, 0), _compatRow));
        Children.Add(Kit.Group(T("자막/더빙"),
            Kit.FormRow(T("자막 언어"), _subLangs, 0), autoRow,
            Kit.FormRow(T("자막 저장"), _subMode, 0), Kit.Indented(_subModeHint),
            Kit.FormRow(T("더빙 언어"), _dub, 0),
            Kit.Indented(Kit.Hint(T("영상마다 다르고, 고른 언어 음성이 없는 영상은 원본 음성으로 받아요."), 0))));
        Children.Add(Kit.Group(T("태그"), _tags, _smart, _cover));
    }

    private bool Audio => _mode.SelectedIndex == 1;

    /// <summary>종류에 맞게 화질(음질)·포맷 목록을 채운다. 이전에 고른 값이 있으면 유지.</summary>
    private void Fill(DownloadOptions o)
    {
        _qualityKeys.Clear();
        _formatKeys.Clear();
        var qLabels = new List<string>();
        var fLabels = new List<string>();
        if (Audio)
        {
            _qualityLabel.Text = T("음질");
            foreach (var (key, label) in DownloadOptions.AudioQualities) { _qualityKeys.Add(key); qLabels.Add(label); }
            foreach (var (key, label) in DownloadOptions.AudioFormats) { _formatKeys.Add(key); fLabels.Add(label); }
        }
        else
        {
            _qualityLabel.Text = T("화질");
            _qualityKeys.Add(0);
            qLabels.Add(T("최고 화질"));
            foreach (var h in DownloadOptions.HeightChoices) { _qualityKeys.Add(h); qLabels.Add(T("최대 {label}", ("label", DownloadOptions.HeightLabel(h)))); }
            foreach (var c in DownloadOptions.VideoContainers) { _formatKeys.Add(c); fLabels.Add(c.ToUpperInvariant()); }
        }
        _quality.ItemsSource = qLabels;
        _format.ItemsSource = fLabels;
        if (Audio)
        {
            var q = string.IsNullOrEmpty(o.AudioQuality) ? "0" : o.AudioQuality;
            _quality.SelectedIndex = Math.Max(0, _qualityKeys.IndexOf(q));
            _format.SelectedIndex = Math.Max(0, _formatKeys.IndexOf(o.AudioFormat));
        }
        else
        {
            int want = o.MaxHeight;
            int idx = _qualityKeys.IndexOf(want);
            if (idx < 0 && want > 0)   // 목록에 없는 화질이면 그보다 낮은 것 중 가장 높은 것
            {
                var lower = DownloadOptions.HeightChoices.Where(h => h <= want).ToList();
                idx = lower.Count > 0 ? _qualityKeys.IndexOf(lower.Max()) : 0;
            }
            _quality.SelectedIndex = Math.Max(0, idx);
            _format.SelectedIndex = Math.Max(0, _formatKeys.IndexOf(o.Container));
        }
        _cover.Content = Audio ? T("앨범 커버 넣기 (영상 썸네일)") : T("표지 이미지 넣기 (영상 썸네일)");
        UpdateEnabled();
    }

    private void UpdateEnabled()
    {
        bool audio = Audio;
        // FLAC·WAV·원본은 음질을 고를 게 없다
        bool qOn = !audio || (_format.SelectedIndex >= 0 && DownloadOptions.LossyAudio.Contains(_formatKeys[_format.SelectedIndex]));
        _quality.IsEnabled = qOn;
        ToolTip.SetTip(_quality, qOn ? null : T("무손실·원본 형식은 음질을 고르지 않아요"));
        _compatRow.IsVisible = !audio;
        _subMode.IsEnabled = !audio;            // 음원은 자막을 파일로만
        _subModeHint.IsVisible = audio;
        _smart.IsEnabled = _tags.IsOn();
        _cover.IsEnabled = _tags.IsOn();
    }

    /// <summary>처음 옵션에 고른 값을 덮어쓴 결과. 다른 종류의 값은 처음 그대로 둔다.</summary>
    public DownloadOptions Result()
    {
        int qi = Math.Max(0, _quality.SelectedIndex), fi = Math.Max(0, _format.SelectedIndex);
        bool audio = Audio, tags = _tags.IsOn();
        var q = _qualityKeys.Count > qi ? _qualityKeys[qi] : null;
        var f = _formatKeys.Count > fi ? _formatKeys[fi] : null;
        var subLangs = _subLangs.Value;
        var dub = _dub.Value;
        var subMode = SubModes[Math.Max(0, _subMode.SelectedIndex)];
        bool autoSubs = _autoSubs.IsOn(), compat = _compat.IsOn(), smart = _smart.IsOn(), cover = _cover.IsOn();
        return _start.With(o =>
        {
            o.Mode = audio ? "audio" : "video";
            if (audio)
            {
                if (q is string aq) o.AudioQuality = aq;
                if (f != null) o.AudioFormat = f;
                o.AudioTags = tags;
            }
            else
            {
                if (q is int h) o.MaxHeight = h;
                if (f != null) o.Container = f;
                o.EmbedMetadata = tags;
                o.AudioTags = tags;
            }
            o.CompatH264 = compat;
            o.SubLangs = subLangs;
            o.AutoSubs = autoSubs;
            o.SubMode = subMode;
            o.DubLang = dub;
            o.TagSmart = tags && smart;
            o.EmbedThumbnail = cover;
            o.TagValues = null;
        });
    }
}

/// <summary>이미 구독한 항목의 받을 설정 바꾸기.</summary>
public sealed class SubOptionsDialog : DialogWindow
{
    public SubOptionsPanel Panel { get; }

    public SubFolderBox Folder { get; }

    public SubOptionsDialog(Subscription sub, DownloadOptions current, string baseDir) : base(T("받을 설정 바꾸기"), 520)
    {
        MaxHeight = 900;
        Panel = new SubOptionsPanel(current);
        Folder = new SubFolderBox(sub.Folder.Length > 0 ? sub.Folder : sub.Title, baseDir);
        SetBody(new ScrollViewer
        {
            Content = Kit.Col(12, Kit.Text(sub.DisplayTitle(), "title", wrap: true),
                Kit.Group(T("저장 폴더"), Folder), Panel,
                Kit.Text(T("앞으로 찾는 새 영상부터 이 설정으로 받아요."), "small", wrap: true)),
        });
        AddOk(T("저장"));
        AddCancel();
    }
}

/// <summary>구독 추가: 처음에 무엇을 받을지, 쇼츠·라이브 제외, 저장 폴더.</summary>
public sealed class SubscribeDialog : DialogWindow
{
    private readonly RadioButton _future, _recent, _all;
    public CheckBox SkipShorts { get; }
    public CheckBox SkipLive { get; }
    public SubFolderBox Folder { get; }
    public SubOptionsPanel Options { get; }

    public SubscribeDialog(string url, string kind, string title, DownloadOptions options, string baseDir) : base(T("구독하기"), 920)
    {
        MaxHeight = 900;
        var head = Kit.Text(title.Length > 0 ? title : url, "title", wrap: true);
        var kindText = kind == "channel" ? T("채널") : T("재생목록");
        var sub = Kit.Text($"{kindText} · {url}", "muted", wrap: true);
        _future = new RadioButton { Content = T("지금 있는 영상은 건너뛰고, 앞으로 올라오는 영상만 받기"), GroupName = "initial", IsChecked = true };
        _recent = new RadioButton { Content = T("최근 영상 {n}개도 받기", ("n", SubCore.RecentCount)), GroupName = "initial" };
        _all = new RadioButton
        {
            Content = kind == "channel" ? T("최근 영상 30개까지 모두 받기") : T("지금 있는 영상도 모두 받기"), GroupName = "initial",
        };
        SkipShorts = Kit.Check(T("쇼츠 제외"), true);
        SkipLive = Kit.Check(T("지난 라이브 방송 제외"), true);
        Folder = new SubFolderBox(title, baseDir);
        Options = new SubOptionsPanel(options);

        var left = Kit.Col(12,
            Kit.Group(T("처음 구독할 때"), _future, _recent, _all, Kit.Row(16, SkipShorts, SkipLive)),
            Kit.Group(T("저장 폴더"), Folder),
            Kit.Text(T("받을 설정의 처음 값은 지금 툴바 설정이에요. 나중에 오른쪽 클릭 → [받을 설정 바꾸기]로 바꿀 수 있어요."), "small", wrap: true));
        var cols = new Grid { ColumnDefinitions = new ColumnDefinitions("*,20,*") };
        Grid.SetColumn(Options, 2);
        cols.Children.Add(left);
        cols.Children.Add(Options);
        SetBody(new ScrollViewer { Content = Kit.Col(12, head, sub, cols) });
        AddOk(T("구독하기"));
        AddCancel();
    }

    public string Initial() =>
        _recent.IsChecked == true ? Subscription.InitialRecent
        : _all.IsChecked == true ? Subscription.InitialAll
        : Subscription.InitialFuture;
}

/// <summary>구독 탭. 추가는 AddRequested 로 메인 창에 맡긴다 (지금 툴바 설정이 필요해서).</summary>
public sealed class SubscriptionsView : DockPanel
{
    private readonly SubscriptionStore _store;
    private readonly SubscriptionChecker _checker;
    private readonly Func<string> _baseDir;
    private readonly TextBox _url;
    private readonly TextBlock _info;
    private readonly Button _check;
    private readonly TableView<Subscription> _table;
    private readonly TextBlock _empty;

    public event Action<string>? AddRequested;

    public static string Ago(string iso)
    {
        if (string.IsNullOrEmpty(iso)) return T("아직 안 함");
        var dt = Utils.ParseIso(iso);
        if (dt == null) return "";
        int mins = (int)Math.Floor((DateTime.Now - dt.Value).TotalMinutes);
        if (mins < 1) return T("방금");
        if (mins < 60) return T("{n}분 전", ("n", mins));
        if (mins < 60 * 24) return T("{n}시간 전", ("n", mins / 60));
        return dt.Value.ToString("MM-dd HH:mm");
    }

    public static string OptionsSummary(Subscription s)
    {
        try { return DownloadOptions.FromJson(s.Options).Summary(); }
        catch (Exception) { return ""; }
    }

    public SubscriptionsView(SubscriptionStore store, SubscriptionChecker checker, Func<string> baseDir)
    {
        _store = store;
        _checker = checker;
        _baseDir = baseDir;
        Margin = new Thickness(0, 8, 0, 0);

        _url = new TextBox { Watermark = T("구독할 채널 또는 재생목록 주소 (예: https://www.youtube.com/@채널이름)") };
        _url.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Add(); e.Handled = true; } };
        var add = Kit.Btn(T("구독 추가"), "primary", click: Add);
        add.Margin = new Thickness(8, 0, 0, 0);
        var addRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(add, Dock.Right);
        addRow.Children.Add(add);
        addRow.Children.Add(_url);
        DockPanel.SetDock(addRow, Dock.Top);
        Children.Add(addRow);

        _info = Kit.Text("", "muted");
        _check = Kit.Btn(T("모두 지금 확인"), "ghost", click: () => _checker.CheckEnabled());
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(_check, Dock.Right);
        top.Children.Add(_check);
        top.Children.Add(_info);
        DockPanel.SetDock(top, Dock.Top);
        Children.Add(top);

        _empty = new TextBlock
        {
            Text = T("아직 구독한 채널이나 재생목록이 없어요.\n위에 주소를 넣거나, 재생목록·채널을 불러온 카드에서 [구독하기]를 누르세요.\n새 영상이 올라오면 정해 둔 설정으로 자동으로 받아요."),
            TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 40, 0, 0), TextWrapping = TextWrapping.Wrap,
        };
        _empty.Classes.Add("empty");
        DockPanel.SetDock(_empty, Dock.Top);
        Children.Add(_empty);

        _table = new TableView<Subscription>("Auto,*,Auto,Auto,Auto",
            new[] { "", T("이름"), T("받을 설정"), T("마지막 확인"), T("상태") }, s =>
            {
                var cb = new CheckBox { IsChecked = s.Enabled, MinWidth = 0, Padding = new Thickness(0) };
                ToolTip.SetTip(cb, T("체크를 끄면 확인하지 않아요"));
                cb.IsCheckedChanged += (_, _) =>
                {
                    if (s.Enabled == cb.IsOn()) return;
                    s.Enabled = cb.IsOn();
                    _store.Save();
                    Reload();
                };
                var name = new TextBlock { Text = s.DisplayTitle(), TextTrimming = TextTrimming.CharacterEllipsis };
                ToolTip.SetTip(name, s.Url);
                var state = new TextBlock { Text = State(s) };
                if (s.LastError.Length > 0)
                {
                    state.Foreground = Look.Brush(Look.Danger);
                    ToolTip.SetTip(state, s.LastError);
                }
                return new Control[]
                {
                    cb, name,
                    new TextBlock { Text = OptionsSummary(s), Foreground = Look.Brush(Look.Muted), MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = Ago(s.LastChecked), Foreground = Look.Brush(Look.Muted) },
                    state,
                };
            });
        _table.RowDoubleClicked += OpenFolder;
        _table.RowContextRequested += Menu;
        Children.Add(_table);

        checker.Checked += (_, _, _) => Reload();
        checker.Started += Reload;
        checker.FinishedAll += Reload;
        Reload();
    }

    public void Reload()
    {
        var items = _store.Items;
        _table.SetItems(items);
        bool has = items.Count > 0;
        _table.IsVisible = has;
        _empty.IsVisible = !has;
        int on = items.Count(s => s.Enabled);
        var text = T("구독 {n}개 (켜짐 {on}개) · 체크를 끄면 확인하지 않아요", ("n", items.Count), ("on", on));
        if (_checker.Busy) text = T("확인하는 중…") + "  " + text;
        _info.Text = text;
        _check.IsEnabled = on > 0 && !_checker.Busy;
    }

    private string State(Subscription s)
    {
        if (_checker.IsChecking(s.Id)) return T("확인 중…");
        if (!s.Enabled) return T("꺼짐");
        if (s.LastError.Length > 0) return T("오류");
        if (s.LastChecked.Length == 0) return T("확인 대기");
        if (s.LastNew > 0) return T("새 영상 {n}개", ("n", s.LastNew));
        return T("새 영상 없음");
    }

    private Window? Owner => TopLevel.GetTopLevel(this) as Window;

    private async void Add()
    {
        var url = (_url.Text ?? "").Trim();
        if (url.Length == 0) return;
        if (SubCore.ClassifyUrl(url).Kind == null)
        {
            if (Owner != null)
                await MessageBox.Info(Owner, T("구독할 수 없는 주소"), T("유튜브 채널(@이름) 또는 재생목록(list=) 주소만 구독할 수 있어요."));
            return;
        }
        _url.Text = "";
        AddRequested?.Invoke(url);
    }

    public string FolderOf(Subscription s)
    {
        var f = s.Folder.Length > 0 ? s.Folder : s.Title;
        return Path.IsPathRooted(f) ? f : Path.Combine(_baseDir(), Utils.SanitizeFilename(f));
    }

    private void OpenFolder(Subscription s)
    {
        var path = FolderOf(s);
        Utils.RevealInExplorer(Directory.Exists(path) ? path : Path.GetDirectoryName(path));
    }

    private void Menu(Subscription s, Control anchor)
    {
        Kit.ShowMenu(anchor, new (string?, Action?, bool)[]
        {
            (T("지금 확인"), () => _checker.Check(new[] { s }), !_checker.IsChecking(s.Id)),
            (T("저장 폴더 열기"), () => OpenFolder(s), true),
            (T("받을 설정 바꾸기…"), () => EditOptions(s), true),
            (T("주소 복사"), () => _ = Kit.CopyText(this, s.Url), true),
            (null, null, true),
            (T("구독 취소"), () => Unsubscribe(s), true),
        }, PlacementMode.Pointer);
    }

    private async void EditOptions(Subscription s)
    {
        if (Owner == null) return;
        DownloadOptions current;
        try { current = DownloadOptions.FromJson(s.Options); }
        catch (Exception) { current = new DownloadOptions(); }
        var dlg = new SubOptionsDialog(s, current, _baseDir());
        if (!await dlg.ShowFor(Owner)) return;
        s.Options = dlg.Panel.Result().ToJson();
        s.Folder = dlg.Folder.Value;
        _store.Save();
        Reload();
    }

    private async void Unsubscribe(Subscription s)
    {
        if (Owner == null) return;
        if (await MessageBox.Ask(Owner, T("구독 취소"),
                T("'{title}' 구독을 취소할까요? 이미 받은 파일은 지워지지 않아요.", ("title", s.DisplayTitle()))))
        {
            _store.Remove(s.Id);
            Reload();
        }
    }
}
