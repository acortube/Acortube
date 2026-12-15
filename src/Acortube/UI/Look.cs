using Avalonia.Media;

namespace Acortube.UI;

/// <summary>색 (빨강 포인트의 어두운 테마). 스타일은 App.axaml.</summary>
public static class Look
{
    public const string Accent = "#ff4d4f";
    public const string AccentText = "#ff7b7d";
    public const string Surface2 = "#272a31";
    public const string Text = "#e8e9ec";
    public const string Muted = "#9aa0aa";
    public const string Placeholder = "#6b717c";
    public const string Icon = "#aab0ba";
    public const string Success = "#3ecf8e";
    public const string Danger = "#ff6b6b";
    public const string Warning = "#f5b544";

    public static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));

    public static FontFamily Font() =>
        OperatingSystem.IsWindows() ? new FontFamily("Segoe UI, Malgun Gothic")
        : OperatingSystem.IsMacOS() ? new FontFamily(".AppleSystemUIFont, Apple SD Gothic Neo")
        : FontFamily.Default;

    /// <summary>✔ ✖ 는 이모지 글꼴(보라색)로 그려질 수 있어서 글자용 기호로 바꾼다.</summary>
    public static string Glyphs(string text) => text.Replace("✔", "✓").Replace("✖", "✕");
}
