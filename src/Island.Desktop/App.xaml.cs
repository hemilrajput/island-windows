using System.Windows;
using Island.Windows.Displays;
using Island.Windows.Shell;

namespace Island.Desktop;

/// <summary>Composition root. Owns startup order and shutdown.</summary>
public partial class App : Application
{
    private const int MenuSettings = 1, MenuHide = 2, MenuRefresh = 3, MenuExit = 4;

    private SingleInstance? _instance;
    private ShellWindow? _shell;
    private DisplayRegistry? _displays;
    private WindowCoordinator? _windows;
    private SettingsWindow? _settings;
#if DEBUG
    private DemoFeed? _demo;
#endif

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instance = SingleInstance.TryAcquire();
        if (_instance is null)
        {
            Shutdown();
            return;
        }

        try
        {
            _shell = new ShellWindow("Island");
        }
        catch (Exception error)
        {
            MessageBox.Show(
                $"Island could not start its recovery window ({error.GetType().Name}). Try signing out and in again.",
                "Island");
            Shutdown(1);
            return;
        }

        _windows = new WindowCoordinator();
        _displays = new DisplayRegistry(new DisplayProbe(), Dispatcher, TimeProvider.System);
        _displays.Invalidated += _windows.CollapseAll;
        _displays.Unreliable += () => _windows.SetReliable(false);
        _displays.Updated += (topology, diff) =>
        {
            _windows.Apply(diff);
            _windows.SetReliable(true);
            _settings?.Update(topology, _windows.HostCount);
        };

        _shell.DisplaysChanged += _displays.Invalidate;
        _shell.LockChanged += _windows.SetLocked;
        _shell.MenuRequested += ShowMenu;
        _shell.CloseRequested += () => Shutdown();
        _instance.OnShowSettings(() => Dispatcher.BeginInvoke(ShowSettings));

        if (!_shell.HasTrayIcon)
        {
            ShowSettings(); // Without a tray icon this window is the only way to exit.
        }

        _displays.Invalidate();
#if DEBUG
        _demo = new DemoFeed(_windows.SetStatus);
#endif
    }

    protected override void OnExit(ExitEventArgs e)
    {
#if DEBUG
        _demo?.Dispose();
#endif
        _displays?.Dispose();
        _windows?.Dispose();
        _settings?.Close();
        _shell?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    private void ShowMenu(nint position)
    {
        int choice = _shell!.ShowMenu(
            [
                new TrayMenuItem(MenuSettings, "Settings"),
                new TrayMenuItem(MenuHide, _windows!.PresentationHidden ? "Show islands" : "Hide all"),
                new TrayMenuItem(MenuRefresh, "Refresh displays"),
                TrayMenuItem.Separator,
                new TrayMenuItem(MenuExit, "Exit"),
            ],
            position);
        switch (choice)
        {
            case MenuSettings:
                ShowSettings();
                break;
            case MenuHide:
                TogglePresentation();
                break;
            case MenuRefresh:
                _displays!.Invalidate();
                break;
            case MenuExit:
                Shutdown();
                break;
        }
    }

    private void TogglePresentation() => _windows!.SetPresentationHidden(!_windows.PresentationHidden);

    private void ShowSettings()
    {
        if (_settings is null)
        {
            _settings = new SettingsWindow();
            _settings.RefreshRequested += () => _displays!.Invalidate();
            _settings.HideRequested += TogglePresentation;
            _settings.ExitRequested += () => Shutdown();
            _settings.Closed += (_, _) => _settings = null;
            _settings.Update(_displays!.Current, _windows!.HostCount);
            _settings.Show();
        }

        _settings.Activate();
    }
}
