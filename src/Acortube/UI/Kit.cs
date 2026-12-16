using Acortube.Core;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>화면 조각을 만드는 작은 도우미들.</summary>
public static class Kit
{
    public static TextBlock Text(string text, string? cls = null, bool wrap = false)
    {
        var t = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
        if (cls != null) foreach (var c in cls.Split(' ')) t.Classes.Add(c);
        if (wrap) t.TextWrapping = TextWrapping.Wrap;
        return t;
    }

    public static Button Btn(string text, string? cls = null, string? tooltip = null, Action? click = null)
    {
        var b = new Button { Content = text, VerticalAlignment = VerticalAlignment.Center };
        if (cls != null) foreach (var c in cls.Split(' ')) b.Classes.Add(c);
        if (tooltip != null) ToolTip.SetTip(b, tooltip);
        if (click != null) b.Click += (_, _) => click();
        return b;
    }

    public static Button IconBtn(string icon, string tooltip, Action? click = null, string color = Look.Icon,
        double size = 20, double box = 34)
    {
        var b = new Button
        {
            Content = Icons.Make(icon, color, size), Width = box, Height = box, Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        b.Classes.Add("icon");
        ToolTip.SetTip(b, tooltip);
        AutomationProperties.SetName(b, tooltip);
        if (click != null) b.Click += (_, _) => click();
        return b;
    }

    /// <summary>아이콘 + 글자 버튼</summary>
    public static Button IconTextBtn(string icon, string text, string cls, string iconColor = "#ffffff", double size = 20)
    {
        var b = new Button
        {
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { Icons.Make(icon, iconColor, size), new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } },
            },
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        foreach (var c in cls.Split(' ')) b.Classes.Add(c);
        AutomationProperties.SetName(b, text);
        return b;
    }

    public static StackPanel Row(double spacing = 8, params Control[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    public static StackPanel Col(double spacing = 8, params Control[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Vertical, Spacing = spacing };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    /// <summary>체크박스 아래에 들여써서 붙이는 작은 설명.</summary>
    public static TextBlock Hint(string text, double indent = 28)
    {
        var t = Text(text, "small", wrap: true);
        t.Margin = new Thickness(indent, 0, 0, 6);
        return t;
    }

    public static CheckBox Check(string text, bool on)
    {
        return new CheckBox { Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = on };
    }

    public static bool IsOn(this CheckBox cb) => cb.IsChecked == true;

    /// <summary>제목 있는 묶음 상자.</summary>
    public static Border Group(string title, params Control[] children)
    {
        var col = Col(4);
        col.Children.Add(Text(title, "groupTitle"));
        foreach (var c in children) col.Children.Add(c);
        var b = new Border { Child = col };
        b.Classes.Add("group");
        return b;
    }

    /// <summary>
    /// 이름 칸 폭을 같은 범위(IsSharedSizeScope) 안의 가장 긴 이름에 맞추는 줄.
    /// 고정 폭(100 등)을 쓰면 "종류"처럼 짧은 이름 뒤에 빈 칸이 크게 남는다.
    /// </summary>
    public static Grid LabelGrid()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = "formLabel" });
        g.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        return g;
    }

    /// <summary>이름 없이 입력칸 자리에 맞춰 들여 쓴 줄 (체크박스·설명 등).</summary>
    public static Grid Indented(Control c)
    {
        var g = LabelGrid();
        Grid.SetColumn(c, 1);
        g.Children.Add(c);
        return g;
    }

    /// <summary>왼쪽 이름 + 오른쪽 입력칸 한 줄. labelWidth 0이면 이름 길이에 맞춘다(LabelGrid).</summary>
    public static Grid FormRow(string label, Control field, double labelWidth = 150)
    {
        var g = labelWidth > 0 ? new Grid { ColumnDefinitions = new ColumnDefinitions($"{labelWidth},*") } : LabelGrid();
        var l = Text(label, "muted");
        l.VerticalAlignment = VerticalAlignment.Center;
        if (labelWidth <= 0) l.Margin = new Thickness(0, 0, 12, 0);
        g.Children.Add(l);
        Grid.SetColumn(field, 1);
        g.Children.Add(field);
        return g;
    }

    public static Bitmap AppIconBitmap() =>
        new(AssetLoader.Open(new Uri("avares://Acortube/Assets/icon.png")));

    public static WindowIcon AppIcon() =>
        new(AssetLoader.Open(new Uri("avares://Acortube/Assets/icon.png")));

    public static IClipboard? Clipboard(Visual v) => TopLevel.GetTopLevel(v)?.Clipboard;

    public static async Task CopyText(Visual v, string text)
    {
        var cb = Clipboard(v);
        if (cb != null) await cb.SetTextAsync(text);
    }

    /// <summary>메뉴를 버튼 아래에 띄운다.</summary>
    public static void ShowMenu(Control anchor, IEnumerable<(string? Text, Action? Act, bool Enabled)> items,
        PlacementMode placement = PlacementMode.BottomEdgeAlignedLeft)
    {
        var flyout = new MenuFlyout { Placement = placement };
        foreach (var (text, act, enabled) in items)
        {
            if (text == null)
            {
                flyout.Items.Add(new Separator());
                continue;
            }
            var mi = new MenuItem { Header = text, IsEnabled = enabled };
            if (act != null) mi.Click += (_, _) => act();
            flyout.Items.Add(mi);
        }
        flyout.ShowAt(anchor);
    }
}

/// <summary>확인/취소 버튼이 있는 작은 창의 바탕.</summary>
public class DialogWindow : Window
{
    protected readonly DockPanel Root = new() { Margin = new Thickness(20, 18, 20, 16) };
    protected readonly StackPanel Buttons = new()
    {
        Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
        Margin = new Thickness(0, 14, 0, 0),
    };
    protected readonly StackPanel LeftButtons = new()
    {
        Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Left,
        Margin = new Thickness(0, 14, 0, 0),
    };

    public DialogWindow(string title, double width, double? height = null)
    {
        Title = title;
        Width = width;
        if (height != null) Height = height.Value;
        else SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        CanResize = height != null;
        Icon = Kit.AppIcon();
        FontFamily = Look.Font();
        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        bottom.Children.Add(LeftButtons);
        Grid.SetColumn(Buttons, 1);
        bottom.Children.Add(Buttons);
        DockPanel.SetDock(bottom, Dock.Bottom);
        Root.Children.Add(bottom);
        Content = Root;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { Close(false); e.Handled = true; }
        };
    }

    /// <summary>가운데 내용 (마지막에 넣은 것이 남은 공간을 채움).</summary>
    protected void SetBody(Control body) => Root.Children.Add(body);

    protected Button AddOk(string text, Func<bool>? onOk = null)
    {
        var b = Kit.Btn(text, "primary");
        b.IsDefault = true;
        b.Click += (_, _) =>
        {
            if (onOk == null || onOk()) Close(true);
        };
        Buttons.Children.Add(b);
        return b;
    }

    protected Button AddCancel(string? text = null)
    {
        var b = Kit.Btn(text ?? T("취소"));
        b.IsCancel = true;
        b.Click += (_, _) => Close(false);
        Buttons.Children.Add(b);
        return b;
    }

    public Task<bool> ShowFor(Window owner) => ShowDialog<bool>(owner);
}

/// <summary>간단한 알림/질문 창.</summary>
public sealed class MessageBox : DialogWindow
{
    private MessageBox(string title, string text, string? icon) : base(title, 460)
    {
        var row = new DockPanel();
        if (icon != null)
        {
            var ic = Icons.Make(icon, icon == "error_circle" ? Look.Warning : Look.Muted, 28);
            ic.Margin = new Thickness(0, 0, 14, 0);
            ic.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(ic, Dock.Left);
            row.Children.Add(ic);
        }
        row.Children.Add(Kit.Text(text, wrap: true));
        SetBody(row);
    }

    public static async Task Info(Window owner, string title, string text)
    {
        var m = new MessageBox(title, text, "info");
        m.AddOk(T("확인"));
        await m.ShowFor(owner);
    }

    public static async Task<bool> Ask(Window owner, string title, string text, string? yes = null, string? no = null)
    {
        var m = new MessageBox(title, text, "info");
        m.AddOk(yes ?? T("예"));
        m.AddCancel(no ?? T("아니요"));
        return await m.ShowFor(owner);
    }

    public static async Task Warn(Window owner, string title, string text)
    {
        var m = new MessageBox(title, text, "error_circle");
        m.AddOk(T("확인"));
        await m.ShowFor(owner);
    }
}

/// <summary>로그를 보여주는 창 (복사 가능).</summary>
public sealed class LogDialog : DialogWindow
{
    public LogDialog(string title, IEnumerable<string> lines) : base(title, 760, 480)
    {
        var text = string.Join("\n", lines);
        var box = new TextBox
        {
            Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace"), FontSize = 12,
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(box, ScrollBarVisibility.Auto);
        SetBody(box);
        var copy = Kit.Btn(T("복사"), "ghost");
        copy.Click += async (_, _) =>
        {
            await Kit.CopyText(this, text);
            copy.Content = T("복사했어요 ✓");
        };
        LeftButtons.Children.Add(copy);
        AddOk(T("닫기"));
    }

    public static Task Show(Window owner, string title, IEnumerable<string> lines) =>
        new LogDialog(title, lines).ShowFor(owner);
}

/// <summary>
/// 숫자 조절기: [−] 값 [+]. 누르고 있으면 계속 바뀌고, 끝값에서는 그쪽 버튼이 꺼진다.
/// 키보드 ↑↓(또는 ←→)와 마우스 휠로도 바꿀 수 있다.
/// </summary>
public sealed class Stepper : Border
{
    private readonly RepeatButton _minus, _plus;
    private readonly TextBlock _text;
    private int _value;

    public int Minimum { get; }
    public int Maximum { get; }
    public event Action<int>? ValueChanged;

    // Border 를 물려받았으니 App.axaml 의 "Border.stepper" 스타일을 그대로 쓴다
    protected override Type StyleKeyOverride => typeof(Border);

    public Stepper(int minimum, int maximum, int value, string name)
    {
        Minimum = minimum;
        Maximum = maximum;
        _minus = MakeButton("minus", T("줄이기"), -1);
        _plus = MakeButton("plus", T("늘리기"), +1);
        _text = new TextBlock
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Look.Brush(Look.Text),
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("32,44,32") };
        Grid.SetColumn(_text, 1);
        Grid.SetColumn(_plus, 2);
        grid.Children.Add(_minus);
        grid.Children.Add(_text);
        grid.Children.Add(_plus);
        Child = grid;
        Classes.Add("stepper");
        Height = 34;
        HorizontalAlignment = HorizontalAlignment.Left;
        Focusable = true;
        AutomationProperties.SetName(this, name);
        SetValue(value, notify: false);
    }

    public int Value
    {
        get => _value;
        set => SetValue(value, notify: true);
    }

    private RepeatButton MakeButton(string icon, string tip, int delta)
    {
        var b = new RepeatButton
        {
            Content = Icons.Make(icon, Look.Icon, 16, 2), Padding = new Thickness(0), Width = 32, Height = 34,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Delay = 400, Interval = 90, Focusable = false,
        };
        b.Classes.Add("stepperBtn");
        ToolTip.SetTip(b, tip);
        AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => Value += delta;
        return b;
    }

    private void SetValue(int v, bool notify)
    {
        v = Math.Clamp(v, Minimum, Maximum);
        bool changed = v != _value;
        _value = v;
        _text.Text = v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _minus.IsEnabled = v > Minimum;
        _plus.IsEnabled = v < Maximum;
        if (changed && notify) ValueChanged?.Invoke(v);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int d = e.Key switch { Key.Up or Key.Right or Key.Add or Key.OemPlus => 1, Key.Down or Key.Left or Key.Subtract or Key.OemMinus => -1, _ => 0 };
        if (d != 0) { Value += d; e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (e.Delta.Y != 0) { Value += e.Delta.Y > 0 ? 1 : -1; e.Handled = true; }
        base.OnPointerWheelChanged(e);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        base.OnPointerPressed(e);
    }
}
