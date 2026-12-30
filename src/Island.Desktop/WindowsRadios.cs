using Island.Core.Controls;
using Windows.Devices.Radios;
using RadioKind = Island.Core.Controls.RadioKind;

namespace Island.Desktop;

internal interface IRadios : IDisposable
{
    /// <summary>Raised on any thread.</summary>
    event Action? Changed;

    Task<RadioStates> ReadAsync();

    Task SetAsync(RadioKind kind, bool on);
}

/// <summary>Wi-Fi and Bluetooth switches. Never reads network or device names.</summary>
internal sealed class WindowsRadios : IRadios
{
    private readonly Dictionary<RadioKind, Radio> _radios = [];
    private bool _disposed;

    public event Action? Changed;

    public async Task<RadioStates> ReadAsync()
    {
        if (_radios.Count == 0)
        {
            foreach (Radio radio in await Radio.GetRadiosAsync())
            {
                RadioKind? kind = radio.Kind switch
                {
                    global::Windows.Devices.Radios.RadioKind.WiFi => RadioKind.Wifi,
                    global::Windows.Devices.Radios.RadioKind.Bluetooth => RadioKind.Bluetooth,
                    _ => null,
                };
                if (!_disposed && kind is { } k && _radios.TryAdd(k, radio))
                {
                    radio.StateChanged += OnState;
                }
            }
        }

        return new RadioStates(Status(RadioKind.Wifi), Status(RadioKind.Bluetooth));
    }

    public async Task SetAsync(RadioKind kind, bool on)
    {
        if (_radios.TryGetValue(kind, out Radio? radio) && await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed)
        {
            _ = await radio.SetStateAsync(on ? RadioState.On : RadioState.Off);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Changed = null;
        foreach (Radio radio in _radios.Values)
        {
            radio.StateChanged -= OnState;
        }

        _radios.Clear();
    }

    private void OnState(Radio sender, object args) => Changed?.Invoke();

    private RadioStatus Status(RadioKind kind) => !_radios.TryGetValue(kind, out Radio? radio) ? RadioStatus.Missing
        : radio.State switch
        {
            RadioState.On => RadioStatus.On,
            RadioState.Off => RadioStatus.Off,
            _ => RadioStatus.Blocked,
        };
}
