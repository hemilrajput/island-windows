namespace Island.Core.Tasks;

public enum ReduceResult { Accepted, Duplicate, Ignored, Invalid, Busy }

/// <summary>An accepted update. <see cref="Alerts"/> is false for progress and other quiet changes.</summary>
public sealed record TaskTransition(Guid EventId, TaskItem Task, bool Alerts, DateTimeOffset OccurredAt);

/// <summary>
/// Single writer for task state, held in memory only. Not thread-safe. Limits come from
/// INTEGRATIONS.md section 2.
/// </summary>
public sealed class TaskReducer(TimeProvider clock)
{
    public const int MaximumActive = 64;
    public const int MaximumRuns = 512;
    public const int MaximumOutcomes = 50;
    public const int MaximumEventIds = 2048;
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan Retention = TimeSpan.FromMinutes(10);

    private sealed record ActiveRun(TaskItem Item, long Sequence, long Received);

    private readonly Dictionary<TaskKey, ActiveRun> _active = [];
    private readonly List<TaskItem> _outcomes = []; // Newest first.
    private readonly ExpiringSet<TaskKey> _terminal = new(clock, Retention);
    private readonly ExpiringSet<Guid> _events = new(clock, Retention);
    private long _version;
    private TaskTotals _totals = new(clock.GetUtcNow(), 0, TimeSpan.Zero, TimeSpan.Zero);

    public TaskSnapshot Snapshot { get; private set; } = TaskSnapshot.Empty;

    public ReduceResult Apply(TaskReport report, out TaskTransition? transition)
    {
        ArgumentNullException.ThrowIfNull(report);
        transition = null;
        if (!report.IsValid(clock.GetUtcNow()))
        {
            return ReduceResult.Invalid;
        }

        _events.RemoveExpired();
        _terminal.RemoveExpired();
        if (_events.Contains(report.EventId))
        {
            return ReduceResult.Duplicate;
        }

        if (_terminal.Contains(report.Key))
        {
            return ReduceResult.Ignored; // The first terminal result wins.
        }

        if (_active.TryGetValue(report.Key, out ActiveRun? run))
        {
            if (report.Sequence <= run.Sequence
                || report.Project != run.Item.Project || report.Activity != run.Item.Activity)
            {
                return ReduceResult.Ignored;
            }
        }
        else if (!HasRoomFor(report))
        {
            return ReduceResult.Busy;
        }

        // Repeated waiting updates belong to one request for attention.
        bool alerts = report.State is TaskState.Succeeded or TaskState.Failed or TaskState.Finished
            || (report.State == TaskState.Waiting && run?.Item.State != TaskState.Waiting);
        var item = new TaskItem(
            report.Key, report.Project, report.Activity, report.State,
            report.State == TaskState.Running ? report.Progress ?? run?.Item.Progress : null,
            alerts || run?.Item.Unread == true, false, clock.GetUtcNow())
        {
            Steps = TaskTimeline.Append(run?.Item.Steps ?? [], report.State, clock.GetUtcNow()),
        };

        _events.Add(report.EventId);
        while (_events.Count > MaximumEventIds)
        {
            _events.RemoveOldest();
        }

        if (report.IsTerminal)
        {
            _active.Remove(report.Key);
            _terminal.Add(report.Key);
            _outcomes.Insert(0, item);
            _totals = _totals.Add(item);
            if (_outcomes.Count > MaximumOutcomes)
            {
                _outcomes.RemoveAt(MaximumOutcomes);
            }
        }
        else
        {
            _active[report.Key] = new ActiveRun(item, report.Sequence, clock.GetTimestamp());
        }

        Publish();
        transition = new TaskTransition(report.EventId, item, alerts, report.OccurredAt);
        return ReduceResult.Accepted;
    }

    /// <summary>Time until the next silent run becomes stale, or null when nothing is active.</summary>
    public TimeSpan? NextStale
    {
        get
        {
            TimeSpan? next = null;
            foreach (ActiveRun run in _active.Values.Where(r => !r.Item.Stale))
            {
                TimeSpan left = StaleAfter - clock.GetElapsedTime(run.Received);
                next = next is null || left < next ? left : next;
            }

            return next < TimeSpan.Zero ? TimeSpan.Zero : next;
        }
    }

    /// <summary>Marks silent runs as stale. Returns true when the snapshot changed.</summary>
    public bool MarkStale()
    {
        bool changed = false;
        foreach ((TaskKey key, ActiveRun run) in _active.ToArray())
        {
            if (!run.Item.Stale && clock.GetElapsedTime(run.Received) >= StaleAfter)
            {
                _active[key] = run with { Item = run.Item with { Stale = true } };
                changed = true;
            }
        }

        return changed && Publish();
    }

    /// <summary>The outcome can no longer be known. Keeps the row, without claiming success or failure.</summary>
    public bool MarkUncertain(TaskKey key) =>
        Edit(i => i.Key == key && i.IsActive && !i.Stale, i => i with { Stale = true });

    public bool MarkRead(TaskKey key) => Edit(i => i.Key == key && i.Unread, i => i with { Unread = false });

    /// <summary>Removes an outcome or a stale run. Live work cannot be dismissed.</summary>
    public bool Dismiss(TaskKey key)
    {
        bool removed = _outcomes.RemoveAll(i => i.Key == key) > 0
            || (_active.TryGetValue(key, out ActiveRun? run) && run.Item.Stale && _active.Remove(key));
        return removed && Publish();
    }

    private bool HasRoomFor(TaskReport report)
    {
        // Every admitted run already has a terminal slot, so a final result is never refused.
        if (_active.Count + _terminal.Count >= MaximumRuns)
        {
            return false;
        }

        if (report.IsTerminal || _active.Count < MaximumActive)
        {
            return true;
        }

        ActiveRun? abandoned = _active.Values.Where(r => r.Item.Stale).MinBy(r => r.Received);
        return abandoned is not null && _active.Remove(abandoned.Item.Key);
    }

    private bool Edit(Func<TaskItem, bool> filter, Func<TaskItem, TaskItem> edit)
    {
        bool changed = false;
        foreach ((TaskKey key, ActiveRun run) in _active.ToArray())
        {
            if (filter(run.Item))
            {
                _active[key] = run with { Item = edit(run.Item) };
                changed = true;
            }
        }

        for (int i = 0; i < _outcomes.Count; i++)
        {
            if (filter(_outcomes[i]))
            {
                _outcomes[i] = edit(_outcomes[i]);
                changed = true;
            }
        }

        return changed && Publish();
    }

    private bool Publish()
    {
        Snapshot = new TaskSnapshot(++_version,
        [
            .. _active.Values.Select(r => r.Item)
                .OrderBy(i => i.Stale ? 2 : i.State == TaskState.Waiting ? 0 : 1)
                .ThenByDescending(i => i.UpdatedAt).ThenBy(i => i.Key.RunId),
            .. _outcomes,
        ])
        {
            Totals = _totals.Ended > 0 ? _totals : null,
        };
        return true;
    }
}

/// <summary>Insertion-ordered set whose entries expire after a fixed time.</summary>
internal sealed class ExpiringSet<T>(TimeProvider clock, TimeSpan lifetime) where T : notnull
{
    private readonly HashSet<T> _items = [];
    private readonly Queue<(T Item, long Added)> _order = [];

    public int Count => _items.Count;

    public bool Contains(T item) => _items.Contains(item);

    public void Add(T item)
    {
        if (_items.Add(item))
        {
            _order.Enqueue((item, clock.GetTimestamp()));
        }
    }

    public void RemoveOldest() => _items.Remove(_order.Dequeue().Item);

    public void RemoveExpired()
    {
        while (_order.TryPeek(out var oldest) && clock.GetElapsedTime(oldest.Added) >= lifetime)
        {
            RemoveOldest();
        }
    }
}
