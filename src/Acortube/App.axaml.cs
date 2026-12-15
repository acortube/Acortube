using Acortube.Core;
using Acortube.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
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
            I18n.Load(Settings.Load().Language);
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
            _single.Activated += () => Dispatcher.UIThread.Post(win.RaiseWindow);
            _single.Start();
            win.Show();
        }
        base.OnFrameworkInitializationCompleted();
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
