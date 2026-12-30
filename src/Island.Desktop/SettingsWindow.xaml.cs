using Island.Core.Presentation;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;

namespace Island.Desktop;

/// <summary>Edits settings and shows anonymous display details. Never shows device identifiers.</summary>
internal partial class SettingsWindow : Window
{
    private readonly SettingsService _service;
    private readonly DispatcherTimer _undoTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private Topology _topology = Topology.Empty;
    private SurfaceId? _selected;
    private IslandSettings? _undo;
    private bool _loading;

    public SettingsWindow(SettingsService service)
    {
        _service = service;
        _loading = true;
        InitializeComponent();
        _loading = false;
        _undoTimer.Tick += (_, _) => EndUndo();
        Closed += (_, _) => _undoTimer.Stop();
    }

    public event Action? RefreshRequested;

    public event Action? HideRequested;

    public event Action? ExitRequested;

    public event Action? IdentifyRequested;

    public event Action? TestRequested;

    /// <summary>Asks whether the local receiver answers.</summary>
    public event Action? ConnectionTestRequested;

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
            Routing.SelectedIndex = (int)settings.Routing;
            Sound.IsChecked = settings.SoundEnabled;
            BuildCli.IsChecked = settings.Integrations.BuildCli;
            ClaudeCode.IsChecked = settings.Integrations.ClaudeCode;
            ShowDisplay(settings);
        }
        finally
        {
            _loading = false;
        }

        DrawDiagram();
    }

    /// <summary>Kept apart from Update so frequent reports do not reset what the user is editing.</summary>
    public void ShowIntegrationStatus(string build, string claude)
    {
        BuildStatus.Text = build;
        ClaudeStatus.Text = claude;
    }

    public void ShowConnectionTest(string text) => ConnectionResult.Text = text;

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
        Privacy.SelectedIndex = (int)(profile.Overrides.Privacy ?? PrivacyLevel.Generic);
        Fullscreen.SelectedIndex = (int)display.Fullscreen;
        Anchor.SelectedIndex = (int)display.Compact.Anchor;
        Gap.Value = display.Compact.TopGap.Value;
        Offset.Value = display.Compact.OffsetX.Value;
        IslandWidth.Value = display.Compact.Width.Value;
        GapLabel.Content = $"Gap from the top: {display.Compact.TopGap.Value}";
        OffsetLabel.Content = $"Move left or right: {display.Compact.OffsetX.Value}";
        WidthLabel.Content = $"Width: {display.Compact.Width.Value}";
        AutomationProperties.SetName(Gap, "Gap from the top");
        AutomationProperties.SetName(Offset, "Move left or right");
        AutomationProperties.SetName(IslandWidth, "Width");
    }

    private void DrawDiagram()
    {
        IReadOnlyList<Surface> screens = Order(_topology);
        IReadOnlyList<DiagramRect> rects = Arrangement.Fit(screens, Diagram.ActualWidth, Diagram.ActualHeight);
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

    private void OnDiagramSize(object sender, SizeChangedEventArgs e) => DrawDiagram();

    private void OnGlobal(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading)
        {
            var mode = (DisplayMode)Mode.SelectedIndex;
            var theme = (IslandTheme)ThemeChoice.SelectedIndex;
            var routing = (RoutingMode)Routing.SelectedIndex;
            _service.Update(s => s with { DisplayMode = mode, Theme = theme, Routing = routing }, prompt: true);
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

    private void OnIntegration(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            bool build = BuildCli.IsChecked == true, claude = ClaudeCode.IsChecked == true;
            _service.Update(
                s => s with { Integrations = s.Integrations with { BuildCli = build, ClaudeCode = claude } }, prompt: true);
        }
    }

    private void OnTest(object sender, RoutedEventArgs e) => TestRequested?.Invoke();

    private void OnConnectionTest(object sender, RoutedEventArgs e) => ConnectionTestRequested?.Invoke();

    private void OnProtection(object sender, RoutedEventArgs e)
    {
        if (!_loading && SelectedProfile is { } profile)
        {
            bool enabled = EnabledBox.IsChecked == true;
            var privacy = (PrivacyLevel)Privacy.SelectedIndex;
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
