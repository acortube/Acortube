using Avalonia;
using Avalonia.Media;

namespace Acortube.UI;

/// <summary>
/// 색. 이름은 App.axaml 의 테마 색(어두운/밝은) 이름이고, '#'으로 시작하면 테마와 상관없는 고정 색.
/// 코드에서 만든 글자·아이콘 색도 테마를 바꾸면 바로 따라 바뀌도록, 같은 이름은 브러시 하나를 같이 쓰고
/// 테마가 바뀔 때 그 브러시의 색만 바꾼다 (Refresh).
/// </summary>
public static class Look
{
    public const string Accent = "AcAccent";
    public const string AccentText = "AcAccentText";
    public const string Surface2 = "AcRaised";
    public const string Text = "AcText";
    public const string Muted = "AcMuted";
    public const string Placeholder = "AcPlaceholder";
    public const string Icon = "AcIcon";
    public const string Success = "AcSuccess";
    public const string Danger = "AcDanger";
    public const string Warning = "AcNotice";
    public const string Line = "AcLine";
    public const string Border = "AcBorder";
    public const string Popup = "AcPopup";
    public const string Faint = "AcFaint";

    private static readonly Dictionary<string, SolidColorBrush> Shared = new();

    public static IBrush Brush(string color)
    {
        if (color.StartsWith('#')) return new SolidColorBrush(Color.Parse(color));
        if (!Shared.TryGetValue(color, out var b))
        {
            b = new SolidColorBrush(Resolve(color));
            Shared[color] = b;
        }
        return b;
    }

    /// <summary>테마가 바뀌면 코드에서 쓰는 색도 새 테마 색으로.</summary>
    public static void Refresh()
    {
        foreach (var (key, brush) in Shared) brush.Color = Resolve(key);
    }

    private static Color Resolve(string key)
    {
        var app = Application.Current;
        if (app != null && app.TryGetResource(key, app.ActualThemeVariant, out var v))
        {
            if (v is ISolidColorBrush sb) return sb.Color;
            if (v is Color c) return c;
        }
        return Colors.Magenta;   // 이름이 틀리면 눈에 띄게
    }

    public static FontFamily Font() =>
        OperatingSystem.IsWindows() ? new FontFamily("Segoe UI, Malgun Gothic")
        : OperatingSystem.IsMacOS() ? new FontFamily(".AppleSystemUIFont, Apple SD Gothic Neo")
        : FontFamily.Default;

    /// <summary>✔ ✖ 는 이모지 글꼴(보라색)로 그려질 수 있어서 글자용 기호로 바꾼다.</summary>
    public static string Glyphs(string text) => text.Replace("✔", "✓").Replace("✖", "✕");
}
