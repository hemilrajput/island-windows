using Island.Core.Media;
using Island.Core.Presentation;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;
using Island.Core.Time;
using Island.Core.Weather;

namespace Island.Desktop;

/// <summary>Edits settings and shows anonymous display details. Never shows device identifiers.</summary>
internal partial class SettingsWindow : Window
{
    /// <summary>Below this width the sections need the whole window.</summary>
    private const double NarrowPage = 700;

    private const double TallestDiagram = 150, LowestDiagram = 64;

    /// <summary>In the order of the choices. The file allows any value in between.</summary>
    private static readonly int[] Corners = [IslandSettings.RoundestCorner, 10, 0];

    private static readonly (int Open, int Close)[] Hovers =
        [(120, 200), (IslandSettings.Default.HoverOpenMs, IslandSettings.Default.HoverCloseMs), (600, 700)];

    private readonly SettingsService _service;
    private readonly DispatcherTimer _undoTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private Topology _topology = Topology.Empty;
    private SurfaceId? _selected;
    private IslandSettings? _undo;
    private bool _loading;
    private bool _following; // The list is catching up with the page, not leading it.

    public SettingsWindow(SettingsService service)
    {
        _service = service;
        _loading = true;
        InitializeComponent();
        Version.Text = $"Island {typeof(App).Assembly.GetName().Version!.ToString(3)}";
        Follow(0);
        _loading = false;
        string command = System.IO.Path.Combine(AppContext.BaseDirectory, "island.exe");
        if (System.IO.File.Exists(command)) // An installed copy has its command beside it, not on the PATH.
        {
            string script = System.IO.Path.Combine(AppContext.BaseDirectory, "island-run.ps1");
            BuildCommand.Text = $"& \"{script}\" -Project web -Activity build npm run build";
        }

        TasksShortcut.Choose = chord => ChooseShortcut(ShortcutAction.Tasks, chord);
        PresentationShortcut.Choose = chord => ChooseShortcut(ShortcutAction.Presentation, chord);
        MicrophoneShortcut.Choose = chord => ChooseShortcut(ShortcutAction.Microphone, chord);
        ScreenshotShortcut.Choose = chord => ChooseShortcut(ShortcutAction.Screenshot, chord);
        ColorShortcut.Choose = chord => ChooseShortcut(ShortcutAction.ColorPicker, chord);
        RecordShortcut.Choose = chord => ChooseShortcut(ShortcutAction.Record, chord);
        StripShortcut.Choose = chord => ChooseShortcut(ShortcutAction.GameStrip, chord);
        _undoTimer.Tick += (_, _) => EndUndo();
        Closed += (_, _) => _undoTimer.Stop();
    }

    public event Action? RefreshRequested;

    public event Action? HideRequested;

    public event Action? ExitRequested;

    public event Action? IdentifyRequested;

    public event Action? TestRequested;

    /// <summary>Forgets every copied item that is not pinned.</summary>
    public event Action? ClearClipsRequested;

    /// <summary>Stops the player and deletes what its websites stored. False when something is left.</summary>
    public Func<Task<bool>> ForgetPlayer { get; init; } = () => Task.FromResult(true);

    /// <summary>Asks whether the local receiver answers.</summary>
    public event Action? ConnectionTestRequested;

    /// <summary>Whether no app, including this one, has registered a shortcut.</summary>
    public Func<Chord, bool> IsShortcutFree { get; init; } = _ => true;

    /// <summary>Whether Windows keeps notifications from Island.</summary>
    public Func<bool> AreNoticesRefused { get; init; } = () => false;

    /// <summary>Whether Windows refused the shortcut chosen for an action.</summary>
    public Func<ShortcutAction, bool> IsShortcutTaken { get; init; } = _ => false;

    /// <summary>Asks the weather service for cities with a name. Null when it did not answer.</summary>
    public Func<string, Task<IReadOnlyList<FoundPlace>?>> FindPlaces { get; init; } = _ => Task.FromResult<IReadOnlyList<FoundPlace>?>([]);

    /// <summary>Takes a new calendar link, or an empty text to remove it. False when it is not a secure link.</summary>
    public Func<string, Task<bool>> SaveCalendarLink { get; init; } = _ => Task.FromResult(false);

    private Surface? Selected => _topology.Screens.FirstOrDefault(s => s.Id == _selected);

    private DisplayProfile? SelectedProfile =>
        _service.Current.Profiles.FirstOrDefault(p => p.Id == Selected?.Profile);

    /// <summary>Left to right, top to bottom. The same order numbers the identify badges.</summary>
    public static IReadOnlyList<Surface> Order(Topology topology) =>
        [.. topology.Screens.OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).ThenBy(s => s.Id.Value)];

    public void Select(SurfaceId surface)
    {
        _selected = surface;
        Update(_topology, Notice.Text.Length == 0 ? null : Notice.Text);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => DisplayPanel.BringIntoView());
    }

    public void Update(Topology topology, string? notice)
    {
        _topology = topology;
        if (Selected is null)
        {
            _selected = topology.Screens.FirstOrDefault(s => s.Primary)?.Id;
        }

        _loading = true;
        try
        {
            IslandSettings settings = _service.Current;
            Notice.Text = notice ?? string.Empty;
            NoticeBox.Visibility = notice is null ? Visibility.Collapsed : Visibility.Visible;
            RetryButton.Visibility = _service.SaveFailed ? Visibility.Visible : Visibility.Collapsed;
            HideButton.Content = settings.PresentationHidden ? "S_how islands" : "_Hide all islands";
            Mode.SelectedIndex = (int)settings.DisplayMode;
            ThemeChoice.SelectedIndex = (int)settings.Theme;
            ShapeChoice.SelectedIndex = (int)settings.Shape;
            Routing.SelectedIndex = (int)settings.Routing;
            Sound.IsChecked = settings.SoundEnabled;
            NoticesBox.IsChecked = settings.Notifications;
            NoticesNote.Text = settings.Notifications && AreNoticesRefused()
                ? "Windows does not let Island see them. Allow it in Windows Settings under Privacy & security, Notifications."
                : "Who it is from, and what it says where names may be shown. Nothing is kept. Windows still shows its own.";
            QuietPanel.Visibility = settings.Notifications ? Visibility.Visible : Visibility.Collapsed;
            if (!QuietBox.IsKeyboardFocused)
            {
                QuietBox.Text = string.Join(", ", settings.NotificationsWithoutText);
            }

            Startup.IsChecked = settings.LaunchAtSignIn;
            NowPlaying.IsChecked = settings.NowPlaying;
            MusicPlayerBox.IsChecked = settings.MusicPlayer;
            BlockAdsBox.IsChecked = settings.BlockAds;
            TurnsBox.IsChecked = settings.TakeTurns;
            LyricsBox.IsChecked = settings.Lyrics;
            SongsBox.IsChecked = settings.SongsEverywhere;
            MicrophoneBox.IsChecked = settings.Microphone;
            SensorBox.IsChecked = settings.SensorUse;
            QuickControlsBox.IsChecked = settings.QuickControls;
            HomeBox.IsChecked = settings.Home;
            WidgetChoice.SelectedIndex = (int)settings.DesktopWidget;
            WidgetChoice.IsEnabled = settings.Home;
            StripChoice.SelectedIndex = (int)settings.GameStrip;
            CaptureBox.IsChecked = settings.Capture;
            RemindersBox.IsChecked = settings.Reminders;
            CalendarBox.IsChecked = settings.Calendar;
            CalendarPanel.Visibility = settings.Calendar ? Visibility.Visible : Visibility.Collapsed;
            ShowClocks(settings.WorldClocks);
            ShowSites(settings.Sites);
            WeatherStatus.Text = settings.Weather is { } place ? $"Weather for {place.Name}" : "Off. Search for a city to turn it on.";
            RemoveWeather.Visibility = settings.Weather is null ? Visibility.Collapsed : Visibility.Visible;
            NotesBox.IsChecked = settings.Notes;
            ShelfBox.IsChecked = settings.Shelf;
            ClipsBox.IsChecked = settings.ClipboardHistory;
            ClearClips.IsEnabled = settings.ClipboardHistory;
            SurfaceChoice.SelectedIndex = (int)settings.Surface;
            CornerChoice.SelectedIndex = Array.IndexOf(Corners, settings.CornerRadiusDip); // Nothing for a value written by hand.
            HoverChoice.SelectedIndex = Array.IndexOf(Hovers, (settings.HoverOpenMs, settings.HoverCloseMs));
            ShortcutAction[] actions = Enum.GetValues<ShortcutAction>();
            foreach (ShortcutAction action in actions)
            {
                BoxFor(action).Show(settings.Shortcuts[action], IsShortcutTaken(action));
            }

            ShortcutButton.Visibility = actions.Any(IsShortcutTaken) ? Visibility.Visible : Visibility.Collapsed;
            BuildCli.IsChecked = settings.Integrations.BuildCli;
            ShowDisplay(settings);
        }
        finally
        {
            _loading = false;
        }

        DrawDiagram();
    }

    /// <summary>Gives a shortcut Island owns to the box that is recording. False means nothing is recording.</summary>
    public bool Record(Chord? chord)
    {
        ShortcutBox? box = Enum.GetValues<ShortcutAction>().Select(BoxFor).FirstOrDefault(b => b.IsRecording);
        if (box is null || chord is null)
        {
            return false;
        }

        box.Submit(chord);
        return true;
    }

    /// <summary>Kept apart from Update so frequent reports do not reset what the user is editing.</summary>
    public void ShowIntegrationStatus(string build, string claude)
    {
        BuildStatus.Text = build;
        ClaudeStatus.Text = claude;
    }

    public void ShowConnectionTest(string text) => ConnectionResult.Text = text;

    /// <summary>Whether the last change to the reminders or the pinned items could not be saved.</summary>
    public void ShowStorage(bool remindersFailed, bool clipsFailed)
    {
        RemindersProblem.Text = remindersFailed ? "Island couldn't save your reminders, so they will be gone after a restart." : string.Empty;
        ClipsProblem.Text = clipsFailed ? "Island couldn't save your pinned items, so they will be gone after a restart." : string.Empty;
    }

    /// <summary>The link itself never comes back here. The name of its server is enough to recognise it.</summary>
    public void ShowCalendar(CalendarState state, string? server, bool failed, int skipped)
    {
        CalendarStatus.Text = CalendarText.InSettings(state, server);
        RemoveCalendar.Visibility = server is null ? Visibility.Collapsed : Visibility.Visible;
        SaveCalendar.Content = server is null ? "Save link" : "Replace link";
        CalendarProblem.Text = failed ? "Island couldn't store the link, so it will be gone after a restart." : string.Empty;
        CalendarSkipped.Text = skipped == 0 ? string.Empty
            : $"{(skipped == 1 ? "1 event is" : $"{skipped} events are")} left out, because Island doesn't understand how {(skipped == 1 ? "it repeats" : "they repeat")}.";
    }

    /// <summary>Scrolls to the integrations and puts the keyboard on the first one.</summary>
    public void ShowIntegrations() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        IntegrationsPanel.BringIntoView();
        BuildCli.Focus();
    });

    private void ShowDisplay(IslandSettings settings)
    {
        Surface? screen = Selected;
        DisplayProfile? profile = SelectedProfile;
        bool canSave = _topology.Complete && screen is { IsClone: false, Identity: not null };
        UnsavedPanel.Visibility = profile is null && canSave ? Visibility.Visible : Visibility.Collapsed;
        ProfilePanel.Visibility = profile is null ? Visibility.Collapsed : Visibility.Visible;
        if (screen is null)
        {
            DisplayTitle.Text = "No display found";
            DisplayInfo.Text = "Try Refresh displays.";
            return;
        }

        int number = Order(_topology).ToList().FindIndex(s => s.Id == screen.Id) + 1;
        DisplayTitle.Text = $"Display {number}{(profile is null ? "" : $": {profile.Label}")}";
        PrivacyReason reason = DisplayPolicy.Resolve(screen, settings).Reason;
        DisplayInfo.Text =
            $"{screen.Bounds.Width} x {screen.Bounds.Height} at {screen.Dpi * 100 / 96}%{(screen.Primary ? ", primary" : "")}. "
            + $"{PrivacyText.Message(reason)} {PrivacyText.NextStep(reason)}".Trim();

        DisplayProfile[] unused =
            [.. settings.Profiles.Where(p => !_topology.Screens.Any(s => s.Profile == p.Id))];
        AssignPanel.Visibility = unused.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        SavedProfiles.ItemsSource = unused;
        SavedProfiles.SelectedIndex = unused.Length > 0 ? 0 : -1;
        if (profile is null)
        {
            return;
        }

        EffectiveDisplay display = DisplayPolicy.Resolve(screen, settings);
        EnabledBox.IsChecked = profile.Enabled;
        Privacy.IsEnabled = screen.IdentityConfirmed;
        Privacy.SelectedIndex = (int)display.Privacy;
        Fullscreen.SelectedIndex = (int)display.Fullscreen;
        Anchor.SelectedIndex = (int)display.Compact.Anchor;
        Gap.Value = display.Compact.TopGap.Value;
        Offset.Value = display.Compact.OffsetX.Value;
        IslandWidth.Value = display.Compact.Width.Value;
        Gap.IsEnabled = !display.Compact.Attached;
        GapNote.Text = display.Compact.Attached ? "No gap while the island is attached to the edge." : string.Empty;
        string gapName = display.Compact.OnSide ? "Gap from the side" : "Gap from the top";
        string offsetName = display.Compact.OnSide ? "Move up or down" : "Move left or right";
        GapLabel.Content = $"{gapName}: {display.Compact.TopGap.Value}";
        OffsetLabel.Content = $"{offsetName}: {display.Compact.OffsetX.Value}";
        WidthLabel.Content = $"Width: {display.Compact.Width.Value}";
        AutomationProperties.SetName(Gap, gapName);
        AutomationProperties.SetName(Offset, offsetName);
        AutomationProperties.SetName(IslandWidth, "Width");
    }

    private void DrawDiagram()
    {
        IReadOnlyList<Surface> screens = Order(_topology);
        FitDiagram(screens);
        IReadOnlyList<DiagramRect> rects = Arrangement.Fit(screens, Diagram.ActualWidth, Diagram.Height);
        bool hadFocus = Diagram.IsKeyboardFocusWithin;
        Diagram.Children.Clear();
        for (int i = 0; i < rects.Count; i++)
        {
            Surface screen = screens[i];
            var button = new ToggleButton
            {
                Content = $"{i + 1}{(screen.Primary ? " (primary)" : "")}",
                IsChecked = screen.Id == _selected,
                Width = Math.Max(1, rects[i].Width - 4), Height = Math.Max(1, rects[i].Height - 4),
            };
            button.SetResourceReference(StyleProperty, "Island.Monitor");
            AutomationProperties.SetName(button, $"Display {i + 1}{(screen.Primary ? ", primary" : "")}");
            // Assistive technology toggles without raising Click, so follow the checked state instead.
            button.Unchecked += (_, _) => button.IsChecked = true;
            button.Checked += (_, _) =>
            {
                _selected = screen.Id;
                Update(_topology, Notice.Text.Length == 0 ? null : Notice.Text);
            };
            Canvas.SetLeft(button, rects[i].X + 2);
            Canvas.SetTop(button, rects[i].Y + 2);
            Diagram.Children.Add(button);
            if (hadFocus && screen.Id == _selected)
            {
                button.Focus();
            }
        }
    }

    private void OnPageSize(object sender, SizeChangedEventArgs e) =>
        Nav.Visibility = e.NewSize.Width < NarrowPage ? Visibility.Collapsed : Visibility.Visible;

    private void OnNav(object sender, SelectionChangedEventArgs e)
    {
        if (!_following && Nav.SelectedIndex >= 0)
        {
            Scroll.ScrollToVerticalOffset(TopOf(Nav.SelectedIndex));
            Scroll.UpdateLayout(); // Raises the change now, while the choice still stands.
        }
    }

    /// <summary>Marks the section at the top. At the end of the page a later section can be the chosen one.</summary>
    private void OnScroll(object sender, ScrollChangedEventArgs e)
    {
        int chosen = Nav.SelectedIndex, first = 0;
        for (int i = 1; i < Sections.Children.Count && TopOf(i) <= Scroll.VerticalOffset + 1; i++)
        {
            first = i;
        }

        bool end = Scroll.VerticalOffset >= Scroll.ScrollableHeight - 1;
        if (!end || chosen < first || TopOf(chosen) >= Scroll.VerticalOffset + Scroll.ViewportHeight)
        {
            Follow(first);
        }
    }

    private void Follow(int section)
    {
        _following = true;
        Nav.SelectedIndex = section;
        _following = false;
    }

    private double TopOf(int section) => Sections.Children[section].TranslatePoint(default, Sections).Y;

    private void OnDiagramSize(object sender, SizeChangedEventArgs e) => DrawDiagram();

    /// <summary>In a narrow window the width decides the scale, so the height follows and leaves no empty band.</summary>
    private void FitDiagram(IReadOnlyList<Surface> screens)
    {
        IReadOnlyList<DiagramRect> rects = Arrangement.Fit(screens, Diagram.ActualWidth, TallestDiagram);
        if (rects.Count > 0)
        {
            Diagram.Height = Math.Clamp(Math.Ceiling(rects.Max(r => r.Y + r.Height) - rects.Min(r => r.Y)), LowestDiagram, TallestDiagram);
        }
    }

    private void OnGlobal(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading)
        {
            var mode = (DisplayMode)Mode.SelectedIndex;
            var theme = (IslandTheme)ThemeChoice.SelectedIndex;
            var shape = (IslandShape)ShapeChoice.SelectedIndex;
            var routing = (RoutingMode)Routing.SelectedIndex;
            var surface = (IslandSurface)SurfaceChoice.SelectedIndex;
            _service.Update(s => s with { DisplayMode = mode, Theme = theme, Routing = routing, Shape = shape, Surface = surface }, prompt: true);
        }
    }

    private void OnSound(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = Sound.IsChecked == true;
            _service.Update(s => s with { SoundEnabled = enabled });
        }
    }

    private void OnNowPlaying(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = NowPlaying.IsChecked == true;
            _service.Update(s => s with { NowPlaying = enabled });
        }
    }

    private void OnLyrics(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = LyricsBox.IsChecked == true;
            _service.Update(s => s with { Lyrics = enabled });
        }
    }

    private void OnNotices(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = NoticesBox.IsChecked == true;
            _service.Update(s => s with { Notifications = enabled });
        }
    }

    private void OnQuietKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SaveQuiet();
        }
    }

    private void OnQuiet(object sender, KeyboardFocusChangedEventArgs e) => SaveQuiet();

    private void SaveQuiet()
    {
        string[] names = [.. QuietBox.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(n => SettingsEditor.IsPrintable(n, IslandSettings.MaximumAppName))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(IslandSettings.MaximumQuietApps)];
        if (!names.SequenceEqual(_service.Current.NotificationsWithoutText))
        {
            _service.Update(s => s with { NotificationsWithoutText = names }, prompt: true);
        }
    }

    private void OnSongs(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = SongsBox.IsChecked == true;
            _service.Update(s => s with { SongsEverywhere = enabled });
        }
    }

    private void OnMusicPlayer(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = MusicPlayerBox.IsChecked == true;
            _service.Update(s => s with { MusicPlayer = enabled });
        }
    }

    private void OnBlockAds(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = BlockAdsBox.IsChecked == true;
            _service.Update(s => s with { BlockAds = enabled });
        }
    }

    /// <summary>What the ad blocker is doing. Empty while it is off.</summary>
    public void ShowBlocker(string text)
    {
        BlockerNote.Text = text;
        BlockerNote.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnTurns(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = TurnsBox.IsChecked == true;
            _service.Update(s => s with { TakeTurns = enabled }, prompt: true);
        }
    }

    private async void OnClearPlayer(object sender, RoutedEventArgs e)
    {
        ClearPlayer.IsEnabled = false;
        PlayerNote.Text = "Clearing…";
        bool cleared = await ForgetPlayer();
        PlayerNote.Text = cleared ? "Cleared. You are signed out everywhere." : "Some of it is still in use. Try again in a moment.";
        ClearPlayer.IsEnabled = true;
    }

    private void OnStartup(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = Startup.IsChecked == true;
            _service.Update(s => s with { LaunchAtSignIn = enabled }, prompt: true);
        }
    }

    private void OnIntegration(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool build = BuildCli.IsChecked == true;
            _service.Update(s => s with { Integrations = s.Integrations with { BuildCli = build } }, prompt: true);
        }
    }

    /// <summary>Someone wants Claude Code connected (true) or not.</summary>
    public event Action<bool>? ClaudeRequested;

    private void OnClaudeConnect(object sender, RoutedEventArgs e) => ClaudeRequested?.Invoke(true);

    private void OnClaudeDisconnect(object sender, RoutedEventArgs e) => ClaudeRequested?.Invoke(false);

    public void ShowClaude(ClaudeHub claude)
    {
        ClaudeNote.Text = claude.Note;
        ClaudeStatus.Visibility = claude.State == ClaudeState.On ? Visibility.Visible : Visibility.Collapsed;
        ClaudeConnect.Visibility = claude.OffersMore ? Visibility.Visible : Visibility.Collapsed;
        ClaudeDisconnect.Visibility = claude.State == ClaudeState.On ? Visibility.Visible : Visibility.Collapsed;
        ClaudeConnect.IsEnabled = ClaudeDisconnect.IsEnabled = !claude.IsBusy;
    }

    /// <summary>A refused choice leaves the working shortcut as it was.</summary>
    private string? ChooseShortcut(ShortcutAction action, Chord? chord)
    {
        ShortcutSettings current = _service.Current.Shortcuts;
        if (chord == current[action] && !IsShortcutTaken(action))
        {
            return null;
        }

        if (current.FindOther(action, chord) is { } other)
        {
            return $"Island already uses {chord} for “{BoxFor(other).Title}”.";
        }

        if (chord is not null && !IsShortcutFree(chord))
        {
            return $"Another app uses {chord}.";
        }

        _service.Update(s => s with { Shortcuts = s.Shortcuts.With(action, chord) }, prompt: true);
        return null;
    }

    private ShortcutBox BoxFor(ShortcutAction action) => action switch
    {
        ShortcutAction.Tasks => TasksShortcut,
        ShortcutAction.Presentation => PresentationShortcut,
        ShortcutAction.Screenshot => ScreenshotShortcut,
        ShortcutAction.ColorPicker => ColorShortcut,
        ShortcutAction.Record => RecordShortcut,
        ShortcutAction.GameStrip => StripShortcut,
        _ => MicrophoneShortcut,
    };

    private void OnMicrophone(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = MicrophoneBox.IsChecked == true, sensors = SensorBox.IsChecked == true;
            _service.Update(s => s with { Microphone = enabled, SensorUse = sensors }, prompt: true);
        }
    }

    private void OnCapture(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = CaptureBox.IsChecked == true;
            _service.Update(s => s with { Capture = enabled }, prompt: true);
        }
    }

    private void OnHome(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = HomeBox.IsChecked == true;
            _service.Update(s => s with { Home = enabled }, prompt: true);
        }
    }

    private void OnWidget(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading)
        {
            var corner = (WidgetCorner)WidgetChoice.SelectedIndex;
            _service.Update(s => s with { DesktopWidget = corner });
        }
    }

    private void OnStrip(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading)
        {
            var corner = (WidgetCorner)StripChoice.SelectedIndex;
            _service.Update(s => s with { GameStrip = corner });
        }
    }

    private void OnQuickControls(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = QuickControlsBox.IsChecked == true;
            _service.Update(s => s with { QuickControls = enabled }, prompt: true);
        }
    }

    private void OnTime(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool reminders = RemindersBox.IsChecked == true, calendar = CalendarBox.IsChecked == true;
            _service.Update(s => s with { Reminders = reminders, Calendar = calendar }, prompt: true);
        }
    }

    private void OnShelf(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = ShelfBox.IsChecked == true;
            _service.Update(s => s with { Shelf = enabled }, prompt: true);
        }
    }

    private void OnClips(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = ClipsBox.IsChecked == true;
            ClearedNote.Text = string.Empty;
            _service.Update(s => s with { ClipboardHistory = enabled }, prompt: true);
        }
    }

    private void OnClearClips(object sender, RoutedEventArgs e)
    {
        ClearClipsRequested?.Invoke();
        ClearedNote.Text = "Cleared. Pinned items are still there.";
    }

    private void OnFeel(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading)
        {
            int corner = CornerChoice.SelectedIndex, hover = HoverChoice.SelectedIndex;
            _service.Update(s => s with
            {
                CornerRadiusDip = corner < 0 ? s.CornerRadiusDip : Corners[corner],
                HoverOpenMs = hover < 0 ? s.HoverOpenMs : Hovers[hover].Open,
                HoverCloseMs = hover < 0 ? s.HoverCloseMs : Hovers[hover].Close,
            });
        }
    }

    private void OnNotes(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool enabled = NotesBox.IsChecked == true;
            _service.Update(s => s with { Notes = enabled });
        }
    }

    private void ShowClocks(IReadOnlyList<string> zones)
    {
        ClockList.Children.Clear();
        foreach (string zone in zones)
        {
            string city = WorldClock.Find(zone)?.City ?? zone;
            var remove = new Button { Content = $"{city}  ✕", MinHeight = 32, Margin = new Thickness(0, 4, 8, 4) };
            remove.SetResourceReference(StyleProperty, "Island.Button");
            AutomationProperties.SetName(remove, $"Remove {city}");
            remove.Click += (_, _) => _service.Update(s => s with { WorldClocks = [.. s.WorldClocks.Where(z => z != zone)] });
            ClockList.Children.Add(remove);
        }

        if (CityChoice.Items.Count == 0)
        {
            foreach ((string id, string city, string country) in WorldClock.Cities.OrderBy(c => c.City, StringComparer.InvariantCulture))
            {
                CityChoice.Items.Add(new ComboBoxItem { Content = $"{city}, {country}", Tag = id });
            }

            CityChoice.SelectedIndex = 0;
        }

        AddCity.IsEnabled = zones.Count < WorldClock.Maximum;
        ClocksNote.Text = AddCity.IsEnabled ? "Up to four cities on the Time page." : "That is all four. Remove one to add another.";
    }

    private void OnAddCity(object sender, RoutedEventArgs e)
    {
        if (CityChoice.SelectedItem is ComboBoxItem { Tag: string zone })
        {
            _service.Update(s => s.WorldClocks.Count >= WorldClock.Maximum || s.WorldClocks.Contains(zone) ? s : s with { WorldClocks = [.. s.WorldClocks, zone] });
        }
    }

    private void ShowSites(IReadOnlyList<string> addresses)
    {
        SiteList.Children.Clear();
        foreach (string address in addresses)
        {
            string name = PlayerSite.TryOwn(address)?.Name ?? address;
            var remove = new Button
            {
                Content = new TextBlock { Text = $"{name}  ✕", TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 300 },
                MinHeight = 32, Margin = new Thickness(0, 4, 8, 4),
            };
            remove.SetResourceReference(StyleProperty, "Island.Button");
            AutomationProperties.SetName(remove, $"Remove {name}");
            remove.Click += (_, _) => _service.Update(s => s with { Sites = [.. s.Sites.Where(a => a != address)] });
            SiteList.Children.Add(remove);
        }

        AddSite.IsEnabled = SiteBox.IsEnabled = addresses.Count < PlayerSite.MaximumOwn;
        SiteNote.Text = AddSite.IsEnabled ? string.Empty : "That is all six. Remove one to add another.";
    }

    private void OnSiteKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            OnAddSite(sender, e);
        }
    }

    private void OnAddSite(object sender, RoutedEventArgs e)
    {
        if (PlayerSite.TryOwn(SiteBox.Text) is not { } site)
        {
            SiteNote.Text = "Enter an address such as example.com. Only secure websites (https) open here.";
        }
        else if (_service.Current.Sites.Any(a => site.Equals(PlayerSite.TryOwn(a))))
        {
            SiteNote.Text = "That website is already there.";
        }
        else
        {
            SiteBox.Clear();
            _service.Update(s => s.Sites.Count >= PlayerSite.MaximumOwn ? s : s with { Sites = [.. s.Sites, site.Home.AbsoluteUri] });
        }
    }

    private void OnPlaceKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            OnFindPlace(sender, e);
        }
    }

    private async void OnFindPlace(object sender, RoutedEventArgs e)
    {
        PlaceList.Children.Clear();
        PlaceNote.Text = "Searching…";
        FindPlace.IsEnabled = false;
        IReadOnlyList<FoundPlace>? found = await FindPlaces(PlaceBox.Text);
        FindPlace.IsEnabled = true;
        PlaceNote.Text = found is null ? "The weather service didn't answer. Try again later."
            : found.Count == 0 ? "No city with that name. Try the English spelling." : "Which one?";
        foreach (FoundPlace place in found ?? [])
        {
            var choose = new Button
            {
                Content = new TextBlock { Text = place.Region.Length > 0 ? $"{place.Place.Name}, {place.Region}" : place.Place.Name, TextTrimming = TextTrimming.CharacterEllipsis },
                MinHeight = 32, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-14, 2, 0, 0),
            };
            choose.SetResourceReference(StyleProperty, "Island.QuietButton");
            choose.Click += (_, _) =>
            {
                PlaceList.Children.Clear();
                PlaceNote.Text = string.Empty;
                PlaceBox.Clear();
                _service.Update(s => s with { Weather = place.Place });
            };
            PlaceList.Children.Add(choose);
        }
    }

    private void OnRemoveWeather(object sender, RoutedEventArgs e) => _service.Update(s => s with { Weather = null });

    private void OnCalendarKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            OnSaveCalendar(sender, e);
        }
    }

    private async void OnSaveCalendar(object sender, RoutedEventArgs e)
    {
        string link = CalendarLink.Password;
        if (string.IsNullOrWhiteSpace(link))
        {
            CalendarLink.Focus(); // Removing has a button of its own.
            return;
        }

        CalendarLink.Clear(); // It works like a password, so it does not stay on the screen or in memory here.
        if (!await SaveCalendarLink(link))
        {
            CalendarProblem.Text = "That isn't a secure calendar link. It has to start with https:// or webcal://.";
            CalendarLink.Focus();
        }
    }

    private async void OnRemoveCalendar(object sender, RoutedEventArgs e) => await SaveCalendarLink(string.Empty);

    private void OnShowShortcuts(object sender, RoutedEventArgs e)
    {
        ShortcutBox box = BoxFor(Enum.GetValues<ShortcutAction>().FirstOrDefault(IsShortcutTaken, ShortcutAction.Tasks));
        box.BringIntoView();
        box.Record.Focus();
    }

    private void OnTest(object sender, RoutedEventArgs e) => TestRequested?.Invoke();

    private void OnConnectionTest(object sender, RoutedEventArgs e) => ConnectionTestRequested?.Invoke();

    private void OnProtection(object sender, RoutedEventArgs e)
    {
        if (!_loading && SelectedProfile is { } profile)
        {
            bool enabled = EnabledBox.IsChecked == true;
            PrivacyLevel? privacy = Privacy.IsEnabled ? (PrivacyLevel)Privacy.SelectedIndex : profile.Overrides.Privacy;
            var fullscreen = (FullscreenMode)Fullscreen.SelectedIndex;
            _service.Update(
                s => SettingsEditor.UpdateProfile(s, profile.Id, p => p with
                {
                    Enabled = enabled,
                    Overrides = p.Overrides with { Privacy = privacy, Fullscreen = fullscreen },
                }),
                prompt: true);
        }
    }

    private void OnLayout(object sender, RoutedEventArgs e)
    {
        if (!_loading && SelectedProfile is { } profile)
        {
            var anchor = (PanelAnchor)Anchor.SelectedIndex;
            int gap = (int)Gap.Value, offset = (int)Offset.Value, width = (int)IslandWidth.Value;
            BeginUndo();
            _service.Update(s => SettingsEditor.UpdateProfile(s, profile.Id, p => p with
            {
                Overrides = p.Overrides with
                {
                    Anchor = anchor, TopGapDip = gap, OffsetXDip = offset, CompactWidthDip = width,
                },
            }));
        }
    }

    private void OnResetLayout(object sender, RoutedEventArgs e)
    {
        BeginUndo();
        _service.Update(SettingsEditor.ResetLayout);
    }

    private void BeginUndo()
    {
        _undo ??= _service.Current;
        UndoButton.Visibility = Visibility.Visible;
        _undoTimer.Stop();
        _undoTimer.Start();
    }

    private void EndUndo()
    {
        _undoTimer.Stop();
        _undo = null;
        UndoButton.Visibility = Visibility.Collapsed;
    }

    private void OnUndo(object sender, RoutedEventArgs e)
    {
        if (_undo is { } previous)
        {
            EndUndo();
            _service.Update(s => SettingsEditor.RestoreLayout(s, previous));
        }
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        string label = NewLabel.Text.Trim();
        if (Selected?.Identity is { } identity && SettingsEditor.IsPrintable(label, 40))
        {
            NewLabel.Clear();
            var id = new ProfileId(Guid.NewGuid());
            _service.Update(s => SettingsEditor.AddProfile(s, identity, id, label), prompt: true);
        }
        else
        {
            NewLabel.Focus();
        }
    }

    private void OnAssign(object sender, RoutedEventArgs e)
    {
        if (Selected?.Identity is { } identity && SavedProfiles.SelectedItem is DisplayProfile profile)
        {
            _service.Update(s => SettingsEditor.AssignProfile(s, profile.Id, identity), prompt: true);
        }
    }

    private void OnForget(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is { } profile && MessageBox.Show(
            this, "Forget this display? Its position and privacy choices will be deleted.", "Island",
            MessageBoxButton.OKCancel, MessageBoxImage.None, MessageBoxResult.Cancel) == MessageBoxResult.OK)
        {
            _service.Update(s => SettingsEditor.ForgetProfile(s, profile.Id), prompt: true);
        }
    }

    private void OnRetry(object sender, RoutedEventArgs e) => _service.Retry();

    private void OnIdentify(object sender, RoutedEventArgs e) => IdentifyRequested?.Invoke();

    private void OnRefresh(object sender, RoutedEventArgs e) => RefreshRequested?.Invoke();

    private void OnHide(object sender, RoutedEventArgs e) => HideRequested?.Invoke();

    private void OnExit(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();
}
