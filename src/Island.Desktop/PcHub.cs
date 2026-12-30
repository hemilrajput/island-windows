using System.Windows.Threading;
using Island.Core.Pc;
using Island.Windows.Pc;

namespace Island.Desktop;

internal sealed record PcSources(Func<IPcWatcher> Watcher, Func<IPcSampler> Sampler);

/// <summary>
/// Battery, network and load for every display. Windows reports the first two. The load is measured only while
/// someone can see it, away from the dispatcher. The game strip needs only the load. Holds nothing while off.
/// Dispatcher-owned.
/// </summary>
internal sealed class PcHub(PcSources? sources, Dispatcher dispatcher) : IDisposable
{
    private static readonly TimeSpan First = TimeSpan.FromMilliseconds(400), Pause = TimeSpan.FromSeconds(2);

    private readonly HashSet<object> _viewers = [];
    private IPcWatcher? _watcher;
    private CancellationTokenSource? _sampling;
    private int _session;
    private bool _measures;

    /// <summary>The battery or the network changed, or the feature was switched.</summary>
    public event Action? Changed;

    public event Action? Sampled;

    public bool IsEnabled => _watcher is not null;

    public PcStatus Status { get; private set; } = PcStatus.Unknown;

    /// <summary>Null until the first measurement after someone started looking.</summary>
    public PcLoad? Load { get; private set; }

    internal bool IsSampling => _sampling is not null;

    public void Apply(bool enabled, bool strip = false)
    {
        if (sources is null)
        {
            return;
        }

        _measures = enabled || strip;
        if (IsEnabled == enabled)
        {
            Follow();
            return;
        }

        if (enabled)
        {
            _watcher = sources.Watcher();
            _watcher.Changed += OnChanged;
            _ = ReadAsync();
        }
        else
        {
            StopWatching();
            Status = PcStatus.Unknown;
        }

        Follow();
        Changed?.Invoke();
    }

    /// <summary>Says whether this view shows the load now.</summary>
    public void SetViewer(object viewer, bool looking)
    {
        if (looking ? _viewers.Add(viewer) : _viewers.Remove(viewer))
        {
            Follow();
        }
    }

    public void Dispose()
    {
        _measures = false;
        StopWatching();
        Follow();
    }

    private void StopWatching()
    {
        _session++;
        _watcher?.Dispose();
        _watcher = null;
    }

    private void Follow()
    {
        bool wanted = _measures && _viewers.Count > 0;
        if (wanted && _sampling is null)
        {
            _sampling = new CancellationTokenSource();
            _ = SampleAsync(sources!.Sampler, _sampling.Token);
        }
        else if (!wanted && _sampling is { } sampling)
        {
            _sampling = null;
            Load = null; // Old numbers would look like new ones next time.
            sampling.Cancel();
        }
    }

    private async Task SampleAsync(Func<IPcSampler> open, CancellationToken stop)
    {
        IPcSampler sampler = await Task.Run(open);
        try
        {
            for (TimeSpan wait = First; ; wait = Pause)
            {
                await Task.Delay(wait, stop);
                PcLoad load = await Task.Run(sampler.Read);
                stop.ThrowIfCancellationRequested();
                Load = load;
                Sampled?.Invoke();
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            await Task.Run(sampler.Dispose);
        }
    }

    private void OnChanged() => dispatcher.BeginInvoke(() => _ = ReadAsync());

    private async Task ReadAsync()
    {
        if (_watcher is not { } watcher)
        {
            return;
        }

        int session = ++_session;
        PcStatus next = await Task.Run(watcher.Read);
        if (session == _session && next != Status)
        {
            Status = next;
            Changed?.Invoke();
        }
    }
}
