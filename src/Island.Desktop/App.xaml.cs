using System.Windows;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Windows.Displays;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>Composition root. Owns startup order, shared state and shutdown.</summary>
public partial class App : Application
{
    private const int MenuTasks = 1, MenuSettings = 2, MenuIdentify = 3, MenuHide = 4, MenuRefresh = 5, MenuExit = 6;
    private const int HotKeyTasks = 1, HotKeyPresentation = 2;

    private SingleInstance? _instance;
    private ShellWindow? _shell;
    private SettingsService? _settings;
    private DisplayRegistry? _displays;
    private WindowCoordinator? _windows;
    private DesktopObserver? _observer;
    private DispatcherTimer? _observerThrottle;
    private IdentifyBadges? _badges;
    private SettingsWindow? _settingsWindow;
    private TaskWindow? _taskWindow;
    private Topology _topology = Topology.Empty;
    private IslandStatus _status = IslandStatus.Empty;
    private ShortcutSettings? _boundShortcuts;
    private string? _shortcutNotice;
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

        _settings = new SettingsService(new SettingsStore(SettingsStore.DefaultDirectory), Dispatcher);
        _windows = new WindowCoordinator();
        _badges = new IdentifyBadges();
        _displays = new DisplayRegistry(new DisplayProbe(), Dispatcher, TimeProvider.System);
        _observer = new DesktopObserver();
        _observerThrottle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };

        _settings.Changed += ApplySettings;
        _windows.TaskWindowRequested += OpenTasks;
        _displays.Invalidated += _windows.CollapseAll;
        _displays.Unreliable += () => _windows.SetReliable(false);
        _displays.Updated += () =>
        {
            Reconcile();
            _windows.SetReliable(true);
        };
        _observer.Changed += _observerThrottle.Start; // Starting a running timer does not delay it.
        _observerThrottle.Tick += (_, _) =>
        {
            _observerThrottle.Stop();
            UpdateOccupied();
        };
        _shell.DisplaysChanged += () =>
        {
            Theme.Apply(Resources, _settings.Current.Theme);
            _displays.Invalidate();
        };
        _shell.LockChanged += OnLockChanged;
        _shell.MenuRequested += ShowMenu;
        _shell.HotKeyPressed += OnHotKey;
        _shell.CloseRequested += () => Shutdown();
        _instance.OnShowSettings(() => Dispatcher.BeginInvoke(ShowSettings));

        ApplySettings();
        if (!_shell.HasTrayIcon)
        {
            ShowSettings(); // Without a tray icon this window is the only way to exit.
        }

        _displays.Invalidate();
#if DEBUG
        _demo = new DemoFeed(SetStatus);
#endif
    }

    protected override void OnExit(ExitEventArgs e)
    {
#if DEBUG
        _demo?.Dispose();
#endif
        _observerThrottle?.Stop();
        _observer?.Dispose();
        _displays?.Dispose();
        _badges?.Dispose();
        _windows?.Dispose();
        _taskWindow?.Close();
        _settingsWindow?.Close();
        _shell?.Dispose();
        _settings?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    private void ApplySettings()
    {
        IslandSettings settings = _settings!.Current;
        Theme.Apply(Resources, settings.Theme);
        if (settings.PresentationHidden)
        {
            _taskWindow?.Close();
        }

        if (settings.Shortcuts != _boundShortcuts)
        {
            _boundShortcuts = settings.Shortcuts;
            var failed = new List<string>();
            Bind(HotKeyTasks, settings.Shortcuts.Tasks);
            Bind(HotKeyPresentation, settings.Shortcuts.Presentation);
            _shortcutNotice = failed.Count == 0
                ? null
                : $"Another app already uses {string.Join(" and ", failed)}. Use the tray menu instead.";

            void Bind(int id, Chord? chord)
            {
                if (!_shell!.RegisterHotKey(id, chord))
                {
                    failed.Add(chord!.ToString());
                }
            }
        }

        Reconcile();
    }

    private void Reconcile()
    {
        IslandSettings settings = _settings!.Current;
        _topology = DisplayPolicy.MatchProfiles(_displays!.Current, settings);
        _windows!.Apply(_topology, settings);
        UpdateOccupied();
        UpdateSettingsWindow();
    }

    private void UpdateOccupied() =>
        _windows!.SetOccupied(FullscreenPolicy.FindOccupied(DesktopObserver.ReadWindows(), _topology.Screens));

    private void SetStatus(IslandStatus status)
    {
        _status = status;
        _windows!.SetStatus(status);
        _taskWindow?.SetStatus(status);
    }

    private void OnLockChanged(bool locked)
    {
        _windows!.SetLocked(locked);
        if (locked)
        {
            _taskWindow?.Close();
        }
    }

    private void OnHotKey(int id)
    {
        if (id == HotKeyTasks)
        {
            OpenTasks(null);
        }
        else if (id == HotKeyPresentation)
        {
            TogglePresentation();
        }
    }

    private void ShowMenu(nint position)
    {
        int choice = _shell!.ShowMenu(
            [
                new TrayMenuItem(MenuTasks, "Tasks"),
                new TrayMenuItem(MenuSettings, "Settings"),
                new TrayMenuItem(MenuIdentify, "Identify displays"),
                new TrayMenuItem(MenuHide, _settings!.Current.PresentationHidden ? "Show islands" : "Hide all"),
                new TrayMenuItem(MenuRefresh, "Refresh displays"),
                TrayMenuItem.Separator,
                new TrayMenuItem(MenuExit, "Exit"),
            ],
            position);
        switch (choice)
        {
            case MenuTasks:
                OpenTasks(null);
                break;
            case MenuSettings:
                ShowSettings();
                break;
            case MenuIdentify:
                Identify();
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

    private void TogglePresentation() =>
        _settings!.Update(s => s with { PresentationHidden = !s.PresentationHidden }, prompt: true);

    private void Identify()
    {
        if (_settings!.Current.PresentationHidden)
        {
            ShowSettings(); // Numbers appear only in the settings diagram while presenting.
        }
        else
        {
            _badges!.Show(SettingsWindow.Order(_topology));
        }
    }

    /// <summary>Null chooses the display the user is working on.</summary>
    private void OpenTasks(Surface? screen)
    {
        if (!_windows!.IsVisible)
        {
            return;
        }

        screen ??= ScreenChooser.ForegroundFirst(
            _topology.Screens.Where(s => DisplayPolicy.Resolve(s, _settings!.Current).Enabled),
            Find(_observer!.GetForegroundMonitor()), Find(DesktopObserver.GetPointerMonitor()));
        if (screen is null)
        {
            ShowSettings();
            return;
        }

        if (_taskWindow is null)
        {
            _taskWindow = new TaskWindow();
            _taskWindow.SettingsRequested += ShowSettings;
            _taskWindow.Closed += (_, _) => _taskWindow = null;
            _taskWindow.SetStatus(_status);
        }

        _taskWindow.Open(screen);

        SurfaceId? Find(PixelRect? monitor) => _topology.Screens.FirstOrDefault(s => s.Bounds == monitor)?.Id;
    }

    private void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_settings!);
            _settingsWindow.RefreshRequested += () => _displays!.Invalidate();
            _settingsWindow.HideRequested += TogglePresentation;
            _settingsWindow.IdentifyRequested += Identify;
            _settingsWindow.ExitRequested += () => Shutdown();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            UpdateSettingsWindow();
            _settingsWindow.Show();
        }

        _settingsWindow.Activate();
    }

    private void UpdateSettingsWindow()
    {
        string?[] notices =
        [
            _settings!.SaveFailed ? "Your latest changes could not be saved and will be lost when Island closes." : null,
            _settings.LoadNotice,
            _shortcutNotice,
            _observer!.IsComplete ? null : "Fullscreen detection is limited in this session.",
        ];
        string text = string.Join("\n", notices.Where(n => n is not null));
        _settingsWindow?.Update(_topology, text.Length == 0 ? null : text);
    }
}
