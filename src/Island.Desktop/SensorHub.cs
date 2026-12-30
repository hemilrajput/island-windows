using System.Windows.Threading;
using Island.Core.Audio;
using Island.Windows.Audio;

namespace Island.Desktop;

/// <summary>One shared answer to who is using the microphone and camera. Holds nothing while off. Dispatcher-owned.</summary>
internal sealed class SensorHub(Func<ISensorWatcher> open, Dispatcher dispatcher) : IDisposable
{
    private ISensorWatcher? _watcher;

    public event Action? Changed;

    public SensorUse Current { get; private set; } = SensorUse.None;

    public void Apply(bool enabled)
    {
        if (enabled == _watcher is not null)
        {
            return;
        }

        if (enabled)
        {
            _watcher = open();
            _watcher.Changed += OnChanged;
        }
        else
        {
            Dispose();
        }

        Refresh();
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _watcher = null;
    }

    private void OnChanged() => dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        SensorUse next = _watcher?.Read() ?? SensorUse.None;
        if (next != Current)
        {
            Current = next;
            Changed?.Invoke();
        }
    }
}
