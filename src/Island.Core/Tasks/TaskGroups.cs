namespace Island.Core.Tasks;

public enum TaskGroup { NeedsReview, Running, Recent }

public static class TaskGroups
{
    /// <summary>
    /// Review means someone should act: a live request, or a failure nobody has read. A task that went
    /// quiet is only recent, because its real state is unknown.
    /// </summary>
    public static TaskGroup Of(TaskItem task)
    {
        ArgumentNullException.ThrowIfNull(task);
        return task switch
        {
            { Stale: true } => TaskGroup.Recent,
            { State: TaskState.Waiting } or { State: TaskState.Failed, Unread: true } => TaskGroup.NeedsReview,
            { State: TaskState.Running } => TaskGroup.Running,
            _ => TaskGroup.Recent,
        };
    }

    /// <summary>Keeps the snapshot's order within each group.</summary>
    public static IReadOnlyList<TaskItem> Arrange(IEnumerable<TaskItem> tasks) => [.. tasks.OrderBy(Of)];

    public static string Title(TaskGroup group) => group switch
    {
        TaskGroup.NeedsReview => "Needs review",
        TaskGroup.Running => "Running",
        _ => "Recent",
    };
}
