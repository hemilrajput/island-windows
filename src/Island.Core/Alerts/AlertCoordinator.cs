using Island.Core.Displays;
using Island.Core.Tasks;

namespace Island.Core.Alerts;

/// <summary>
/// Allows one banner and at most one sound per accepted event across the whole workstation.
/// Not thread-safe; dispatcher-owned. The owner calls <see cref="Advance"/> when
/// <see cref="NextDeadline"/> elapses.
/// </summary>
public sealed class AlertCoordinator(
    TimeProvider clock, Func<RoutingSnapshot> readSnapshot, Func<TaskSnapshot> readTasks)
{
    public const int MaximumQueued = 3;
    public static readonly TimeSpan Freshness = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan BannerDuration = TimeSpan.FromSeconds(4);

    /// <summary>Age is how old the event already was when it was received.</summary>
    private sealed record Pending(
        TaskTransition Transition, Func<SurfaceId?> Source, long Received, TimeSpan Age, bool Retried);

    private sealed record Active(Pending Alert, RouteDecision Route, long? Shown);

    private readonly List<Pending> _queue = [];
    private Active? _active;

    /// <summary>Show this alert, then call <see cref="Confirm"/> after its first visible frame.</summary>
    public event Action<TaskTransition, RouteDecision>? Present;

    public event Action<SurfaceId>? Withdraw;

    /// <summary>Raised once per delivered alert. The owner applies the sound preference.</summary>
    public event Action? Delivered;

    public TimeSpan? NextDeadline => _active switch
    {
        null => null,
        { Shown: { } shown } => Remaining(shown, BannerDuration),
        _ => Remaining(_active.Alert.Received, Freshness - _active.Alert.Age),
    };

    /// <summary>The source is resolved again for each routing attempt, because its window may move or close.</summary>
    public void Submit(TaskTransition transition, Func<SurfaceId?>? source = null)
    {
        ArgumentNullException.ThrowIfNull(transition);
        TimeSpan age = clock.GetUtcNow() - transition.OccurredAt;
        if (!transition.Alerts || age > Freshness || !readTasks().IsCurrent(transition))
        {
            return;
        }

        // Nothing may pile up behind a lock or a game and burst out later.
        if (AlertRouter.Choose(null, readSnapshot()) is null)
        {
            return;
        }

        var alert = new Pending(
            transition, source ?? (() => null), clock.GetTimestamp(), age > TimeSpan.Zero ? age : TimeSpan.Zero, false);
        if (_active is null)
        {
            Start(alert);
        }
        else if (_queue.Count < MaximumQueued)
        {
            _queue.Add(alert); // Anything beyond this stays in the unread count only.
        }
    }

    /// <summary>
    /// Call after every task change, before submitting its alert. Drops requests for attention whose
    /// task has moved on, so a later wait of the same task is always a separate request.
    /// </summary>
    public void Revalidate()
    {
        TaskSnapshot tasks = readTasks();
        _queue.RemoveAll(p => !tasks.IsCurrent(p.Transition));
        if (_active is { } active && !tasks.IsCurrent(active.Alert.Transition))
        {
            _active = null;
            Withdraw?.Invoke(active.Route.Target);
            StartNext();
        }
    }

    public void Confirm(Guid eventId)
    {
        if (_active is { Shown: null } active && active.Alert.Transition.EventId == eventId)
        {
            _active = active with { Shown = clock.GetTimestamp() };
            Delivered?.Invoke();
        }
    }

    /// <summary>The display vanished or became ineligible.</summary>
    public void TargetLost(SurfaceId surface)
    {
        if (_active is not { } active || active.Route.Target != surface)
        {
            return;
        }

        _active = null;
        Withdraw?.Invoke(surface);
        if (active.Shown is null && !active.Alert.Retried && IsFresh(active.Alert))
        {
            Start(active.Alert with { Retried = true });
        }

        StartNext();
    }

    /// <summary>Lock, presentation hide or shutdown: forget everything without replaying it later.</summary>
    public void Clear()
    {
        _queue.Clear();
        if (_active is { } active)
        {
            _active = null;
            Withdraw?.Invoke(active.Route.Target);
        }
    }

    public void Advance()
    {
        if (_active is { } active && NextDeadline == TimeSpan.Zero)
        {
            _active = null;
            Withdraw?.Invoke(active.Route.Target);
        }

        StartNext();
    }

    private void StartNext()
    {
        while (_active is null && _queue.Count > 0)
        {
            Pending next = _queue[0];
            _queue.RemoveAt(0);
            if (IsFresh(next))
            {
                Start(next);
            }
        }
    }

    private void Start(Pending alert)
    {
        if (AlertRouter.Choose(alert.Source(), readSnapshot()) is { } route)
        {
            _active = new Active(alert, route, null); // Reserve before presenting, which may re-enter.
            Present?.Invoke(alert.Transition, route);
        }
    }

    private bool IsFresh(Pending alert) =>
        alert.Age + clock.GetElapsedTime(alert.Received) <= Freshness && readTasks().IsCurrent(alert.Transition);

    private TimeSpan Remaining(long since, TimeSpan total)
    {
        TimeSpan left = total - clock.GetElapsedTime(since);
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }
}
