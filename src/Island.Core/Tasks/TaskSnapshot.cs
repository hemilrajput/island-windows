using Island.Core.Presentation;

namespace Island.Core.Tasks;

/// <summary><see cref="Stale"/> means no update for a while; the real outcome is unknown.</summary>
public sealed record TaskItem(
    TaskKey Key, string Project, TaskActivity Activity, TaskState State,
    int? Progress, bool Unread, bool Stale, DateTimeOffset UpdatedAt)
{
    /// <summary>Each change of state so far, oldest first.</summary>
    public IReadOnlyList<TaskStep> Steps { get; init; } = [];

    public bool IsActive => State is TaskState.Running or TaskState.Waiting;
}

/// <summary>Immutable view shared by every display: waiting, then active, then recent outcomes.</summary>
public sealed record TaskSnapshot(long Version, IReadOnlyList<TaskItem> Items)
{
    public static TaskSnapshot Empty { get; } = new(0, []);

    /// <summary>Null until something ended.</summary>
    public TaskTotals? Totals { get; init; }

    /// <summary>A request for attention is obsolete once its task stops waiting. Outcomes stay true.</summary>
    public bool IsCurrent(TaskTransition transition) =>
        transition.Task.State != TaskState.Waiting
        || Items.Any(i => i.Key == transition.Task.Key && i.State == TaskState.Waiting && !i.Stale);

    /// <summary>The strip and the list agree, including after a failure is read or a request goes stale.</summary>
    public int ReviewCount { get; } = Items.Count(i => TaskGroups.Of(i) == TaskGroup.NeedsReview);

    public IslandStatus Status { get; } = new(
        Items.Count(i => i.State == TaskState.Running && !i.Stale),
        Items.Count(i => i.State == TaskState.Waiting && !i.Stale),
        Items.Count(i => i.Unread));
}
