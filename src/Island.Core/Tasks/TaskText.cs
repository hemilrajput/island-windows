namespace Island.Core.Tasks;

/// <summary>All task wording. The generic form must never identify a project, tool or outcome.</summary>
public static class TaskText
{
    public static string Generic(TaskItem task) => task switch
    {
        { Stale: true } => "Status unavailable",
        { State: TaskState.Running } => "Task active",
        { State: TaskState.Waiting or TaskState.Failed } => "Task needs attention",
        _ => "Task updated",
    };

    public static string Detailed(TaskItem task) => $"{task.Project} · {Describe(task)}";

    /// <summary>Coarse age, so rows do not change every second.</summary>
    public static string Age(TimeSpan age) => age switch
    {
        { TotalMinutes: < 1 } => "just now",
        { TotalHours: < 1 } => $"{(int)age.TotalMinutes} min ago",
        _ => $"{(int)age.TotalHours} h ago",
    };

    /// <summary>A symbol for each kind of state, so colour is never the only cue.</summary>
    public static string Symbol(TaskItem task) => task switch
    {
        { Stale: true } => "?",
        { State: TaskState.Waiting or TaskState.Failed } => "!",
        { State: TaskState.Running } => "…",
        { State: TaskState.Cancelled } => "–",
        _ => "✓",
    };

    /// <summary>What a task is doing or how it ended, without its project.</summary>
    public static string Describe(TaskItem task) => task switch
    {
        { Stale: true } => "Status unknown",
        { State: TaskState.Running, Activity: TaskActivity.Build } => "Building" + Percent(task),
        { State: TaskState.Running, Activity: TaskActivity.Test } => "Testing" + Percent(task),
        { State: TaskState.Running } => "Working",
        { State: TaskState.Waiting, Key.Source: TaskSource.Codex } => "Review in Codex",
        { State: TaskState.Waiting, Key.Source: TaskSource.ClaudeCode } => "Review in Claude Code",
        { State: TaskState.Waiting } => "Review in original tool",
        { State: TaskState.Succeeded, Activity: TaskActivity.Test } => "Tests passed",
        { State: TaskState.Succeeded } => "Build passed",
        { State: TaskState.Failed, Activity: TaskActivity.Test } => "Tests failed",
        { State: TaskState.Failed, Activity: TaskActivity.Build } => "Build failed",
        { State: TaskState.Failed } => "Stopped with an error",
        { State: TaskState.Finished } => "Response ready",
        _ => "Cancelled",
    };

    private static string Percent(TaskItem task) => task.Progress is { } p ? $" {p}%" : string.Empty;
}
