using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Island.Core.Controls;

namespace Island.Desktop;

/// <summary>Sliders and switches for this PC. Shows nothing personal, so every display may have it.</summary>
internal partial class ControlsView : UserControl
{
    private ControlsHub? _hub;
    private bool _updating;

    public ControlsView() => InitializeComponent();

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
        PlanButton.Visibility = Show(PowerPlan.Next(hub.Plans) is not null);
        PlanButton.Content = $"Power: {hub.Plans.FirstOrDefault(p => p.Active)?.Name}";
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
    private static void ShowRadio(Button button, string name, RadioStatus status)
    {
        button.Visibility = Show(status != RadioStatus.Missing);
        button.IsEnabled = status != RadioStatus.Blocked;
        button.Content = $"{name}: {status switch { RadioStatus.On => "on", RadioStatus.Off => "off", _ => "blocked" }}";
        button.Tag = status == RadioStatus.On ? "On" : null;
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

    private void OnSoundPage(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.Sound);

    private void OnNightLightPage(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.NightLight);

    private void OnFocusPage(object sender, RoutedEventArgs e) => _hub?.OpenPage(WindowsPage.Focus);

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
