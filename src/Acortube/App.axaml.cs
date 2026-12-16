using Acortube.Core;
using Acortube.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using static Acortube.Core.I18n;

namespace Acortube;

public partial class App : Application
{
    private SingleInstance? _single;
    private TrayIcon? _tray;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var settings = Settings.Load();
            I18n.Load(settings.Language);
            ActualThemeVariantChanged += (_, _) => Look.Refresh();   // 코드에서 만든 글자·아이콘 색도 테마를 따라가게
            ApplyTheme(settings.Theme);
            var win = new MainWindow { ShutdownApp = () => Shutdown(desktop) };
            desktop.MainWindow = win;

            try
            {
                _tray = new TrayIcon
                {
                    Icon = Kit.AppIcon(),
                    ToolTipText = AppInfo.Name,
                    Menu = new NativeMenu
                    {
                        Items =
                        {
                            MenuItem(T("창 열기"), win.RaiseWindow),
                            MenuItem(T("구독 지금 확인"), win.CheckSubsNow),
                            new NativeMenuItemSeparator(),
                            MenuItem(T("종료"), win.QuitFromTray),
                        },
                    },
                };
                _tray.Clicked += (_, _) => win.RaiseWindow();
                TrayIcon.SetIcons(this, new TrayIcons { _tray });
                win.HasTray = true;
            }
            catch (Exception)
            {
                win.HasTray = false;
            }

            _single = new SingleInstance();
            _single.Activated += url => Dispatcher.UIThread.Post(() =>
            {
                if (url != null) win.OpenLink(url);
                else win.RaiseWindow();
            });
            _single.Start();

            // 맥: acortube:// 링크는 명령줄이 아니라 '주소 열기' 이벤트로 온다 (Info.plist 의 CFBundleURLTypes)
            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime act)
            {
                act.Activated += (_, e) =>
                {
                    if (e is ProtocolActivatedEventArgs p && p.Kind == ActivationKind.OpenUri
                        && DeepLink.Parse(p.Uri.OriginalString) is { } url)
                        Dispatcher.UIThread.Post(() => win.OpenLink(url));
                };
            }
            // Windows: 켤 때마다 acortube:// 링크를 지금 실행한 Acortube 에 자동으로 연결 (설치판·포터블·개발판 모두).
            // 마지막으로 켠 Acortube 가 링크를 받는다. 데이터 폴더를 따로 쓰는 시험 실행(TUBEGET_HOME)은 건드리지 않는다.
            if (OperatingSystem.IsWindows() && Environment.ProcessPath is { } exe
                && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TUBEGET_HOME")))
                _ = Task.Run(() => { if (OperatingSystem.IsWindows()) DeepLink.EnsureRegistered(exe, force: true); });
            // 리눅스: 프로그램 메뉴 + acortube:// 링크 (.desktop 파일)
            if (OperatingSystem.IsLinux() && Environment.ProcessPath is { } linuxExe
                && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TUBEGET_HOME")))
                _ = Task.Run(() => LinuxDesktop.Register(linuxExe));

            win.Show();
            if (Program.StartLink is { } startUrl) win.OpenLink(startUrl);
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>테마 바꾸기 (dark / light / auto). 창을 다시 열지 않아도 바로 바뀐다.</summary>
    public static void ApplyTheme(string theme)
    {
        if (Current == null) return;
        Current.RequestedThemeVariant = theme switch
        {
            "light" => ThemeVariant.Light,
            "auto" => ThemeVariant.Default,
            _ => ThemeVariant.Dark,
        };
        Look.Refresh();
    }

    private static NativeMenuItem MenuItem(string header, Action action)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => action();
        return item;
    }

    private void Shutdown(IClassicDesktopStyleApplicationLifetime desktop)
    {
        _single?.Dispose();
        if (_tray != null) _tray.IsVisible = false;
        desktop.Shutdown();
    }
}
