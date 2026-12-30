using System.Runtime.InteropServices;
using System.Windows.Threading;
using Island.Core.Controls;
using Island.Windows.Audio;
using Island.Windows.Displays;
using Island.Windows.Shell;

namespace Island.Desktop;

internal sealed record ControlSources(
    Func<IOutputVolume> Volume, Func<nint, IBrightness> Brightness, Func<IRadios> Radios, Func<IPowerPlans> Plans);

/// <summary>
/// State behind the Controls page. It connects to Windows when a page opens and lets go when it closes, so it
/// costs nothing the rest of the time. Anything that cannot be controlled is null or missing. Dispatcher-owned.
/// </summary>
internal sealed class ControlsHub(ControlSources? sources, Dispatcher dispatcher) : IDisposable
{
    private IOutputVolume? _volume;
    private IRadios? _radios;
    private IPowerPlans? _plans;
    private BrightnessLink? _brightness;
    private int _queued;

    public event Action? Changed;

    public event Action<WindowsPage>? PageRequested;

    public bool IsEnabled { get; private set; }

    public VolumeState? Volume { get; private set; }

    public int? Brightness => _brightness?.Level;

    public RadioStates Radios { get; private set; } = RadioStates.None;

    public IReadOnlyList<PowerPlan> Plans { get; private set; } = [];

    public void Apply(bool enabled)
    {
        if (IsEnabled != enabled)
        {
            IsEnabled = enabled;
            Close();
            Changed?.Invoke();
        }
    }

    /// <summary>Brightness belongs to the display the page is on.</summary>
    public void Open(nint monitor)
    {
        Close();
        if (!IsEnabled || sources is null)
        {
            return;
        }

        _brightness = new BrightnessLink(() => sources.Brightness(monitor), dispatcher, Raise);
        _plans = sources.Plans();
        _plans.Changed += OnPlans;
        Plans = _plans.Read();
        try
        {
            _volume = sources.Volume();
            _volume.Changed += OnVolume;
            Volume = _volume.Read();
        }
        catch (COMException)
        {
            CloseVolume();
        }

        _radios = sources.Radios();
        _radios.Changed += OnRadios;
        ReadRadios();
        Raise();
    }

    public void Close()
    {
        CloseVolume();
        _radios?.Dispose();
        _radios = null;
        _brightness?.Dispose();
        _brightness = null;
        _plans?.Dispose();
        _plans = null;
        Radios = RadioStates.None;
        Plans = [];
    }

    public void Dispose() => Close();

    public void SetVolume(int percent)
    {
        _volume?.SetPercent(percent);
        if (Volume?.Muted == true && percent > 0)
        {
            _volume?.SetMuted(false); // As the Windows slider does.
        }
    }

    public void ToggleVolume()
    {
        if (Volume is { } volume)
        {
            _volume?.SetMuted(!volume.Muted);
        }
    }

    public void SetBrightness(int percent) => _brightness?.Set(percent);

    public async void ToggleRadio(RadioKind kind)
    {
        if (_radios is { } radios && Radios[kind] is RadioStatus.On or RadioStatus.Off)
        {
            try
            {
                await radios.SetAsync(kind, Radios[kind] == RadioStatus.Off);
            }
            catch (Exception) // Windows refused; the next read shows what is true.
            {
            }

            ReadRadios();
        }
    }

    public void NextPlan()
    {
        if (PowerPlan.Next(Plans) is { } next)
        {
            _plans?.Activate(next.Id);
            ReadPlans();
        }
    }

    public void OpenPage(WindowsPage page) => PageRequested?.Invoke(page);

    private void CloseVolume()
    {
        _volume?.Dispose();
        _volume = null;
        Volume = null;
    }

    private void OnVolume()
    {
        if (Interlocked.Exchange(ref _queued, 1) == 0) // A drag reports every step.
        {
            dispatcher.BeginInvoke(() =>
            {
                Volatile.Write(ref _queued, 0);
                if (_volume is not null)
                {
                    Volume = _volume.Read();
                    Raise();
                }
            });
        }
    }

    private void OnPlans() => dispatcher.BeginInvoke(ReadPlans);

    private void ReadPlans()
    {
        if (_plans is not null)
        {
            Plans = _plans.Read();
            Raise();
        }
    }

    private void OnRadios() => dispatcher.BeginInvoke(ReadRadios);

    private async void ReadRadios()
    {
        if (_radios is not { } radios)
        {
            return;
        }

        RadioStates states;
        try
        {
            states = await radios.ReadAsync();
        }
        catch (Exception) // No radio service, as in a virtual machine.
        {
            states = RadioStates.None;
        }

        if (_radios == radios) // The page can close, or open elsewhere, while Windows answers.
        {
            Radios = states;
            Raise();
        }
    }

    private void Raise() => Changed?.Invoke();
}
