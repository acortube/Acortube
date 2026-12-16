using System.Runtime.InteropServices;
using Acortube.Core;
using Avalonia;

namespace Acortube;

internal static class Program
{
    /// <summary>acortube:// 링크로 켜졌을 때 그 영상 주소 (창이 뜨면 불러온다).</summary>
    public static string? StartLink { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        var link = DeepLink.FromArgs(args);
        if (SingleInstance.NotifyRunningInstance(link))
            return 0;   // 이미 켜져 있는 창을 앞으로 가져옴 (링크면 그 창에서 불러온다)
        StartLink = link;
        if (OperatingSystem.IsWindows())
        {
            // 설치 프로그램이 만든 바로가기와 같은 ID: 작업 표시줄에 고정한 아이콘과 창이 한 묶음으로 보인다
            try { SetCurrentProcessExplicitAppUserModelID("Acortube.App"); } catch (Exception) { }
        }
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { ShowInDock = true })
            .LogToTrace();
}
