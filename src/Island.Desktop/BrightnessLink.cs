using System.Windows.Threading;
using Island.Windows.Displays;

namespace Island.Desktop;

/// <summary>
/// Keeps slow monitor calls off the UI thread and in order. While one is running only the newest level waits,
/// so dragging the slider cannot build up a queue.
/// </summary>
internal sealed class BrightnessLink : IDisposable
{
    private const int Nothing = -1;

    private readonly Dispatcher _dispatcher;
    private readonly Action _changed;
    private IBrightness? _device; // Used only by the work chain.
    private Task _work;
    private int _waiting = Nothing;
    private bool _disposed;

    public BrightnessLink(Func<IBrightness> open, Dispatcher dispatcher, Action changed)
    {
        _dispatcher = dispatcher;
        _changed = changed;
        _work = Task.Run(() =>
        {
            _device = open();
            _device.Changed += v => Report(v);
            Report(_device.Read());
        });
        _ = _work.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted); // No control is a valid answer.
    }

    /// <summary>Null until the display answers, and afterwards when it cannot be controlled.</summary>
    public int? Level { get; private set; }

    public void Set(int percent)
    {
        if (Level is null || _disposed)
        {
            return;
        }

        Level = percent;
        if (Interlocked.Exchange(ref _waiting, percent) == Nothing)
        {
            _work = _work.ContinueWith(
                _ => _device!.Write(Interlocked.Exchange(ref _waiting, Nothing)), TaskScheduler.Default);
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _work = _work.ContinueWith(_ => _device?.Dispose(), TaskScheduler.Default); // After a level still on its way.
    }

    private void Report(int? level) => _dispatcher.BeginInvoke(() =>
    {
        if (!_disposed)
        {
            Level = level;
            _changed();
        }
    });
}
