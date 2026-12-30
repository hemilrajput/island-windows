using Island.Core.Presentation;

namespace Island.Core.Tasks;

/// <summary><see cref="Stale"/> means no update for a while; the real outcome is unknown.</summary>
public sealed record TaskItem(
    TaskKey Key, string Project, TaskActivity Activity, TaskState State,
    int? Progress, bool Unread, bool Stale, DateTimeOffset UpdatedAt)
{
    public bool IsActive => State is TaskState.Running or TaskState.Waiting;
}

/// <summary>Immutable view shared by every display: waiting, then active, then recent outcomes.</summary>
public sealed record TaskSnapshot(long Version, IReadOnlyList<TaskItem> Items)
{
    public static TaskSnapshot Empty { get; } = new(0, []);

    public IslandStatus Status { get; } = new(
        Items.Count(i => i.State == TaskState.Running && !i.Stale),
        Items.Count(i => i.State == TaskState.Waiting && !i.Stale),
        Items.Count(i => i.Unread));
}
