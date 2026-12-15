namespace Acortube.Core;

/// <summary>앱 이름과 버전.</summary>
public static class AppInfo
{
    public const string Name = "Acortube";
    public const string Version = "0.3.3";
    /// <summary>알파(0.0.x) → 베타(0.x) → 정식(1.0.0). 화면에 보일 때는 I18n.T() 로 번역.</summary>
    public const string Stage = "베타";
    public const string RepoUrl = "https://github.com/acortube/Acortube";

    public static string VersionText() => string.IsNullOrEmpty(Stage) ? Version : $"{Version} ({I18n.T(Stage)})";
}
