using System.Diagnostics;
using System.Text;
using Acortube.Core;
using Avalonia.Platform;

namespace Acortube.UI;

/// <summary>
/// 리눅스: 프로그램 메뉴에 Acortube 를 넣고 acortube:// 링크를 이 프로그램에 연결한다.
/// ~/.local/share/applications/acortube.desktop (MimeType=x-scheme-handler/acortube) + xdg-mime.
/// 켤 때마다 확인해서, 실행 파일 위치가 바뀌었으면(새 버전을 다른 폴더에 풀었을 때) 다시 쓴다.
/// </summary>
public static class LinuxDesktop
{
    public const string FileName = "acortube.desktop";

    public static void Register(string exe)
    {
        try
        {
            var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (string.IsNullOrEmpty(dataHome)) dataHome = Path.Combine(Paths.Home(), ".local", "share");
            var apps = Path.Combine(dataHome, "applications");
            Directory.CreateDirectory(apps);

            // 아이콘은 데이터 폴더에 (앱 안의 icon.png 를 꺼내서)
            var icon = Path.Combine(Paths.DataDir(), "acortube.png");
            if (!File.Exists(icon))
            {
                using var src = AssetLoader.Open(new Uri("avares://Acortube/Assets/icon.png"));
                using var dst = File.Create(icon);
                src.CopyTo(dst);
            }

            var content = Content(exe, icon);
            var path = Path.Combine(apps, FileName);
            if (File.Exists(path) && File.ReadAllText(path) == content) return;   // 이미 이 프로그램
            File.WriteAllText(path, content, new UTF8Encoding(false));
            Run("xdg-mime", "default", FileName, "x-scheme-handler/" + DeepLink.Scheme);
            Run("update-desktop-database", apps);
        }
        catch (Exception)
        {
            // 메뉴·링크 등록이 안 돼도 프로그램은 그대로 쓴다
        }
    }

    /// <summary>.desktop 파일 내용 (테스트용으로 따로).</summary>
    public static string Content(string exe, string icon) =>
        "[Desktop Entry]\n" +
        "Type=Application\n" +
        "Name=Acortube\n" +
        "GenericName=YouTube Downloader\n" +
        "GenericName[ko]=유튜브 다운로더\n" +
        "Comment=Download YouTube videos and audio\n" +
        "Comment[ko]=유튜브 영상과 음원 받기\n" +
        $"Exec={Quote(exe)} %u\n" +
        $"Icon={icon}\n" +
        "Terminal=false\n" +
        "Categories=AudioVideo;Network;\n" +
        $"MimeType=x-scheme-handler/{DeepLink.Scheme};\n" +
        "StartupWMClass=Acortube\n";

    /// <summary>Exec 줄 따옴표 규칙: "…" 안에서 \ " ` $ 는 앞에 \ 를 붙인다.</summary>
    public static string Quote(string path)
    {
        var sb = new StringBuilder("\"");
        foreach (var ch in path)
        {
            if (ch is '\\' or '"' or '`' or '$') sb.Append('\\');
            sb.Append(ch);
        }
        return sb.Append('"').ToString();
    }

    private static void Run(string file, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            p?.WaitForExit(5000);
        }
        catch (Exception)
        {
            // xdg-utils 가 없는 배포판도 있다
        }
    }
}
