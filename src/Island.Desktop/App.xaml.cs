using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Threading;
using Island.Core.Capture;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Alerts;
using Island.Core.Controls;
using Island.Core.Media;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Windows.Agents;
using Island.Windows.Audio;
using Island.Windows.Pc;
using Island.Windows.Displays;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>Composition root. Owns startup order, shared state and shutdown.</summary>
public partial class App : Application
{
    private const int MenuTasks = 1, MenuSettings = 2, MenuIdentify = 3, MenuHide = 4, MenuRefresh = 5, MenuExit = 6, MenuRecord = 7;

    private SingleInstance? _instance;
    private ShellWindow? _shell;
    private SettingsService? _settings;
    private DisplayRegistry? _displays;
    private WindowCoordinator? _windows;
    private DesktopObserver? _observer;
    private DispatcherTimer? _observerThrottle;
    private DispatcherTimer? _taskbarDelay;
    private OwnTaskbars? _bars;
    private TaskbarCover? _cover;
    private TaskbarLayout _taskbar = TaskbarLayout.Unknown;
    private int _windowCount;
    private IdentifyBadges? _badges;
    private SettingsWindow? _settingsWindow;
    private TaskWindow? _taskWindow;
    private AdBlocker? _blocker;
    private WebDoor? _players, _sitesDoor; // Two, so that opening a website does not stop the music.
    private SitesHub? _sites;
    private Topology _topology = Topology.Empty;
    private TaskHub? _tasks;
    private IntegrationService? _integrations;
    private MediaHub? _media;
    private WindowsMedia? _windowsMedia;
    private MicrophoneHub? _microphone;
    private SensorHub? _sensors;
    private ControlsHub? _controls;
    private TimeHub? _time;
    private ShelfHub? _shelf;
    private ClipboardHub? _clips;
    private CalendarHub? _calendar;
    private WallpaperHub? _wallpaper;
    private PcHub? _pc;
    private CaptureHub? _capture;
    private RecordingHub? _recording;
    private LyricsHub? _lyrics;
    private WeatherHub? _weather;
    private NotesHub? _notes;
    private ClaudeHub? _claude;
    private AlertCoordinator? _alerts;
    private DispatcherTimer? _alertTimer;
    private readonly List<Alert> _held = [];
    private readonly Dictionary<ShortcutAction, Chord?> _boundShortcuts = []; // Only what Windows accepted.
#if DEBUG
    private DemoFeed? _demo;
#endif

    private readonly StartupEntry _startup = new(Environment.ProcessPath!);
    private NoticeHub? _notices;
    private Alert? _presented;
    private bool _startupFailed, _clipboardFailed;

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
        _media = new MediaHub(TimeProvider.System) { Meter = () => new OutputMeter() };
        _windowsMedia = new WindowsMedia(_media, Dispatcher);
        _windowsMedia.ProblemChanged += UpdateSettingsWindow;
        _microphone = new MicrophoneHub(() => new Microphones(), Dispatcher);
        _sensors = new SensorHub(() => new SensorWatcher(), Dispatcher);
        _controls = new ControlsHub(
            new ControlSources(
                () => new SystemVolume(), monitor => new MonitorBrightness(monitor), () => new WindowsRadios(), () => new PowerPlans(),
                () => new PowerModes()),
            Dispatcher);
        _time = new TimeHub(TimeProvider.System, Dispatcher, Protected("reminders.bin"));
        _shelf = new ShelfHub();
        _clips = new ClipboardHub(TimeProvider.System, Dispatcher, Protected("clips.bin", ClipboardHub.FileBytes));
        _calendar = new CalendarHub(TimeProvider.System, Dispatcher, Protected("calendar.bin"));
        _wallpaper = new WallpaperHub();
        _pc = new PcHub(new PcSources(() => new PcWatcher(), () => new PcSampler()), Dispatcher);
        _lyrics = new LyricsHub(TimeProvider.System);
        _notes = new NotesHub(Protected("notes.bin"));
        _weather = new WeatherHub(TimeProvider.System, Dispatcher);
        _sites = new SitesHub();
        _blocker = new AdBlocker(Path.Combine(SettingsStore.DefaultDirectory, "blocker"), TimeProvider.System);
        _players = new WebDoor(() => new PlayerWindow(() => new PlayerBrowser(PlayerFolder, _blocker)), MakeRoom, IntoCard);
        _sitesDoor = new WebDoor(
            () =>
            {
                var window = new PlayerWindow(() => new PlayerBrowser(PlayerFolder, _blocker));
                window.Offer(_sites.Sites);
                return window;
            },
            MakeRoom, IntoCard);
        _recording = new RecordingHub(
            new WindowsRecorder(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Island"),
            TimeProvider.System, Dispatcher);
        _claude = new ClaudeHub(
            () => ClaudeSettings.Find(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR")),
            Path.Combine(AppContext.BaseDirectory, "island.exe"));
        _claude.ReceiveRequested += on =>
            _settings.Update(s => s with { Integrations = s.Integrations with { ClaudeCode = on } }, prompt: true);
        _windows = new WindowCoordinator(
            new IslandFeeds(_tasks, _media, _microphone, _sensors, _controls, _time, _shelf, _clips, _calendar, _wallpaper, _pc, _recording, _lyrics, _weather, _notes, _sites));
        _sites.Changed += _windows.Refresh;
        _claude.Changed += UpdateSettingsWindow;
        _notes.Changed += _windows.Refresh;
        _weather.Changed += _windows.Refresh;
        _lyrics.Changed += _windows.Refresh;
        _recording.Changed += _windows.RefreshRecording;
        _recording.Finished += (surface, complete) => OnAlert(new NoticeAlert(
            complete ? "Recording saved" : "Recording not saved", complete, surface, TimeProvider.System.GetUtcNow()));
        _wallpaper.Changed += _windows.RefreshBackdrop;
        _capture = new CaptureHub(
            ScreenReader.Read, ClipData.TryWrite,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Island"), TimeProvider.System)
        {
            WithoutIslands = _windows.WithoutIslands,
        };
        _capture.Finished += OnCaptured;
        _notices = new NoticeHub(WindowsNotices.OpenAsync, Dispatcher);
        _notices.Arrived += n => OnAlert(new AppAlert(n, n.IsFrom(_settings.Current.NotificationsWithoutText), TimeProvider.System.GetUtcNow()));
        _notices.Changed += UpdateSettingsWindow;
        _controls.Changed += _windows.RefreshControls;
        _controls.PageRequested += OpenWindowsPage;
        _sensors.Changed += _windows.Refresh;
        _pc.Changed += _windows.Refresh;
        _media.Changed += _windows.Refresh;
        _time.Changed += _windows.Refresh;
        _calendar.Changed += _windows.Refresh;
        _calendar.Changed += UpdateSettingsWindow;
        _blocker.Changed += () =>
        {
            _players.Refit();
            _sitesDoor.Refit();
            UpdateSettingsWindow();
        };
        _shelf.Changed += _windows.Refresh;
        _clips.Changed += _windows.Refresh;
        _microphone.Changed += () =>
        {
            _windows.Refresh();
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
        _windows.CalendarRequested += () =>
        {
            _windows.CollapseAll();
            ShowSettings();
            _settingsWindow!.ShowCalendar();
        };
        _windows.SongNamesRequested += () => _settings!.Update(s => s with { SongsEverywhere = true });
        _windows.PlayerRequested += (surface, site) => (site.Kind is null ? _sitesDoor! : _players!).Open(surface, site);
        _windows.CaptureRequested += (surface, kind) =>
        {
            if (_settings.Current.Capture)
            {
                _capture.Toggle(kind, _topology, surface);
            }
        };
        _windows.RecordingRequested += ToggleRecording;
        _windows.PrivacyRequested += ShowNames;
        _displays.Unreliable += () => _windows.SetReliable(false);
        _displays.Updated += () =>
        {
            Reconcile();
            _windows.SetRedacted(false);
            _bars!.SetRedacted(false);
            _windows.SetReliable(true);
            UpdateOccupied();
            UpdateTaskWindow();
            _players!.Check(_topology);
            _sitesDoor!.Check(_topology);
            ReleaseHeldAlerts();
            _ = _wallpaper.RefreshAsync(); // Each display can have its own picture.
        };
        _taskbarDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; // The buttons move for a moment.
        _taskbarDelay.Tick += async (_, _) =>
        {
            _taskbarDelay.Stop();
            if (await TaskbarReader.ReadAsync(_settings.Current.OwnTaskbar) is { } reading)
            {
                _taskbar = reading.Layout;
                _bars!.SetReading(reading);
                _windows!.SetTaskbar(_bars.Layout(_taskbar));
            }
        };
        _bars = new OwnTaskbars(_pc!, TimeProvider.System, BarSources.Real((_cover = new TaskbarCover(Environment.ProcessPath!)).Apply));
        _bars.Changed += () =>
        {
            KeepAboveTaskbar();
            _windows!.SetTaskbar(_bars.Layout(_taskbar));
        };
        _bars.SettingsRequested += ShowSettings;
        _bars.PanelOpening += _windows.CollapseAll;
        _bars.ControlsRequested += surface =>
        {
            if (!_windows.TogglePage(surface, CardPage.Controls))
            {
                _windows.CollapseAll();
                ShellKeys.OpenQuickSettings(); // The page is turned off, or there is no card here.
            }
        };
        _observer.Activated += () =>
        {
            KeepAboveTaskbar();
            _bars!.Refresh();
            ReadTaskbarSoon();
        };
        _observer.Changed += _observerThrottle.Start; // Starting a running timer does not delay it.
        _observerThrottle.Tick += (_, _) =>
        {
            _observerThrottle.Stop();
            if (UpdateOccupied())
            {
                UpdateTaskWindow();
            }
        };
        _alerts = new AlertCoordinator(TimeProvider.System, ReadRoutingSnapshot, IsCurrent);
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
            if (_settings.Current.SoundEnabled && _presented is not AppAlert) // Windows already played that one's own.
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
            _windows.Refresh();
            UpdateTaskWindow();
            DropObsoleteAlerts(); // A task can also become uncertain without an accepted report.
        };
        _tasks.Accepted += t => OnAlert(new TaskAlert(t));
        _time.Changed += DropObsoleteAlerts; // Dismissing a reminder also ends its banner.
        _time.Announced += r => OnAlert(new DueAlert(r, _time.Now));
        _shell.DisplaysChanged += suspicious =>
        {
            if (suspicious)
            {
                // Windows may already be mirroring, so withhold details until a scan confirms.
                _windows.SetRedacted(true);
                _bars!.SetRedacted(true);
                ConcealWeb();
            }

            _capture.Close(); // Its still pictures no longer match the displays.
            Theme.Apply(Resources, _settings.Current.Theme);
            RescanDisplays();
        };
        _shell.WallpaperChanged += () => _ = _wallpaper.RefreshAsync();
        _shell.LockChanged += OnLockChanged;
        _shell.Copied += _clips.OnCopied;
        _shell.ClockChanged += () =>
        {
            TimeZoneInfo.ClearCachedData();
            _time.Refresh();
            _clips.Refresh();
            _ = _calendar.RefreshAsync();
        };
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
        _lyrics?.Dispose();
        _weather?.Dispose();
        _blocker?.Dispose();
        _microphone?.Dispose();
        _sensors?.Dispose();
        _pc?.Dispose();
        _notices?.Dispose();
        _controls?.Dispose();
        _time?.Dispose();
        _clips?.Dispose();
        _calendar?.Dispose();
        _integrations?.Dispose();
        _alertTimer?.Stop();
        _alerts?.Clear();
        _tasks?.Dispose();
        _observerThrottle?.Stop();
        _taskbarDelay?.Stop();
        _bars?.Dispose();
        _cover?.Dispose();
        _observer?.Dispose();
        _displays?.Dispose();
        _badges?.Dispose();
        _capture?.Dispose();
        _recording?.Dispose(); // Waits until the file is complete.
        _windows?.Dispose();
        _taskWindow?.Close();
        _players?.End();
        _sitesDoor?.End();
        _settingsWindow?.Close();
        _shell?.Dispose();
        _settings?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Readable by this Windows account only.</summary>
    private static ProtectedFile Protected(string name, int maximumBytes = 1024 * 1024) =>
        new(Path.Combine(SettingsStore.DefaultDirectory, name), maximumBytes);

    private void ApplySettings()
    {
        IslandSettings settings = _settings!.Current;
        Theme.Apply(Resources, settings.Theme);
        _integrations!.Apply(settings.Integrations with { Codex = false }); // Unverified, so never started.
        _claude!.Apply(settings.Integrations.ClaudeCode);
        _windowsMedia!.Apply(settings.NowPlaying);
        _startupFailed = !_startup.Apply(settings.LaunchAtSignIn);
        if (settings.PresentationHidden)
        {
            _taskWindow?.Close();
            ConcealWeb();
            ClearAlerts();
        }

        _weather!.Apply(settings.Home ? settings.Weather : null);
        _lyrics!.Apply(settings.Lyrics && settings.NowPlaying);
        _media!.OfferPlayers(settings.MusicPlayer);
        _media.NameEverywhere(settings.SongsEverywhere);
        if (!settings.MusicPlayer)
        {
            _players!.End();
        }

        _blocker!.Apply(settings.BlockAds);
        _sites!.Apply(settings.Sites);
        _sitesDoor!.Offer(_sites.Sites);
        if (_sites.Sites.Count == 0)
        {
            _sitesDoor.End();
        }

        _microphone!.Apply(settings.Microphone);
        _sensors!.Apply(settings.SensorUse);
        _notices!.Apply(settings.Notifications);
        _pc!.Apply(
            settings.Home && (settings.Shape != IslandShape.TaskStrip || settings.DesktopWidget != WidgetCorner.None), // The strip only counts tasks.
            settings.GameStrip != WidgetCorner.None);
        _controls!.Apply(settings.QuickControls);
        _time!.Apply(settings.Reminders);
        if (!settings.Notes)
        {
            _windows?.StopWriting(); // Before the notes are switched off, so the last words are saved.
        }

        _notes!.Apply(settings.Notes);
        _shelf!.Apply(settings.Shelf);
        _clips!.Apply(settings.ClipboardHistory);
        _clipboardFailed = !_shell!.WatchClipboard(settings.ClipboardHistory);
        _ = _calendar!.ApplyAsync(settings.Calendar);
        _ = _wallpaper!.ApplyAsync(settings.Surface == IslandSurface.Frosted);
        if (!settings.Capture)
        {
            _capture!.Close();
            _recording!.Stop();
        }

        BindShortcuts(settings);
        Reconcile();
    }

    /// <summary>Leaves working shortcuts alone and tries refused ones again, because the other app may have closed.</summary>
    private void BindShortcuts(IslandSettings settings)
    {
        foreach (ShortcutAction action in Enum.GetValues<ShortcutAction>())
        {
            Chord? chord = settings.Uses(action) ? settings.Shortcuts[action] : null;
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
        _bars!.Apply(_topology, settings);
        _recording!.Keep(_topology);
        _players!.SetBlack(settings.Surface == IslandSurface.Black);
        _sitesDoor!.SetBlack(settings.Surface == IslandSurface.Black);
        UpdateOccupied();
        ReadTaskbarSoon();
        UpdateTaskWindow();
        UpdateSettingsWindow();
    }

    /// <summary>An app that opens or closes moves the buttons. Nobody asks while no island lies there.</summary>
    private void ReadTaskbarSoon()
    {
        if (_settings!.Current is { Shape: IslandShape.Taskbar } or { OwnTaskbar: true })
        {
            _taskbarDelay!.Stop();
            _taskbarDelay.Start();
        }
    }

    private void KeepAboveTaskbar()
    {
        if (_bars!.Handles is { Count: > 0 } own)
        {
            _bars.KeepAbove(OverlayWindow.FindTaskbars());
            _windows!.KeepAboveTaskbar(own);
        }
        else
        {
            _windows!.KeepAboveTaskbar([]);
        }
    }

    private bool UpdateOccupied()
    {
        IReadOnlyList<DesktopWindow> windows = DesktopObserver.ReadWindows();
        if (_windowCount != windows.Count)
        {
            _windowCount = windows.Count;
            ReadTaskbarSoon();
        }

        KeepAboveTaskbar();
        _bars!.Refresh();
        _windows!.Widgets.SetOthers(windows);
        _windows.Strips.KeepOnTop();
        IReadOnlySet<SurfaceId> occupied = FullscreenPolicy.FindOccupied(windows, _topology.Screens);
        _bars.SetVisible(_windows.IsVisible, occupied);
        return _windows.SetOccupied(occupied);
    }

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
            int number = _displays!.IsPending ? 0 : SettingsWindow.Order(_topology).ToList().FindIndex(s => s.Id == on) + 1;
            window.Refresh(
                reason, reason != PrivacyReason.None && FindPersonal(on) is not null,
                _topology.Screens.FirstOrDefault(s => s.Id == on)?.Bounds, number);
        }
    }

    private PrivacyLevel ResolveWindowPrivacy(PixelRect bounds) =>
        _displays!.IsPending ? PrivacyLevel.Generic : WindowPrivacy.Resolve(bounds, _topology, _settings!.Current);

    private SurfaceId? TaskWindowSurface() => _taskWindow?.NativeBounds is not { } b ? null
        : _topology.Screens.FirstOrDefault(s =>
            s.Bounds.Left <= b.Left + b.Width / 2 && b.Left + b.Width / 2 < s.Bounds.Right
            && s.Bounds.Top <= b.Top + b.Height / 2 && b.Top + b.Height / 2 < s.Bounds.Bottom)?.Id;

    private Surface? FindPersonal(SurfaceId? asking) => _displays!.IsPending || !_windows!.IsVisible
        ? null : _windows.FindPersonal(asking);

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

    /// <summary>The click on the lock is the decision. Where one click must not decide, Settings explain why.</summary>
    private void ShowNames(Surface screen)
    {
        int number = SettingsWindow.Order(_topology).ToList().FindIndex(s => s.Id == screen.Id) + 1;
        Surface? current = _displays!.IsPending ? null : _topology.Screens.FirstOrDefault(s => s.Id == screen.Id);
        if (current is not null
            && SettingsEditor.ShowNames(_settings!.Current, current, new ProfileId(Guid.NewGuid()), $"Display {number}") is { } next)
        {
            _settings.Update(_ => next, prompt: true);
        }
        else
        {
            _windows!.CollapseAll();
            ShowSettingsFor(screen.Id);
        }
    }

    private void OpenWindowsPage(WindowsPage page)
    {
        _windows!.CollapseAll();
        if (page == WindowsPage.Panel)
        {
            ShellKeys.OpenQuickSettings();
            return;
        }

        string address = page switch
        {
            WindowsPage.Sound => "ms-settings:sound",
            WindowsPage.NightLight => "ms-settings:nightlight",
            WindowsPage.Networks => "ms-availablenetworks:",
            WindowsPage.Bluetooth => "ms-settings:bluetooth",
            WindowsPage.FlightMode => "ms-settings:network-airplanemode",
            WindowsPage.Accessibility => "ms-settings:easeofaccess",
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
        _held.RemoveAll(a => !IsCurrent(a));
        _alerts!.Revalidate();
        ScheduleAlerts();
    }

    private bool IsCurrent(Alert alert) => alert switch
    {
        TaskAlert task => _tasks!.Snapshot.IsCurrent(task.Transition),
        DueAlert due => _time!.IsDue(due.Reminder),
        NoticeAlert => true,
        AppAlert => _notices!.IsEnabled,
        _ => false,
    };

    private void OnAlert(Alert alert)
    {
        DropObsoleteAlerts();
        if (!alert.Interrupts)
        {
            return;
        }

        if (_displays!.IsPending)
        {
            // Never present on windows that may be about to disappear. Old alerts expire on release.
            if (_windows!.IsVisible && _held.Count < AlertCoordinator.MaximumQueued)
            {
                _held.Add(alert);
            }

            return;
        }

        _alerts!.Submit(alert, () => alert switch
        {
            TaskAlert task => FindSurface(_tasks!.GetSourceMonitor(task.Transition.Task.Key)),
            NoticeAlert notice => notice.Surface,
            _ => null,
        });
        ScheduleAlerts();
    }

    private void ReleaseHeldAlerts()
    {
        Alert[] held = [.. _held];
        _held.Clear();
        foreach (Alert alert in held)
        {
            OnAlert(alert);
        }
    }

    private void PresentAlert(Alert alert, RouteDecision route) =>
        _windows!.ShowAlert(route.Target, alert, route.Inline, () =>
        {
            _presented = alert;
            _alerts!.Confirm(alert.EventId);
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
        UpdateOccupied();
        if (locked)
        {
            _capture!.Close();
            _recording!.Stop();
            _taskWindow?.Close();
            ConcealWeb();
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
            OpenCard();
        }
        else if (action == ShortcutAction.Presentation)
        {
            TogglePresentation();
        }
        else if (action == ShortcutAction.Microphone)
        {
            _microphone!.Toggle();
        }
        else if (action == ShortcutAction.Record)
        {
            RecordPointed();
        }
        else if (action == ShortcutAction.GameStrip)
        {
            _windows!.Strips.Toggle();
        }
        else if (_settings!.Current.Capture)
        {
            CaptureKind kind = action == ShortcutAction.Screenshot ? CaptureKind.Picture : CaptureKind.Color;
            _capture!.Toggle(kind, _topology, FindSurface(DesktopObserver.GetPointerMonitor()));
        }
    }

    /// <summary>Stopping always works. Starting needs the setting.</summary>
    private void ToggleRecording(Surface surface)
    {
        if (_recording!.Status.IsActive || (_settings!.Current.Capture && !_displays!.IsPending))
        {
            _recording.Toggle(surface);
        }
    }

    private void RecordPointed()
    {
        SurfaceId? pointed = FindSurface(DesktopObserver.GetPointerMonitor());
        if ((_topology.Screens.FirstOrDefault(s => s.Id == pointed) ?? _topology.Screens.FirstOrDefault(s => s.Primary)) is { } surface)
        {
            ToggleRecording(surface);
        }
        else
        {
            _recording!.Stop();
        }
    }

    private void OnCaptured(CaptureResult result) => OnAlert(new NoticeAlert(
        result.Kind == CaptureKind.Picture ? result.Succeeded ? "Screenshot saved" : "Screenshot not saved"
            : result.Succeeded ? $"Copied {result.Color}" : "Colour not copied",
        result.Succeeded, result.Surface, TimeProvider.System.GetUtcNow()));

    private void ShowMenu(nint position)
    {
        bool recording = _recording!.Status.IsActive;
        TrayMenuItem[] record = recording || _settings!.Current.Capture
            ? [new TrayMenuItem(MenuRecord, recording ? "Stop recording" : "Record this display")] : [];
        int choice = _shell!.ShowMenu(
            [
                new TrayMenuItem(MenuTasks, "Open island"),
                .. record,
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
                OpenCard();
                break;
            case MenuRecord:
                RecordPointed();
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

    /// <summary>
    /// Opens the card for the keyboard on the display the user is working on, or closes it again. Where there is no card,
    /// the Tasks window takes its place.
    /// </summary>
    private void OpenCard()
    {
        if (!_windows!.IsVisible)
        {
            return;
        }

        Surface? screen = ScreenChooser.ForegroundFirst(
            _topology.Screens.Where(s => DisplayPolicy.Resolve(s, _settings!.Current).Enabled),
            FindSurface(_observer!.GetForegroundMonitor()), FindSurface(DesktopObserver.GetPointerMonitor()));
        if (screen is null)
        {
            ShowSettings();
        }
        else if (!_windows.ToggleForKeyboard(screen.Id))
        {
            OpenTasks(screen);
        }
    }

    private void OpenTasks(Surface screen)
    {
        if (!_windows!.IsVisible)
        {
            return;
        }

        if (_taskWindow is null)
        {
            _taskWindow = new TaskWindow(_tasks!) { ResolvePrivacy = ResolveWindowPrivacy };
            Theme.FollowTitleBar(_taskWindow);
            _taskWindow.Moved += UpdateTaskWindow;
            _taskWindow.SettingsRequested += () => ShowSettingsFor(TaskWindowSurface());
            _taskWindow.TestRequested += SendTest;
            _taskWindow.IntegrationsRequested += ShowIntegrations;
            _taskWindow.PersonalRequested += () =>
                OpenTasksOnPersonal(TaskWindowSurface(), t => _taskWindow?.Explain(t));
            _taskWindow.Closed += (_, _) => _taskWindow = null;
            _taskWindow.Refresh(PrivacyReason.Unverified); // Until its display is known.
        }

        bool allowDetails = !_displays!.IsPending
            && DisplayPolicy.Resolve(screen, _settings!.Current).Privacy == PrivacyLevel.Details;
        _taskWindow.Open(screen, allowDetails);
        UpdateTaskWindow();
    }

    /// <summary>Where a website goes, or null while this display may not show it. Music only shows what someone listens to.</summary>
    private PixelRect? MakeRoom(Surface screen, PlayerSite site)
    {
        EffectiveDisplay display = DisplayPolicy.Resolve(screen, _settings!.Current);
        bool allowed = site.Kind is null ? display.Reason == PrivacyReason.None && _sites!.Sites.Contains(site)
            : display.Reason != PrivacyReason.Mirrored && _settings.Current.MusicPlayer;
        return allowed && _windows!.IsVisible && !_displays!.IsPending
            ? display.Beside(screen.Work, screen.Dpi, site.Width, site.Height) : null;
    }

    private bool IntoCard(Surface screen, PlayerWindow window, PlayerSite site) => _windows!.OpenSite(screen.Id, window, site);

    private void ConcealWeb()
    {
        _players?.Conceal();
        _sitesDoor?.Conceal();
    }

    private static string PlayerFolder => Path.Combine(SettingsStore.DefaultDirectory, "player");

    /// <summary>The engine lets go of its files a moment after it ends.</summary>
    private async Task<bool> ForgetPlayerAsync()
    {
        _players!.End();
        _sitesDoor!.End();
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                await Task.Run(() =>
                {
                    if (Directory.Exists(PlayerFolder))
                    {
                        Directory.Delete(PlayerFolder, true);
                    }
                });
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(500);
            }
        }

        return false;
    }

    private void ShowSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_settings!)
            {
                AreNoticesRefused = () => _notices!.IsRefused,
                IsShortcutFree = _shell!.IsHotKeyFree, IsShortcutTaken = IsShortcutTaken, SaveCalendarLink = _calendar!.SetLinkAsync, FindPlaces = _weather!.SearchAsync,
                ForgetPlayer = ForgetPlayerAsync,
            };
            Theme.FollowTitleBar(_settingsWindow);
            _settingsWindow.RefreshRequested += () => RescanDisplays();
            _settingsWindow.HideRequested += TogglePresentation;
            _settingsWindow.IdentifyRequested += Identify;
            _settingsWindow.TestRequested += SendTest;
            _settingsWindow.ClearClipsRequested += _clips!.Clear;
            _settingsWindow.ClaudeRequested += on =>
            {
                if (on)
                {
                    _claude!.Connect();
                }
                else
                {
                    _claude!.Disconnect();
                }
            };
            _claude!.Look();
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
        _settingsWindow?.ShowClaude(_claude!);
        _settingsWindow?.ShowStorage(_time!.HasProblem, _clips!.HasProblem);
        _settingsWindow?.ShowBlocker(_blocker!.Describe());
        _settingsWindow?.ShowCalendar(_calendar!.State, _calendar.Server, _calendar.HasProblem, _calendar.Skipped);
        string?[] notices =
        [
            _settings!.SaveFailed ? "Your latest changes could not be saved and will be lost when Island closes." : null,
            _settings.LoadNotice,
            DescribeTakenShortcuts(),
            _windowsMedia!.HasProblem ? "Windows did not let Island see what is playing." : null,
            _microphone!.HasProblem ? "Windows did not let Island control the microphone." : null,
            _clipboardFailed ? "Windows did not let Island see what is copied." : null,
            _startupFailed ? "Island could not change whether it starts when you sign in." : null,
            _integrations!.HasProblem ? "Island could not start its local receiver, so status reports are off. Do not run Island as administrator." : null,
            _observer!.IsComplete ? null : "Fullscreen detection is limited in this session.",
        ];
        string text = string.Join("\n", notices.Where(n => n is not null));
        _settingsWindow?.Update(_topology, text.Length == 0 ? null : text);
    }
}
