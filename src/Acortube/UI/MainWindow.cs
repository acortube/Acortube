using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>메인 창: 화면 구성. 동작은 MainWindow.Logic.cs.</summary>
public sealed partial class MainWindow : Window
{
    private const double MinWindowWidth = 1080;

    // 툴바
    private Button _bPaste = null!;
    private ToggleSwitch _autoToggle = null!;
    private ChipSelect _mode = null!, _quality = null!, _fmt = null!;
    private TextBlock _lQuality = null!;
    private ChipButton _destBtn = null!, _bSubs = null!, _bTags = null!;
    private Button _bTools = null!;
    private Control _fmtGroup = null!;
    private ProgressBar _fetchBar = null!;
    // 정보 패널
    private Border _panel = null!;
    private TextBox _urlEdit = null!;
    private Button _bFetch = null!;
    private TextBlock _vNotice = null!;
    private Button _bFetchLog = null!;
    private Control _noticeBox = null!;
    // 탭과 목록
    private readonly Dictionary<string, Button> _filterBtns = new();
    private TextBlock _qStatus = null!;
    private Button _bListMenu = null!;
    private ScrollViewer _qScroll = null!;
    private StackPanel _readyPanel = null!, _jobsPanel = null!;
    private Control _qEmpty = null!;
    private TextBlock _qEmptyTitle = null!, _qEmptySub = null!;
    private HistoryView _historyView = null!;
    private SubscriptionsView _subsView = null!;
    // 상태 표시줄
    private TextBlock _statusMsg = null!;
    private Button _depsBtn = null!, _aboutBtn = null!;
    private ToastHost _toasts = null!;

    private void BuildUi()
    {
        Title = AppInfo.Name;
        Icon = Kit.AppIcon();
        FontFamily = Look.Font();
        Width = 1200;
        Height = 820;
        MinWidth = MinWindowWidth;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        DragDrop.SetAllowDrop(this, true);

        var root = new DockPanel();

        // ---- 상단 툴바 ---------------------------------------------------
        _bPaste = Kit.IconTextBtn("link_play", T("  링크 붙여넣기").Trim(), "primary paste", "#ffffff", 22);
        _bPaste.MinWidth = 158;
        ToolTip.SetTip(_bPaste, T("복사해 둔 주소를 붙여넣고 영상 정보를 불러와요 (Ctrl+L: 직접 입력)"));
        _bPaste.Click += (_, _) => Paste();

        _autoToggle = new ToggleSwitch { OnContent = null, OffContent = null, VerticalAlignment = VerticalAlignment.Center, MinWidth = 0, Margin = new Thickness(10, 0, 0, 0) };
        ToolTip.SetTip(_autoToggle, T("바로 받기\n켜면 링크를 붙여넣자마자 위에서 고른 설정으로 바로 받아요.\n끄면 받기 전에 설정 창이 떠서 자세히 고를 수 있어요."));
        _autoToggle.IsCheckedChanged += (_, _) => OnAutoToggled();
        var lAuto = Kit.Text(T("바로 받기"), "muted");

        _mode = new ChipSelect();
        _mode.Add(T("영상"), "video");
        _mode.Add(T("오디오"), "audio");
        _mode.SelectionChanged += _ => OnModeChanged();
        _quality = new ChipSelect();
        _quality.SelectionChanged += s => OnOptionChanged(s);
        _fmt = new ChipSelect();
        _fmt.SelectionChanged += s => OnOptionChanged(s);
        _lQuality = Kit.Text(T("화질"), "muted");
        _destBtn = new ChipButton(12);
        _destBtn.Click += (_, _) => DestMenu();
        _bSubs = new ChipButton(8);
        ToolTip.SetTip(_bSubs, T("받을 자막 언어, 더빙(음성 언어), 저장 방식을 골라요 (영상마다 따로 정할 수 있어요)"));
        _bSubs.Click += (_, _) => ChooseSubs();
        _bTags = new ChipButton(9);
        ToolTip.SetTip(_bTags, T("음원 파일의 제목·아티스트·앨범·커버 태그를 넣을지, 어떤 값으로 넣을지 골라요"));
        _bTags.Click += (_, _) => ChooseTags();

        // '바로 받기'를 켜면 바로 받을 때 쓸 형식·화질·포맷·저장 위치가 보이고,
        // 끄면 숨는다 (링크를 넣을 때마다 설정 창이 뜨니까). 자막·태그는 설정 창이나 기본값으로.
        var fmtGroup = Kit.Row(2,
            Kit.Text(T("다운로드"), "muted"), _mode, Spacer(6),
            _lQuality, _quality, Spacer(6),
            Kit.Text(T("포맷"), "muted"), _fmt, Spacer(6),
            Kit.Text(T("저장 위치"), "muted"), _destBtn);
        fmtGroup.VerticalAlignment = VerticalAlignment.Center;
        _fmtGroup = fmtGroup;
        var chips = Kit.Row(2, _bPaste, _autoToggle, lAuto, Spacer(12), _fmtGroup);
        chips.VerticalAlignment = VerticalAlignment.Center;
        var bSettings = Kit.IconBtn("gear", T("설정"), OpenSettings, size: 22, box: 36);
        _bTools = Kit.IconBtn("info", T("도구 상태"), () => OpenDepsDialog(), size: 22, box: 36);
        var right = Kit.Row(2, bSettings, _bTools);
        DockPanel.SetDock(right, Dock.Right);
        var barDock = new DockPanel();
        barDock.Children.Add(right);
        barDock.Children.Add(chips);
        var bar = new Border { Child = barDock, Padding = new Thickness(16, 10, 12, 10) };
        bar.Classes.Add("toolbar");
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);

        _fetchBar = new ProgressBar { IsIndeterminate = true, IsVisible = false };
        _fetchBar.Classes.Add("thin");
        DockPanel.SetDock(_fetchBar, Dock.Top);
        root.Children.Add(_fetchBar);

        // ---- 상태 표시줄 -------------------------------------------------------
        _statusMsg = new TextBlock { Text = T("도구 확인 중…"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = Look.Brush(Look.Muted) };
        _depsBtn = Kit.Btn("", "ghost", click: () => OpenDepsDialog());
        _depsBtn.Padding = new Thickness(8, 2);
        _aboutBtn = Kit.Btn($"{AppInfo.Name} {AppInfo.Version}", "ghost",
            T("앱 정보 · {version_text} (F1)", ("version_text", AppInfo.VersionText())), OpenAbout);
        _aboutBtn.Padding = new Thickness(8, 2);
        var statusRight = Kit.Row(2, _depsBtn, _aboutBtn);
        DockPanel.SetDock(statusRight, Dock.Right);
        var statusDock = new DockPanel();
        statusDock.Children.Add(statusRight);
        statusDock.Children.Add(_statusMsg);
        var status = new Border { Child = statusDock, Padding = new Thickness(14, 3, 8, 3) };
        status.Classes.Add("statusbar");
        DockPanel.SetDock(status, Dock.Bottom);
        root.Children.Add(status);

        // ---- 본문 ---------------------------------------------------------
        var body = new DockPanel { Margin = new Thickness(20, 14, 20, 8) };

        // 정보 패널 (링크를 불러오면 나타남)
        _urlEdit = new TextBox { Watermark = T("유튜브 영상이나 재생목록 주소를 붙여넣고 Enter") };
        _urlEdit.Classes.Add("url");
        _urlEdit.KeyDown += (_, e) => { if (e.Key == Key.Enter) { FetchClicked(); e.Handled = true; } };
        _bFetch = Kit.Btn(T("불러오기"), "primary", click: FetchClicked);
        _bFetch.MinHeight = 36;
        var bClose = Kit.IconBtn("close", T("닫기 (Esc)"), ClosePanel, Look.Muted, 16, 32);
        var urlRow = new DockPanel();
        var urlRight = Kit.Row(8, _bFetch, bClose);
        urlRight.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(urlRight, Dock.Right);
        urlRow.Children.Add(urlRight);
        urlRow.Children.Add(_urlEdit);
        _vNotice = Kit.Text("", "notice", wrap: true);
        _bFetchLog = Kit.Btn(T("자세한 로그 보기"), "link", click: () => _ = LogDialog.Show(this, T("불러오기 로그"), _lastFetchLog.Split('\n')));
        _bFetchLog.IsVisible = false;
        _bFetchLog.VerticalAlignment = VerticalAlignment.Top;
        var noticeRow = new DockPanel();
        DockPanel.SetDock(_bFetchLog, Dock.Right);
        noticeRow.Children.Add(_bFetchLog);
        noticeRow.Children.Add(_vNotice);
        _noticeBox = noticeRow;
        _panel = new Border { Child = Kit.Col(10, urlRow, noticeRow), Padding = new Thickness(14, 12), IsVisible = false, Margin = new Thickness(0, 0, 0, 10) };
        _panel.Classes.Add("card");
        DockPanel.SetDock(_panel, Dock.Top);
        body.Children.Add(_panel);

        // 필터 탭 줄
        var tabs = Kit.Row(0);
        foreach (var (key, label) in new[] { ("all", T("전체")), ("video", T("동영상")), ("audio", T("오디오")), ("subs", T("구독")), ("history", T("기록")) })
        {
            var b = Kit.Btn(label, "tab", click: () => SetFilter(key));
            _filterBtns[key] = b;
            tabs.Children.Add(b);
        }
        _qStatus = Kit.Text("", "muted");
        _bListMenu = Kit.IconBtn("kebab", T("목록 관리"), ListMenu, size: 18, box: 30);
        var tabRight = Kit.Row(6, _qStatus, _bListMenu);
        DockPanel.SetDock(tabRight, Dock.Right);
        var tabDock = new DockPanel();
        tabDock.Children.Add(tabRight);
        tabDock.Children.Add(tabs);
        var tabRow = new Border { Child = tabDock, BorderBrush = Look.Brush(Look.Line), BorderThickness = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(tabRow, Dock.Top);
        body.Children.Add(tabRow);

        // 목록 / 기록 / 구독
        _readyPanel = new StackPanel { Spacing = 8 };
        _jobsPanel = new StackPanel { Spacing = 8 };
        _qEmptyTitle = new TextBlock { Text = T("링크를 붙여넣어 시작하세요"), HorizontalAlignment = HorizontalAlignment.Center };
        _qEmptyTitle.Classes.Add("emptyTitle");
        _qEmptySub = new TextBlock
        {
            Text = T("위의 [링크 붙여넣기]를 누르거나, 창에 주소를 끌어다 놓아도 돼요.\n유튜브 영상·재생목록·쇼츠 주소를 지원해요."),
            TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        };
        _qEmptySub.Classes.Add("empty");
        var emptyIcon = Icons.Make("download", Look.Faint, 56);
        emptyIcon.HorizontalAlignment = HorizontalAlignment.Center;
        _qEmpty = new StackPanel { Spacing = 6, Margin = new Thickness(0, 56, 0, 0), Children = { emptyIcon, _qEmptyTitle, _qEmptySub } };
        var listCol = new StackPanel { Spacing = 8, Margin = new Thickness(0, 2, 8, 8), Children = { _readyPanel, _qEmpty, _jobsPanel } };
        _qScroll = new ScrollViewer { Content = listCol, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

        _historyView = new HistoryView(_history) { IsVisible = false };
        _historyView.RedownloadRequested += Redownload;
        _subsView = new SubscriptionsView(_subs, _subChecker, EnsureDir) { IsVisible = false };
        _subsView.AddRequested += url => Subscribe(url);
        var stack = new Panel { Children = { _qScroll, _historyView, _subsView } };
        body.Children.Add(stack);

        _toasts = new ToastHost();
        var center = new Panel { Children = { body, _toasts } };
        root.Children.Add(center);
        Content = root;

        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.L, KeyModifiers.Control), Command = new Cmd(() => OpenPanel(true)) });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.L, KeyModifiers.Meta), Command = new Cmd(() => OpenPanel(true)) });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Escape), Command = new Cmd(Escape) });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.F1), Command = new Cmd(OpenAbout) });
        SetFilterButtons("all");
    }

    private static Control Spacer(double w) => new Border { Width = w };

    /// <summary>단축키용 간단한 명령.</summary>
    private sealed class Cmd : System.Windows.Input.ICommand
    {
        private readonly Action _a;
        public Cmd(Action a) => _a = a;
        public bool CanExecute(object? p) => true;
        public void Execute(object? p) => _a();
        public event EventHandler? CanExecuteChanged { add { } remove { } }
    }
}
