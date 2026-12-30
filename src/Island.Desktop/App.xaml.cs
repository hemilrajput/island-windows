using System.ComponentModel;
using System.Diagnostics;
using System.Media;
using System.Windows;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Alerts;
using Island.Core.Controls;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Windows.Audio;
using Island.Windows.Displays;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>Composition root. Owns startup order, shared state and shutdown.</summary>
public partial class App : Application
{
    private const int MenuTasks = 1, MenuSettings = 2, MenuIdentify = 3, MenuHide = 4, MenuRefresh = 5, MenuExit = 6;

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
    private TaskHub? _tasks;
    private IntegrationService? _integrations;
    private MediaHub? _media;
    private WindowsMedia? _windowsMedia;
    private MicrophoneHub? _microphone;
    private SensorHub? _sensors;
    private ControlsHub? _controls;
    private AlertCoordinator? _alerts;
    private DispatcherTimer? _alertTimer;
    private readonly List<TaskTransition> _held = [];
    private readonly Dictionary<ShortcutAction, Chord?> _boundShortcuts = []; // Only what Windows accepted.
#if DEBUG
    private DemoFeed? _demo;
#endif

    private readonly StartupEntry _startup = new(Environment.ProcessPath!);
    private bool _startupFailed;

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
        _tasks = new TaskHub(TimeProvider.System, Dispatcher);
        _integrations = new IntegrationService(_tasks, Dispatcher);
        _integrations.Received += () =>
            _settingsWindow?.ShowIntegrationStatus(_integrations.BuildStatus, _integrations.ClaudeStatus);
        _media = new MediaHub(TimeProvider.System);
        _windowsMedia = new WindowsMedia(_media, Dispatcher);
        _windowsMedia.ProblemChanged += UpdateSettingsWindow;
        _microphone = new MicrophoneHub(() => new Microphones(), Dispatcher);
        _sensors = new SensorHub(() => new SensorWatcher(), Dispatcher);
        _controls = new ControlsHub(
            new ControlSources(
                () => new SystemVolume(), monitor => new MonitorBrightness(monitor), () => new WindowsRadios(), () => new PowerPlans()),
            Dispatcher);
        _windows = new WindowCoordinator(new IslandFeeds(_tasks, _media, _microphone, _sensors, _controls));
        _controls.Changed += _windows.RefreshControls;
        _controls.PageRequested += OpenWindowsPage;
        _sensors.Changed += _windows.RefreshTasks;
        _media.Changed += _windows.RefreshMedia;
        _microphone.Changed += () =>
        {
            _windows.RefreshTasks();
            UpdateSettingsWindow();
        };
        _badges = new IdentifyBadges();
        _displays = new DisplayRegistry(new DisplayProbe(), Dispatcher, TimeProvider.System);
        _observer = new DesktopObserver();
        _observerThrottle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };

        _settings.Changed += ApplySettings;
        _windows.TaskWindowRequested += OpenTasks;
        _windows.SettingsRequested += surface =>
        {
            _windows.CollapseAll();
            ShowSettingsFor(surface);
        };
        _windows.TestRequested += SendTest;
        _windows.IntegrationsRequested += () =>
        {
            _windows.CollapseAll();
            ShowIntegrations();
        };
        _windows.PersonalRequested += surface => OpenTasksOnPersonal(surface, t => _windows.Explain(surface, t));
        _displays.Unreliable += () => _windows.SetReliable(false);
        _displays.Updated += () =>
        {
            Reconcile();
            _windows.SetRedacted(false);
            _windows.SetReliable(true);
            UpdateTaskWindow();
            ReleaseHeldAlerts();
        };
        _observer.Changed += _observerThrottle.Start; // Starting a running timer does not delay it.
        _observerThrottle.Tick += (_, _) =>
        {
            _observerThrottle.Stop();
            UpdateOccupied();
        };
        _alerts = new AlertCoordinator(TimeProvider.System, ReadRoutingSnapshot, () => _tasks.Snapshot);
        _alertTimer = new DispatcherTimer();
        _alertTimer.Tick += (_, _) =>
        {
            _alerts.Advance();
            ScheduleAlerts();
        };
        _alerts.Present += PresentAlert;
        _alerts.Withdraw += _windows.HideAlert;
        _alerts.Delivered += () =>
        {
            if (_settings.Current.SoundEnabled)
            {
                SystemSounds.Asterisk.Play();
            }
        };
        _windows.SurfaceLost += surface =>
        {
            _alerts.TargetLost(surface);
            ScheduleAlerts();
        };
        _tasks.Changed += _ =>
        {
            _windows.RefreshTasks();
            UpdateTaskWindow();
            DropObsoleteAlerts(); // A task can also become uncertain without an accepted report.
        };
        _tasks.Accepted += OnTaskAccepted;
        _shell.DisplaysChanged += suspicious =>
        {
            if (suspicious)
            {
                // Windows may already be mirroring, so withhold details until a scan confirms.
                _windows.SetRedacted(true);
            }

            Theme.Apply(Resources, _settings.Current.Theme);
            RescanDisplays();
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

        RescanDisplays();
#if DEBUG
        _demo = new DemoFeed(_tasks);
#endif
    }

    protected override void OnExit(ExitEventArgs e)
    {
#if DEBUG
        _demo?.Dispose();
#endif
        _windowsMedia?.Dispose();
        _microphone?.Dispose();
        _sensors?.Dispose();
        _controls?.Dispose();
        _integrations?.Dispose();
        _alertTimer?.Stop();
        _alerts?.Clear();
        _tasks?.Dispose();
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
        _integrations!.Apply(settings.Integrations with { Codex = false }); // Unverified, so never started.
        _windowsMedia!.Apply(settings.NowPlaying);
        _startupFailed = !_startup.Apply(settings.LaunchAtSignIn);
        if (settings.PresentationHidden)
        {
            _taskWindow?.Close();
            ClearAlerts();
        }

        _microphone!.Apply(settings.Microphone);
        _sensors!.Apply(settings.SensorUse);
        _controls!.Apply(settings.QuickControls);
        BindShortcuts(settings);
        Reconcile();
    }

    /// <summary>Leaves working shortcuts alone and tries refused ones again, because the other app may have closed.</summary>
    private void BindShortcuts(IslandSettings settings)
    {
        foreach (ShortcutAction action in Enum.GetValues<ShortcutAction>())
        {
            Chord? chord = action == ShortcutAction.Microphone && !settings.Microphone ? null : settings.Shortcuts[action];
            if (_boundShortcuts.TryGetValue(action, out Chord? bound) && bound == chord)
            {
                continue;
            }

            _boundShortcuts.Remove(action);
            if (_shell!.RegisterHotKey((int)action, chord))
            {
                _boundShortcuts.Add(action, chord);
            }
        }
    }

    private bool IsShortcutTaken(ShortcutAction action) => !_boundShortcuts.ContainsKey(action);

    private string? DescribeTakenShortcuts()
    {
        Chord?[] taken = [.. Enum.GetValues<ShortcutAction>().Where(IsShortcutTaken).Select(a => _settings!.Current.Shortcuts[a])];
        return taken.Length == 0 ? null
            : $"Another app already uses {string.Join<Chord?>(" and ", taken)}. Change it, or use the tray menu instead.";
    }

    private void Reconcile()
    {
        IslandSettings settings = _settings!.Current;
        _topology = DisplayPolicy.MatchProfiles(_displays!.Current, settings);
        _windows!.Apply(_topology, settings);
        UpdateOccupied();
        UpdateTaskWindow();
        UpdateSettingsWindow();
    }

    private void UpdateOccupied() =>
        _windows!.SetOccupied(FullscreenPolicy.FindOccupied(DesktopObserver.ReadWindows(), _topology.Screens));

    /// <summary>Withholds task window details at once, because a pending scan makes every display unsettled.</summary>
    private void RescanDisplays()
    {
        _displays!.Invalidate();
        UpdateTaskWindow();
    }

    private void UpdateTaskWindow()
    {
        if (_taskWindow is { } window)
        {
            PrivacyReason reason = window.NativeBounds is { } bounds && !_displays!.IsPending
                ? WindowPrivacy.Explain(bounds, _topology, _settings!.Current) : PrivacyReason.Unverified;
            SurfaceId? on = TaskWindowSurface();
            window.Refresh(
                reason, reason != PrivacyReason.None && FindPersonal(on) is not null,
                _topology.Screens.FirstOrDefault(s => s.Id == on)?.Bounds);
        }
    }

    private PrivacyLevel ResolveWindowPrivacy(PixelRect bounds) =>
        _displays!.IsPending ? PrivacyLevel.Generic : WindowPrivacy.Resolve(bounds, _topology, _settings!.Current);

    private SurfaceId? TaskWindowSurface() => _taskWindow?.NativeBounds is not { } b ? null
        : _topology.Screens.FirstOrDefault(s =>
            s.Bounds.Left <= b.Left + b.Width / 2 && b.Left + b.Width / 2 < s.Bounds.Right
            && s.Bounds.Top <= b.Top + b.Height / 2 && b.Top + b.Height / 2 < s.Bounds.Bottom)?.Id;

    private Surface? FindPersonal(SurfaceId? asking) => _displays!.IsPending || !_windows!.IsVisible
        ? null : WindowPrivacy.FindPersonal(_topology, _settings!.Current, asking);

    /// <summary>The display may have gone since it was offered, so look again and otherwise reveal nothing.</summary>
    private void OpenTasksOnPersonal(SurfaceId? asking, Action<string> explain)
    {
        if (FindPersonal(asking) is { } personal)
        {
            _windows!.CollapseAll();
            OpenTasks(personal);
        }
        else
        {
            explain("Your personal display isn’t available right now. Project details stay hidden.");
        }
    }

    private void SendTest() => _tasks!.SendTest(SourceWindow.Capture(_observer!.LastForeground));

    private void ShowIntegrations()
    {
        ShowSettings();
        _settingsWindow!.ShowIntegrations();
    }

    private void OpenWindowsPage(WindowsPage page)
    {
        _windows!.CollapseAll();
        string address = page switch
        {
            WindowsPage.Sound => "ms-settings:sound",
            WindowsPage.NightLight => "ms-settings:nightlight",
            _ => "ms-settings:quiethours",
        };
        try
        {
            using Process? process = Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch (Win32Exception) // Windows Settings is blocked by a policy. Nothing was changed.
        {
        }
    }

    private void ShowSettingsFor(SurfaceId? surface)
    {
        ShowSettings();
        if (surface is { } id)
        {
            _settingsWindow!.Select(id);
        }
    }

    private SurfaceId? FindSurface(PixelRect? monitor) =>
        monitor is null ? null : _topology.Screens.FirstOrDefault(s => s.Bounds == monitor)?.Id;

    private RoutingSnapshot ReadRoutingSnapshot() => new(
        _windows!.GetRoutingScreens(), _settings!.Current.Routing,
        FindSurface(_observer!.GetForegroundMonitor()), FindSurface(DesktopObserver.GetPointerMonitor()),
        _windows.Expanded, Suppressed: !_windows.IsVisible);

    private void DropObsoleteAlerts()
    {
        _held.RemoveAll(t => !_tasks!.Snapshot.IsCurrent(t));
        _alerts!.Revalidate();
        ScheduleAlerts();
    }

    private void OnTaskAccepted(TaskTransition transition)
    {
        DropObsoleteAlerts();
        if (!transition.Alerts)
        {
            return;
        }

        if (_displays!.IsPending)
        {
            // Never present on windows that may be about to disappear. Old alerts expire on release.
            if (_windows!.IsVisible && _held.Count < AlertCoordinator.MaximumQueued)
            {
                _held.Add(transition);
            }

            return;
        }

        _alerts!.Submit(transition, () => FindSurface(_tasks!.GetSourceMonitor(transition.Task.Key)));
        ScheduleAlerts();
    }

    private void ReleaseHeldAlerts()
    {
        TaskTransition[] held = [.. _held];
        _held.Clear();
        foreach (TaskTransition transition in held)
        {
            OnTaskAccepted(transition);
        }
    }

    private void PresentAlert(TaskTransition transition, RouteDecision route) =>
        _windows!.ShowAlert(route.Target, transition.Task, route.Inline, () =>
        {
            _alerts!.Confirm(transition.EventId);
            ScheduleAlerts();
        });

    private void ScheduleAlerts()
    {
        _alertTimer!.Stop();
        if (_alerts!.NextDeadline is { } due)
        {
            _alertTimer.Interval = due;
            _alertTimer.Start();
        }
    }

    private void ClearAlerts()
    {
        _held.Clear();
        _alerts!.Clear();
        ScheduleAlerts();
    }

    private void OnLockChanged(bool locked)
    {
        _windows!.SetLocked(locked);
        if (locked)
        {
            _taskWindow?.Close();
            ClearAlerts();
        }
    }

    private void OnHotKey(int id)
    {
        var action = (ShortcutAction)id;
        if (_settingsWindow?.Record(_settings!.Current.Shortcuts[action]) == true)
        {
            return; // Pressed as the new shortcut, not to use it.
        }

        if (action == ShortcutAction.Tasks)
        {
            OpenTasks(null);
        }
        else if (action == ShortcutAction.Presentation)
        {
            TogglePresentation();
        }
        else if (action == ShortcutAction.Microphone)
        {
            _microphone!.Toggle();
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
                RescanDisplays();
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
            FindSurface(_observer!.GetForegroundMonitor()), FindSurface(DesktopObserver.GetPointerMonitor()));
        if (screen is null)
        {
            ShowSettings();
            return;
        }

        if (_taskWindow is null)
        {
            _taskWindow = new TaskWindow(_tasks!) { ResolvePrivacy = ResolveWindowPrivacy };
            _taskWindow.Moved += UpdateTaskWindow;
            _taskWindow.SettingsRequested += () => ShowSettingsFor(TaskWindowSurface());
            _taskWindow.TestRequested += SendTest;
            _taskWindow.IntegrationsRequested += ShowIntegrations;
            _taskWindow.PersonalRequested += () =>
                OpenTasksOnPersonal(TaskWindowSurface(), t => _taskWindow?.Explain(t));
            _taskWindow.Closed += (_, _) => _taskWindow = null;
            _taskWindow.Refresh(PrivacyReason.Unverified); // Until its display is known.
        }

        _taskWindow.Open(screen);
        UpdateTaskWindow();
    }

    private void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_settings!)
            {
                IsShortcutFree = _shell!.IsHotKeyFree, IsShortcutTaken = IsShortcutTaken,
            };
            _settingsWindow.RefreshRequested += () => RescanDisplays();
            _settingsWindow.HideRequested += TogglePresentation;
            _settingsWindow.IdentifyRequested += Identify;
            _settingsWindow.TestRequested += SendTest;
            _settingsWindow.ConnectionTestRequested += async () =>
            {
                string result = await _integrations!.TestAsync();
                _settingsWindow?.ShowConnectionTest(result);
            };
            _settingsWindow.ExitRequested += () => Shutdown();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            UpdateSettingsWindow();
            _settingsWindow.Show();
        }

        _settingsWindow.Activate();
    }

    private void UpdateSettingsWindow()
    {
        _settingsWindow?.ShowIntegrationStatus(_integrations!.BuildStatus, _integrations.ClaudeStatus);
        string?[] notices =
        [
            _settings!.SaveFailed ? "Your latest changes could not be saved and will be lost when Island closes." : null,
            _settings.LoadNotice,
            DescribeTakenShortcuts(),
            _windowsMedia!.HasProblem ? "Windows did not let Island see what is playing." : null,
            _microphone!.HasProblem ? "Windows did not let Island control the microphone." : null,
            _startupFailed ? "Island could not change whether it starts when you sign in." : null,
            _integrations!.HasProblem ? "Island could not start its local receiver, so status reports are off. Do not run Island as administrator." : null,
            _observer!.IsComplete ? null : "Fullscreen detection is limited in this session.",
        ];
        string text = string.Join("\n", notices.Where(n => n is not null));
        _settingsWindow?.Update(_topology, text.Length == 0 ? null : text);
    }
}
