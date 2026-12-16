using System.ComponentModel;
using System.Runtime.CompilerServices;
using Acortube.Core;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>체크할 수 있는 목록 한 줄.</summary>
public sealed class CheckItem : INotifyPropertyChanged
{
    private bool _checked;
    private bool _visible = true;

    public CheckItem(string code, string label, bool isChecked, bool enabled = true, int index = 0)
    {
        Code = code; Label = label; _checked = isChecked; Enabled = enabled; Index = index;
    }

    public string Code { get; }
    public string Label { get; }
    public bool Enabled { get; }
    public int Index { get; }

    public bool Checked
    {
        get => _checked;
        set { if (_checked != value) { _checked = value; Raise(); } }
    }

    public bool Visible
    {
        get => _visible;
        set { if (_visible != value) { _visible = value; Raise(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));

    /// <summary>체크박스 목록 (가상화되어 수천 개도 가볍다).</summary>
    public static ListBox MakeList(IEnumerable<CheckItem> items, Action? changed = null)
    {
        var list = new ListBox
        {
            ItemsSource = items.ToList(),
            SelectionMode = SelectionMode.Single,
            ItemTemplate = new FuncDataTemplate<CheckItem>((item, _) =>
            {
                var cb = new CheckBox
                {
                    [!CheckBox.IsCheckedProperty] = new Binding(nameof(Checked)) { Mode = BindingMode.TwoWay },
                    [!CheckBox.ContentProperty] = new Binding(nameof(Label)),
                    [!Avalonia.Input.InputElement.IsEnabledProperty] = new Binding(nameof(Enabled)),
                };
                cb.IsCheckedChanged += (_, _) => changed?.Invoke();
                return cb;
            }),
        };
        return list;
    }
}

/// <summary>하나만 고르는 목록 (자막 목록과 같은 모양, 라디오 버튼).</summary>
public sealed class ChoiceList : Border
{
    private readonly List<RadioButton> _buttons = new();

    public event Action? Changed;

    protected override Type StyleKeyOverride => typeof(Border);

    public ChoiceList(IReadOnlyList<string> labels, int selected, double maxHeight = 150)
    {
        Classes.Add("choiceList");
        var group = "choice" + Guid.NewGuid().ToString("N");
        var col = new StackPanel { Spacing = 0 };
        for (int i = 0; i < labels.Count; i++)
        {
            var rb = new RadioButton { Content = labels[i], GroupName = group, IsChecked = i == selected, Margin = new Thickness(8, 0) };
            rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true) Changed?.Invoke(); };
            _buttons.Add(rb);
            col.Children.Add(rb);
        }
        if (selected < 0 && _buttons.Count > 0) _buttons[0].IsChecked = true;
        Child = new ScrollViewer { Content = col, MaxHeight = maxHeight };
    }

    public int SelectedIndex => _buttons.FindIndex(b => b.IsChecked == true);

    public new bool IsEnabled
    {
        get => base.IsEnabled;
        set { base.IsEnabled = value; Opacity = value ? 1 : 0.55; }
    }
}

/// <summary>
/// 영상별 자막 / 더빙(음성 언어) 선택 창.
/// 영상: 그 영상에 실제로 있는 자막 중에서 고른다. 재생목록: 영상마다 달라서 언어 코드로 고른다.
/// </summary>
public sealed class SubtitleDialog : DialogWindow
{
    private readonly bool _generic;
    private readonly List<CheckItem>? _manual, _auto, _genericItems;
    private readonly TextBox? _extra;
    private readonly CheckBox? _cbAuto;
    private ChoiceList _dub = null!;
    private readonly List<string> _dubCodes = new();
    private readonly Dictionary<string, RadioButton> _modes = new();

    public SubtitleDialog(MediaInfo? info, IReadOnlyList<string> selected, bool auto, string mode, bool audioMode, string dub = "")
        : base(T("자막 / 더빙 선택"), 540, 860)
    {
        CanResize = true;
        _generic = info is not { Kind: "video" };
        var sel = selected.ToHashSet();
        var top = new DockPanel();   // 마지막 목록이 남은 공간을 채움
        var head = Kit.Col(6);
        DockPanel.SetDock(head, Dock.Top);
        top.Children.Add(head);
        var foot = Kit.Col(6);
        foot.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(foot, Dock.Bottom);
        top.Children.Add(foot);
        Control? fill = null;

        if (_generic)
        {
            head.Children.Add(Kit.Text(T("재생목록 자막"), "section"));
            head.Children.Add(Kit.Text(T("영상마다 자막이 달라서 언어를 미리 골라두면, 그 언어 자막이 있는 영상만 함께 받아요."), "muted", wrap: true));
            var codes = Langs.Common.Concat(selected.Where(c => !Langs.Common.Contains(c))).Distinct().ToList();
            _genericItems = codes.Select(c => new CheckItem(c, Langs.Label(c), sel.Contains(c))).ToList();
            fill = CheckItem.MakeList(_genericItems);
            _extra = new TextBox { Watermark = T("다른 언어 코드 직접 입력 (예: ar, hi)") };
            _cbAuto = Kit.Check(T("올린 자막이 없으면 자동 생성 자막 받기"), auto);
            foot.Children.Add(_extra);
            foot.Children.Add(_cbAuto);
        }
        else
        {
            var subs = info!.Subtitles;
            var autos = info.AutoCaptions;
            if (subs.Count == 0 && autos.Count == 0)
                head.Children.Add(Kit.Text(T("이 영상에는 자막이 없어요."), "notice"));
            if (subs.Count > 0)
            {
                head.Children.Add(Kit.Text(T("올린 자막") + $" ({subs.Count})", "section"));
                _manual = Langs.SortManual(subs).Select(kv => new CheckItem(kv.Key, Langs.Label(kv.Key, kv.Value), sel.Contains(kv.Key))).ToList();
                var ml = CheckItem.MakeList(_manual);
                ml.MaxHeight = Math.Min(40 + 30 * subs.Count, 190);
                head.Children.Add(ml);
            }
            var subCodes = subs.Select(kv => kv.Key).ToHashSet();
            var autosOnly = autos.Where(kv => !subCodes.Contains(kv.Key)).ToList();
            if (autosOnly.Count > 0)
            {
                head.Children.Add(Kit.Text(T("자동 생성 자막") + $" ({autosOnly.Count})", "section"));
                head.Children.Add(Kit.Text(T("자동 인식/자동 번역 자막이에요. 정확도가 낮을 수 있고, 번역 자막은 가끔 받기에 실패해요."), "small", wrap: true));
                var filter = new TextBox { Watermark = T("언어 검색") };
                head.Children.Add(filter);
                _auto = Langs.SortAuto(autosOnly).Select(kv => new CheckItem(kv.Key, Langs.Label(kv.Key, kv.Value), sel.Contains(kv.Key))).ToList();
                var list = CheckItem.MakeList(_auto);
                filter.TextChanged += (_, _) =>
                {
                    var t = (filter.Text ?? "").Trim().ToLowerInvariant();
                    list.ItemsSource = t.Length == 0 ? _auto : _auto.Where(i => i.Label.ToLowerInvariant().Contains(t)).ToList();
                };
                fill = list;
            }
        }

        // 더빙 (음성 언어)
        foot.Children.Add(Kit.Text(T("더빙 (음성 언어)"), "section"));
        var dubItems = new List<string> { T("원본 음성 (기본)") };
        _dubCodes.Add("");
        string dubNote;
        if (_generic)
        {
            var codes = Langs.Common.Take(3).Concat(Langs.Common.Where(c => c is not ("zh-Hans" or "zh-Hant")))
                .Concat(dub.Length > 0 ? new[] { dub } : Array.Empty<string>()).Distinct();
            foreach (var c in codes) { dubItems.Add(Langs.Label(c)); _dubCodes.Add(c); }
            dubNote = T("영상마다 다르고, 고른 언어 음성이 없는 영상은 원본 음성으로 받아요.");
        }
        else
        {
            var dubs = info!.Dubs;
            foreach (var kv in Langs.SortAuto(dubs))
            {
                dubItems.Add(Langs.Label(kv.Key) + (kv.Value == "original" ? T(" (원본)") : ""));
                _dubCodes.Add(kv.Key);
            }
            if (dub.Length > 0 && !_dubCodes.Contains(dub)) { dubItems.Add(Langs.Label(dub)); _dubCodes.Add(dub); }
            dubNote = dubs.Count > 1 ? T("유튜브의 자동 더빙 등 다른 언어 음성으로 받아요.")
                : T("이 영상에는 다른 언어 음성이 없어요. (원본 음성으로 받아요)");
        }
        _dub = new ChoiceList(dubItems, Math.Max(0, _dubCodes.IndexOf(dub)), 112) { IsEnabled = dubItems.Count > 1 };
        foot.Children.Add(_dub);
        foot.Children.Add(Kit.Text(dubNote, "small", wrap: true));

        // 저장 방식
        foot.Children.Add(Kit.Text(T("저장 방식"), "section"));
        foreach (var (key, label, desc) in Langs.Modes)
        {
            var rb = new RadioButton { Content = label, GroupName = "submode" };
            ToolTip.SetTip(rb, desc);
            _modes[key] = rb;
            foot.Children.Add(rb);
        }
        (_modes.GetValueOrDefault(mode) ?? _modes["embed"]).IsChecked = true;
        if (audioMode)
        {
            foreach (var (k, rb) in _modes) rb.IsEnabled = k == "file";
            _modes["file"].IsChecked = true;
            foot.Children.Add(Kit.Text(T("음원 파일에는 자막을 넣을 수 없어서 .srt 파일로 저장돼요."), "small"));
        }
        if (fill != null) top.Children.Add(fill);
        SetBody(top);

        LeftButtons.Children.Add(Kit.Btn(T("자막 모두 해제"), "ghost", click: () =>
        {
            foreach (var l in new[] { _manual, _auto, _genericItems })
                if (l != null) foreach (var i in l) i.Checked = false;
        }));
        AddOk(T("확인"));
        AddCancel();
    }

    public string ResultDub() => _dub.SelectedIndex >= 0 ? _dubCodes[_dub.SelectedIndex] : "";

    /// <summary>(언어 코드 목록, 자동 생성 자막 허용, 저장 방식)</summary>
    public (List<string> Langs, bool Auto, string Mode) ResultSelection()
    {
        var mode = _modes.FirstOrDefault(kv => kv.Value.IsChecked == true).Key ?? "embed";
        if (_generic)
        {
            var langs = _genericItems!.Where(i => i.Checked).Select(i => i.Code).ToList();
            var extra = (_extra!.Text ?? "").Replace(" ", ",").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0);
            foreach (var x in extra) if (!langs.Contains(x)) langs.Add(x);
            return (langs, _cbAuto!.IsOn(), mode);
        }
        var manual = _manual?.Where(i => i.Checked).Select(i => i.Code).ToList() ?? new();
        var autos = _auto?.Where(i => i.Checked).Select(i => i.Code).ToList() ?? new();
        return (manual.Concat(autos).ToList(), autos.Count > 0, mode);
    }
}
