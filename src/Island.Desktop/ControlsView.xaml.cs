using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Island.Core.Capture;
using Island.Core.Controls;

namespace Island.Desktop;

/// <summary>Sliders and switches for this PC. Shows nothing personal, so every display may have it.</summary>
internal partial class ControlsView : UserControl
{
    private ControlsHub? _hub;
    private bool _updating;

    private static readonly string[] Symbols = ["\uE8BE", "\uEC49", "\uEC4A"];

    private bool _wide = true;
    private bool? _widest;

    public ControlsView() => InitializeComponent();

    public event Action<CaptureKind>? CaptureRequested;

    public event Action? RecordingRequested;

    public void SetCapture(bool offered)
    {
        ScreenshotTile.Visibility = RecordTile.Visibility = ColorTile.Visibility = Show(offered);
        SetRecording(false);
    }

    public void SetRecording(bool active)
    {
        RecordTile.IsOn = active;
        RecordTile.Label = active ? "Stop" : "Record";
        RecordTile.State = active ? "Recording" : "This display";
        RecordTile.Content = active ? "Stop recording" : "Record this display";
    }

    public void Update(ControlsHub hub)
    {
        _hub = hub;
        _updating = true;
        VolumeRow.Visibility = Show(hub.Volume is not null);
        bool muted = hub.Volume?.Muted == true;
        VolumeButton.Content = muted ? "\uE74F" : "\uE767";
        AutomationProperties.SetName(VolumeButton, muted ? "Turn sound on" : "Turn sound off");
        SetLevel(VolumeSlider, VolumeText, hub.Volume?.Percent, muted ? "Off" : null);
        BrightnessRow.Visibility = Show(hub.Brightness is not null);
        SetLevel(BrightnessSlider, BrightnessText, hub.Brightness, null);
        _updating = false;

        ShowRadio(WifiButton, "Wi-Fi", hub.Radios.Wifi);
        ShowRadio(BluetoothButton, "Bluetooth", hub.Radios.Bluetooth);
        WifiCell.Visibility = WifiButton.Visibility;
        BluetoothCell.Visibility = BluetoothButton.Visibility;
        WifiList.SetResourceReference(ForegroundProperty, WifiButton.IsOn ? "Island.OnActive" : "Island.Secondary");
        BluetoothList.SetResourceReference(ForegroundProperty, BluetoothButton.IsOn ? "Island.OnActive" : "Island.Secondary");
        ModeRow.Visibility = Show(hub.Mode is not null);
        if (hub.Mode is { } mode)
        {
            ModeNote.Text = mode.Describe();
            foreach (GlyphButton choice in Modes.Children)
            {
                choice.IsOn = mode.Mode == (PowerMode)Modes.Children.IndexOf(choice);
                choice.Content = $"Power mode: {choice.Label}";
                AutomationProperties.SetItemStatus(choice, choice.IsOn ? "Selected" : string.Empty);
            }
        }

        PlanButton.Visibility = Show(PowerPlan.Next(hub.Plans) is not null);
        string plan = hub.Plans.FirstOrDefault(p => p.Active)?.Name ?? string.Empty;
        PlanButton.State = plan;
        PlanButton.Content = $"Power: {plan}";
        PlanButton.ToolTip = plan; // Makers choose these names, so one can be too long for its tile.
        InvalidateMeasure();
    }

    /// <summary>More columns only where the longest name fits.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        bool wide = constraint.Width >= 420;
        bool widest = constraint.Width >= 520;
        int tiles = Seen(Tiles);
        Tiles.Columns = widest && tiles is 4 or 7 or 8 or > 9 ? 4 : wide && tiles != 4 ? 3 : 2; // As few rows as possible, and full ones.
        Levels.Columns = widest ? Math.Max(1, Seen(Levels)) : 1;
        DockPanel.SetDock(ModeWords, widest ? Dock.Left : Dock.Top);
        DockPanel.SetDock(ModeName, widest ? Dock.Top : Dock.Left);
        ModeNote.HorizontalAlignment = widest ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        ModeNote.Margin = new Thickness(widest ? 0 : 8, 0, 0, 0);
        ModeWords.Margin = widest ? new Thickness(0, 0, 18, 0) : new Thickness(0, 2, 3, 8);
        ModeWords.MaxWidth = widest ? 170 : double.PositiveInfinity;
        if (_widest != widest)
        {
            _widest = widest;
            Remeasure(ModeWords, this);
        }
        if (_wide != wide)
        {
            _wide = wide;
            ModeRow.Padding = wide ? new Thickness(12, 7, 9, 7) : new Thickness(9, 7, 6, 7);
            Modes.Margin = wide ? new Thickness(-6, 0, -3, 0) : new Thickness(-2, 0, -2, 0);
            foreach (GlyphButton choice in Modes.Children)
            {
                choice.Glyph = wide ? Symbols[Modes.Children.IndexOf(choice)] : string.Empty; // The words matter more.
                (choice.FontSize, choice.Padding, choice.Margin) = wide ? (12, new Thickness(4, 0, 4, 0), new Thickness(3, 0, 3, 0)) : (11, new Thickness(0), new Thickness(2, 0, 2, 0));
            }

            foreach (Control tile in Tiles.Children.Cast<UIElement>().Select(c => c is Grid cell ? cell.Children[0] : c))
            {
                if (wide)
                {
                    tile.ClearValue(FontSizeProperty);
                    tile.ClearValue(PaddingProperty);
                }
                else
                {
                    tile.FontSize = 12;
                    tile.Padding = new Thickness(9, 5, 2, 5);
                }
            }
        }

        return base.MeasureOverride(constraint);

        static int Seen(Panel panel) => panel.Children.Cast<UIElement>().Count(c => c.Visibility == Visibility.Visible);
    }

    /// <summary>A change deep inside, made while its page is measured, must count in that same measurement.</summary>
    internal static void Remeasure(UIElement from, UIElement below)
    {
        for (DependencyObject? part = from; part is not null && part != below; part = VisualTreeHelper.GetParent(part))
        {
            (part as UIElement)?.InvalidateMeasure();
        }
    }

    /// <summary>A level arriving late must not pull the slider out of the user's hand.</summary>
    private static void SetLevel(Slider slider, TextBlock text, int? level, string? instead)
    {
        if (level is { } value && !slider.IsMouseCaptureWithin)
        {
            slider.Value = value;
            text.Text = instead ?? $"{value}%";
        }
    }

    /// <summary>The word says on or off, so colour is never the only sign.</summary>
    private static void ShowRadio(GlyphButton button, string name, RadioStatus status)
    {
        button.Visibility = Show(status != RadioStatus.Missing);
        button.IsEnabled = status != RadioStatus.Blocked;
        button.State = status switch { RadioStatus.On => "On", RadioStatus.Off => "Off", _ => "Blocked" };
        button.Content = $"{name}: {button.State.ToLowerInvariant()}";
        button.IsOn = status == RadioStatus.On;
    }

    private void OnVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_updating)
        {
            VolumeText.Text = $"{(int)e.NewValue}%";
            _hub?.SetVolume((int)Math.Round(e.NewValue));
        }
    }

    private void OnBrightness(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_updating)
        {
            BrightnessText.Text = $"{(int)e.NewValue}%";
            _hub?.SetBrightness((int)Math.Round(e.NewValue));
        }
    }

    private void OnVolumeButton(object sender, RoutedEventArgs e) => _hub?.ToggleVolume();

    private void OnWifi(object sender, RoutedEventArgs e) => _hub?.ToggleRadio(RadioKind.Wifi);

    private void OnBluetooth(object sender, RoutedEventArgs e) => _hub?.ToggleRadio(RadioKind.Bluetooth);

    private void OnPlan(object sender, RoutedEventArgs e) => _hub?.NextPlan();

    private void OnMode(object sender, RoutedEventArgs e) => _hub?.SetMode((PowerMode)Modes.Children.IndexOf((UIElement)sender));

    private void OnScreenshot(object sender, RoutedEventArgs e) => CaptureRequested?.Invoke(CaptureKind.Picture);

    private void OnColor(object sender, RoutedEventArgs e) => CaptureRequested?.Invoke(CaptureKind.Color);

    private void OnRecord(object sender, RoutedEventArgs e) => RecordingRequested?.Invoke();

    private void OnSoundPage(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.Sound);

    private void OnNightLightPage(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.NightLight);

    private void OnFocusPage(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.Focus);

    private void OnNetworks(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.Networks);

    private void OnDevices(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.Bluetooth);

    private void OnFlightPage(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.FlightMode);

    private void OnAccessibilityPage(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.Accessibility);

    private void OnPanel(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.Panel);

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
