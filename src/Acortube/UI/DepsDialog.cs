using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>도구 상태 / 설치 / 업데이트 창.</summary>
public sealed class DepsDialog : DialogWindow
{
    public event Action<Deps>? DepsChanged;
    public Deps Deps { get; private set; }

    private readonly Dictionary<string, (TextBlock Status, TextBlock Where)> _rows = new();
    private readonly Button _install, _update, _recheck;
    private readonly ProgressBar _bar;
    private readonly TextBox _log;
    private DepInstaller? _installer;
    private bool _updating, _checking;

    public DepsDialog(Deps? deps, string intro = "") : base(T("도구 상태"), 660, 500)
    {
        CanResize = true;
        Deps = deps ?? new Deps();
        var top = Kit.Col(10);
        DockPanel.SetDock(top, Dock.Top);
        if (intro.Length > 0) top.Children.Add(Kit.Text(intro, "notice", wrap: true));
        top.Children.Add(Kit.Text(T("Acortube는 아래 도구들을 사용해요. 없는 도구는 버튼 한 번으로 Acortube 전용 폴더에 설치할 수 있어요."), "muted", wrap: true));
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14, RowSpacing = 2 };
        int r = 0;
        foreach (var key in new[] { "yt-dlp", "ffmpeg", "deno" })
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = Kit.Text(Deps.Label(key));
            var status = Kit.Text(T("확인 중…"));
            var where = new SelectableTextBlock { Text = "", FontSize = 12, Foreground = Look.Brush(Look.Muted), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            Grid.SetRow(name, r); grid.Children.Add(name);
            Grid.SetRow(status, r); Grid.SetColumn(status, 1); grid.Children.Add(status);
            Grid.SetRow(where, r + 1); Grid.SetColumnSpan(where, 2); grid.Children.Add(where);
            _rows[key] = (status, new TextBlock());
            _whereBoxes[key] = where;
            r += 2;
        }
        top.Children.Add(grid);
        _install = Kit.Btn(T("없는 도구 설치"), "primary", click: () => InstallMissing());
        _update = Kit.Btn(T("yt-dlp 업데이트"), click: UpdateYtdlp);
        _recheck = Kit.Btn(T("다시 확인"), "ghost", click: Recheck);
        var folder = Kit.Btn(T("설치 폴더 열기"), "ghost", click: () => Utils.RevealInExplorer(Paths.BinDir()));
        var diag = Kit.Btn(T("진단 정보 폴더"), "ghost", T("마지막으로 불러온 영상 정보(last_info.json)와 오류(last_error.txt)가 있어요"),
            () => Utils.RevealInExplorer(Paths.DataDir()));
        var btns = new DockPanel();
        var leftB = Kit.Row(8, _install, _update);
        DockPanel.SetDock(leftB, Dock.Left);
        var rightB = Kit.Row(4, _recheck, folder, diag);
        rightB.HorizontalAlignment = HorizontalAlignment.Right;
        btns.Children.Add(leftB);
        btns.Children.Add(rightB);
        top.Children.Add(btns);
        _bar = new ProgressBar { IsVisible = false, Minimum = 0, Maximum = 1000, Margin = new Thickness(0, 4, 0, 0) };
        top.Children.Add(_bar);
        _log = new TextBox
        {
            IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0),
            FontSize = 12, VerticalContentAlignment = VerticalAlignment.Top,
        };
        var body = new DockPanel();
        body.Children.Add(top);
        body.Children.Add(_log);
        SetBody(body);
        AddOk(T("닫기"));
        Closing += (_, _) => _installer?.Cancel();
        Render();
    }

    private readonly Dictionary<string, SelectableTextBlock> _whereBoxes = new();

    private bool Busy => _installer != null || _updating || _checking;

    private void Render()
    {
        var d = Deps;
        var items = new Dictionary<string, Tool?> { ["yt-dlp"] = d.YtDlp, ["ffmpeg"] = d.Ffmpeg, ["deno"] = d.Js };
        foreach (var (key, tool) in items)
        {
            var status = _rows[key].Status;
            var where = _whereBoxes[key];
            status.Classes.Remove("success");
            status.Classes.Remove("error");
            if (tool is { Ok: true })
            {
                var ver = tool.Version ?? "?";
                var label = $"✔  {ver}";
                if (key == "deno" && tool.Name != "deno") label = T("✔  {name} {ver} (대신 사용)", ("name", tool.Name), ("ver", ver));
                status.Text = Look.Glyphs(label);
                status.Classes.Add("success");
                where.Text = (tool.Managed ? T("Acortube 전용: ") : T("시스템: ")) + tool.Path;
            }
            else
            {
                status.Text = Look.Glyphs(T("✖  없음"));
                status.Classes.Add("error");
                where.Text = Deps.DownloadSpecFor(key) == null ? Deps.ManualHint(key) : "";
            }
        }
        var missing = d.MissingRequired();
        _install.IsEnabled = missing.Count > 0 && !Busy;
        _install.Content = T("없는 도구 설치") + (missing.Count > 0 ? $" ({string.Join(", ", missing)})" : "");
        _update.IsEnabled = d.YtDlp.Ok && !Busy;
        _recheck.IsEnabled = !Busy;
    }

    private void Append(string text)
    {
        _log.Text = string.IsNullOrEmpty(_log.Text) ? text : _log.Text + "\n" + text;
        _log.CaretIndex = _log.Text.Length;
    }

    public async void InstallMissing(List<string>? names = null)
    {
        names ??= Deps.MissingRequired();
        names = names.Where(n => Deps.DownloadSpecFor(n) != null).ToList();
        if (names.Count == 0)
        {
            Append(T("자동으로 설치할 수 있는 도구가 없어요."));
            return;
        }
        var inst = new DepInstaller(names);
        inst.Progress += (name, done, total) => Dispatcher.UIThread.Post(() =>
        {
            if (total > 0)
            {
                _bar.IsIndeterminate = false;
                _bar.Value = done / total * 1000;
                ToolTip.SetTip(_bar, $"{name}: {Utils.HumanSize(done)} / {Utils.HumanSize(total)}");
            }
            else _bar.IsIndeterminate = true;
        });
        inst.Message += m => Dispatcher.UIThread.Post(() => Append(m));
        _installer = inst;
        _bar.IsVisible = true;
        _bar.IsIndeterminate = true;
        Render();
        var (_, summary) = await Task.Run(inst.RunAsync);
        Append(summary);
        _installer = null;
        _bar.IsVisible = false;
        Recheck();
    }

    private async void UpdateYtdlp()
    {
        var tool = Deps.YtDlp;
        if (!tool.Ok) return;
        if (!tool.Managed)
        {
            Append(T("시스템에 설치된 yt-dlp를 쓰고 있어요. 항상 최신으로 유지되도록 Acortube 전용 yt-dlp를 설치할게요."));
            InstallMissing(new List<string> { "yt-dlp" });
            return;
        }
        Append(T("yt-dlp 업데이트 확인 중…"));
        _updating = true;
        _bar.IsVisible = true;
        _bar.IsIndeterminate = true;
        Render();
        var (ok, _) = await YtdlpUpdater.RunAsync(tool.Path!, line => Dispatcher.UIThread.Post(() => Append(line)));
        Append(ok ? T("업데이트 완료") : T("업데이트 실패 - 로그를 확인해 주세요"));
        _updating = false;
        _bar.IsVisible = false;
        Recheck();
    }

    public async void Recheck()
    {
        if (_checking) return;
        _checking = true;
        Render();
        var deps = await Task.Run(Deps.CheckAll);
        _checking = false;
        Deps = deps;
        Render();
        DepsChanged?.Invoke(deps);
    }
}
