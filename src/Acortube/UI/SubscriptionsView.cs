using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>구독 추가: 처음에 무엇을 받을지, 쇼츠·라이브 제외, 저장 폴더.</summary>
public sealed class SubscribeDialog : DialogWindow
{
    private readonly RadioButton _future, _recent, _all;
    public CheckBox SkipShorts { get; }
    public CheckBox SkipLive { get; }
    public TextBox Folder { get; }

    public SubscribeDialog(string url, string kind, string title, string summary, string baseDir) : base(T("구독하기"), 520)
    {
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
        Folder = new TextBox { Text = title, Watermark = T("비우면 채널·재생목록 이름") };
        SetBody(Kit.Col(10, head, sub, Kit.Text(T("처음 구독할 때")), _future, _recent, _all,
            Kit.Row(16, SkipShorts, SkipLive),
            Kit.FormRow(T("저장 폴더"), Folder, 100),
            Kit.Text(T("{base} 안의 이 폴더에 받아요.", ("base", baseDir)), "small", wrap: true),
            Kit.Text(T("받을 설정: {summary} (지금 위쪽 툴바에서 고른 설정)", ("summary", summary)), "small", wrap: true)));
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
    public event Action<string>? ResetOptionsRequested;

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

    public string FolderOf(Subscription s) =>
        Path.Combine(_baseDir(), Utils.SanitizeFilename(s.Folder.Length > 0 ? s.Folder : s.Title));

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
            (T("지금 툴바 설정으로 바꾸기"), () => ResetOptionsRequested?.Invoke(s.Id), true),
            (T("주소 복사"), () => _ = Kit.CopyText(this, s.Url), true),
            (null, null, true),
            (T("구독 취소"), () => Unsubscribe(s), true),
        }, PlacementMode.Pointer);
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
