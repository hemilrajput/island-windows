using Island.Core.Presentation;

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

    public static string Detailed(TaskItem task, TaskWording wording = TaskWording.Names) =>
        wording == TaskWording.Neutral ? Generic(task) : $"{Subject(task, wording)} · {Describe(task)}";

    /// <summary>
    /// A coding tool by its own name, because Island never learns what its sessions are about. Other tasks have their
    /// project where names may appear, and otherwise the kind of work.
    /// </summary>
    public static string Subject(TaskItem task, TaskWording wording) => task switch
    {
        { Key.Source: TaskSource.ClaudeCode } => "Claude Code",
        { Key.Source: TaskSource.Codex } => "Codex",
        _ when wording == TaskWording.Names => task.Project,
        { Activity: TaskActivity.Test } => "Tests",
        { Activity: TaskActivity.Build } => "Build",
        _ => "Task",
    };

    /// <summary>
    /// What a notice says beside the symbol of the tool: the news, and below it one more thing worth knowing, which can
    /// be empty.
    /// </summary>
    public static (string Title, string Note) Notice(TaskItem task, TaskWording wording)
    {
        if (wording == TaskWording.Neutral)
        {
            return (Generic(task), string.Empty);
        }

        string spent = TaskTimeline.Spent(task, task.UpdatedAt);
        bool agent = task.Key.Source is TaskSource.ClaudeCode or TaskSource.Codex;
        return (Describe(task), task.State switch
        {
            _ when !agent => string.Join(" · ", new[] { wording == TaskWording.Names ? task.Project : string.Empty, spent }.Where(p => p.Length > 0)),
            TaskState.Waiting => "It waits until you reply",
            TaskState.Failed => spent.Length > 0 ? $"After {spent}" : string.Empty,
            TaskState.Finished => spent.Length > 0 ? $"It took {spent}" : "The answer is ready",
            _ => spent,
        });
    }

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
        { State: TaskState.Waiting, Key.Source: TaskSource.Codex or TaskSource.ClaudeCode } => "Needs your answer",
        { State: TaskState.Waiting } => "Review in original tool",
        { State: TaskState.Succeeded, Activity: TaskActivity.Test } => "Tests passed",
        { State: TaskState.Succeeded } => "Build passed",
        { State: TaskState.Failed, Activity: TaskActivity.Test } => "Tests failed",
        { State: TaskState.Failed, Activity: TaskActivity.Build } => "Build failed",
        { State: TaskState.Failed } => "Stopped with an error",
        { State: TaskState.Finished } => "Done",
        _ => "Cancelled",
    };

    private static string Percent(TaskItem task) => task.Progress is { } p ? $" {p}%" : string.Empty;
}
