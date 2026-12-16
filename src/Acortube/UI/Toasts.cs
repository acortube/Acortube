using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using static Acortube.Core.I18n;

namespace Acortube.UI;

/// <summary>창 오른쪽 아래에 알림을 쌓아서 보여주고, 시간이 지나면 지워요.</summary>
public sealed class ToastHost : StackPanel
{
    private readonly List<(Border Toast, string Key, DispatcherTimer Timer)> _toasts = new();

    public ToastHost()
    {
        Spacing = 10;
        Width = 320;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Bottom;
        Margin = new Thickness(16);
    }

    public void Show(string kind, string title, string body = "", int timeoutMs = 5000)
    {
        var key = kind + "\u0001" + title + "\u0001" + body;
        // 같은 내용이 이미 떠 있으면 새로 만들지 않고 시간만 늘린다
        foreach (var t in _toasts)
        {
            if (t.Key != key) continue;
            t.Timer.Stop();
            t.Timer.Interval = TimeSpan.FromMilliseconds(timeoutMs);
            t.Timer.Start();
            return;
        }
        var color = kind switch { "error" => Look.Danger, "warn" => Look.Warning, _ => Look.Success };
        var icon = Icons.Make(kind == "ok" ? "check_circle" : "error_circle", color, 22);
        icon.VerticalAlignment = VerticalAlignment.Top;
        var col = new StackPanel { Spacing = 3 };
        col.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrEmpty(body))
        {
            var b = new TextBlock
            {
                Text = body, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = Look.Brush(Look.Muted),
            };
            ToolTip.SetTip(b, body);
            col.Children.Add(b);
        }
        Border toast = null!;
        var close = Kit.IconBtn("close", T("닫기"), () => Dismiss(toast), Look.Muted, 14, 24);
        close.VerticalAlignment = VerticalAlignment.Top;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
        grid.Children.Add(icon);
        Grid.SetColumn(col, 1);
        grid.Children.Add(col);
        Grid.SetColumn(close, 2);
        grid.Children.Add(close);
        toast = new Border { Child = grid, Padding = new Thickness(14, 12, 8, 12) };
        toast.Classes.Add("toast");
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(timeoutMs) };
        timer.Tick += (_, _) => Dismiss(toast);
        _toasts.Add((toast, key, timer));
        Children.Add(toast);
        if (_toasts.Count > 4) Dismiss(_toasts[0].Toast);
        timer.Start();
    }

    private void Dismiss(Border toast)
    {
        var i = _toasts.FindIndex(t => t.Toast == toast);
        if (i < 0) return;
        _toasts[i].Timer.Stop();
        _toasts.RemoveAt(i);
        Children.Remove(toast);
    }
}

/// <summary>
/// 창이 숨어 있을 때(트레이) 화면 오른쪽 아래에 잠깐 뜨는 알림 창.
/// </summary>
public static class DesktopNotifier
{
    private static Window? _current;

    public static void Show(string title, string body, Action? onClick = null)
    {
        _current?.Close();
        var col = new StackPanel { Spacing = 3 };
        col.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrEmpty(body))
            col.Children.Add(new TextBlock
            {
                Text = body, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = Look.Brush(Look.Muted),
            });
        var img = new Image { Source = Kit.AppIconBitmap(), Width = 32, Height = 32, VerticalAlignment = VerticalAlignment.Top };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        grid.Children.Add(img);
        Grid.SetColumn(col, 1);
        grid.Children.Add(col);
        var border = new Border
        {
            Child = grid, Padding = new Thickness(14, 12), Background = Look.Brush(Look.Popup),
            BorderBrush = Look.Brush(Look.Border), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
        };
        var w = new Window
        {
            Width = 340, SizeToContent = SizeToContent.Height, SystemDecorations = SystemDecorations.None,
            Topmost = true, ShowInTaskbar = false, ShowActivated = false, CanResize = false,
            Background = Brushes.Transparent, TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
            Content = border, FontFamily = Look.Font(), Title = "Acortube",
        };
        w.PointerPressed += (_, _) =>
        {
            w.Close();
            onClick?.Invoke();
        };
        w.Opened += (_, _) =>
        {
            var screen = w.Screens.Primary;
            if (screen == null) return;
            var area = screen.WorkingArea;
            double scale = screen.Scaling;
            var size = w.Bounds.Size;
            int x = (int)(area.Right - (size.Width + 16) * scale);
            int y = (int)(area.Bottom - (size.Height + 16) * scale);
            w.Position = new PixelPoint(x, y);
        };
        _current = w;
        w.Closed += (_, _) => { if (_current == w) _current = null; };
        w.Show();
        DispatcherTimer.RunOnce(() => { try { w.Close(); } catch (Exception) { } }, TimeSpan.FromSeconds(6));
    }
}
