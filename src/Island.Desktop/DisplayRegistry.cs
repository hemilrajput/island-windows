using System.Windows.Threading;
using Island.Core.Displays;

namespace Island.Desktop;

/// <summary>
/// Turns change hints into complete snapshots. Coalesces bursts, runs one scan at a time,
/// drops stale results and retries failures a bounded number of times. Dispatcher-owned.
/// </summary>
internal sealed class DisplayRegistry : IDisposable
{
    private static readonly TimeSpan[] RetryDelays =
        [TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1)];

    private readonly IDisplayProbe _probe;
    private readonly ChangeCoalescer _coalescer;
    private readonly TopologyTracker _tracker = new();
    private readonly DispatcherTimer _timer;
    private readonly CancellationTokenSource _stop = new();
    private bool _scanning;
    private bool _disposed;
    private int _failures;

    public DisplayRegistry(IDisplayProbe probe, Dispatcher dispatcher, TimeProvider clock)
    {
        _probe = probe;
        _coalescer = new ChangeCoalescer(clock);
        _timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher);
        _timer.Tick += OnTimer;
    }

    /// <summary>A scan failed, so surfaces cannot be trusted until the next update.</summary>
    public event Action? Unreliable;

    public event Action? Updated;

    /// <summary>A newer snapshot is on its way, so windows may be out of date.</summary>
    public bool IsPending => _tracker.Current.Generation != _tracker.RequestedGeneration;

    public Topology Current => _tracker.Current;

    public void Invalidate()
    {
        if (_disposed)
        {
            return;
        }

        _tracker.Invalidate();
        _failures = 0;
        Schedule(_coalescer.Signal());
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _stop.Cancel();
    }

    private void Schedule(TimeSpan delay)
    {
        _timer.Stop();
        _timer.Interval = delay;
        _timer.Start();
    }

    private async void OnTimer(object? sender, EventArgs e)
    {
        _timer.Stop();
        if (_scanning)
        {
            return; // The running scan reschedules when it sees a newer generation.
        }

        _scanning = true;
        _coalescer.Reset();
        long generation = _tracker.RequestedGeneration;
        Topology? snapshot = null;
        try
        {
            snapshot = await _probe.ReadAsync(generation, _stop.Token);
        }
        catch (OperationCanceledException) when (_disposed)
        {
            return;
        }
        catch (Exception)
        {
            // Any native failure means the same thing here: this snapshot cannot be trusted.
        }
        finally
        {
            _scanning = false;
        }

        if (_disposed)
        {
            return;
        }

        if (generation != _tracker.RequestedGeneration)
        {
            Schedule(_coalescer.Signal());
        }
        else if (snapshot is null)
        {
            Unreliable?.Invoke();
            Retry();
        }
        else if (_tracker.TryAccept(snapshot, out _))
        {
            Updated?.Invoke();
            if (!snapshot.Complete && generation == _tracker.RequestedGeneration)
            {
                Retry(); // Usable, but no display may show details until every output is identified.
            }
        }
    }

    private void Retry()
    {
        if (!_disposed && _failures < RetryDelays.Length)
        {
            Schedule(RetryDelays[_failures++]);
        }
    }
}
