using System.Windows.Threading;
using Island.Core.Agents;
using Island.Core.Geometry;
using Island.Core.Tasks;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>
/// The single task store shared by every window. Quiet updates are published at most four times
/// a second; everything else is published at once. Dispatcher-owned.
/// </summary>
internal sealed class TaskHub : IDisposable
{
    private readonly TaskReducer _reducer;
    private readonly TimeProvider _clock;
    private readonly AgentCorrelator _agents;
    private readonly Dictionary<TaskKey, SourceWindow> _sources = [];
    private readonly DispatcherTimer _publish;
    private readonly DispatcherTimer _stale;

    public TaskHub(TimeProvider clock, Dispatcher dispatcher)
    {
        _clock = clock;
        _reducer = new TaskReducer(clock);
        _agents = new AgentCorrelator(clock);
        _publish = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromMilliseconds(250) };
        _publish.Tick += (_, _) => Publish();
        _stale = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
        _stale.Tick += (_, _) =>
        {
            PublishIf(_reducer.MarkStale());
            ScheduleStale();
        };
    }

    public event Action<TaskSnapshot>? Changed;

    public event Action<TaskTransition>? Accepted;

    public TaskSnapshot Snapshot => _reducer.Snapshot;

    /// <summary>Due only when a silent run would become stale. Finished history needs no timer.</summary>
    internal bool HasTimer => _stale.IsEnabled || _publish.IsEnabled;

    public DateTimeOffset Now => _clock.GetUtcNow();

    public TimeZoneInfo Zone => _clock.LocalTimeZone;

    /// <summary>The source window must come from local observation, never from the report.</summary>
    public ReduceResult Report(TaskReport report, SourceWindow? source = null)
    {
        ReduceResult result = _reducer.Apply(report, out TaskTransition? transition);
        if (transition is null)
        {
            return result;
        }

        if (source is not null)
        {
            _sources[report.Key] = source;
        }

        if (transition.Alerts || report.IsTerminal)
        {
            Publish();
        }
        else
        {
            _publish.Start();
        }

        Accepted?.Invoke(transition);
        return result;
    }

    /// <summary>Returns false when every resulting report was refused for lack of room.</summary>
    public bool Report(AgentSignal signal, SourceWindow? source)
    {
        AgentUpdate update = _agents.Apply(signal);
        PublishIf(update.Uncertain.Count(_reducer.MarkUncertain) > 0);
        return update.Reports.Count(r => Report(r, source) == ReduceResult.Busy) == 0;
    }

    /// <summary>Reports a made-up failed test run, using the last active window as its origin.</summary>
    public void SendTest(SourceWindow? source) => Report(
        new TaskReport(
            Guid.NewGuid(), Guid.NewGuid(), 1, TaskSource.Synthetic, "example", TaskActivity.Test,
            TaskState.Failed, Now, ExitCode: 1),
        source);

    public bool CanOpen(TaskKey key) => _sources.TryGetValue(key, out SourceWindow? source) && source.IsAlive;

    public PixelRect? GetSourceMonitor(TaskKey key) => _sources.GetValueOrDefault(key)?.Monitor;

    public void Open(TaskKey key)
    {
        if (_sources.GetValueOrDefault(key)?.Activate() == true)
        {
            MarkRead(key);
        }
    }

    public void MarkRead(TaskKey key) => PublishIf(_reducer.MarkRead(key));

    public void MarkRead(IReadOnlyList<TaskKey> keys) => PublishIf(keys.Count(_reducer.MarkRead) > 0);

    public void Dismiss(TaskKey key) => PublishIf(_reducer.Dismiss(key));

    public void Dispose()
    {
        _publish.Stop();
        _stale.Stop();
        Changed = null;
        Accepted = null;
    }

    private void PublishIf(bool changed)
    {
        if (changed)
        {
            Publish();
        }
    }

    private void ScheduleStale()
    {
        _stale.Stop();
        if (_reducer.NextStale is { } due)
        {
            // The dispatcher clock can fire slightly early, so never spin on a zero delay.
            _stale.Interval = due + TimeSpan.FromMilliseconds(50);
            _stale.Start();
        }
    }

    private void Publish()
    {
        _publish.Stop();
        TaskSnapshot snapshot = _reducer.Snapshot;
        ScheduleStale();
        var live = snapshot.Items.Select(i => i.Key).ToHashSet();
        foreach (TaskKey key in _sources.Keys.Where(k => !live.Contains(k)).ToArray())
        {
            _sources.Remove(key);
        }

        Changed?.Invoke(snapshot);
    }
}
