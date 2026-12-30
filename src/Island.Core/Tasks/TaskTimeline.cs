namespace Island.Core.Tasks;

/// <summary>A task entered this state then.</summary>
public sealed record TaskStep(TaskState State, DateTimeOffset At);

/// <summary>A state and how long it lasted. Null for how something ended.</summary>
public sealed record TaskSpan(TaskState State, DateTimeOffset From, TimeSpan? Length);

/// <summary>What ended since Island started. Held in memory only.</summary>
public sealed record TaskTotals(DateTimeOffset Since, int Ended, TimeSpan Worked, TimeSpan Waited)
{
    public TaskTotals Add(TaskItem ended)
    {
        ArgumentNullException.ThrowIfNull(ended);
        return this with
        {
            Ended = Ended + 1,
            Worked = Worked + TaskTimeline.Time(ended, TaskState.Running, ended.UpdatedAt),
            Waited = Waited + TaskTimeline.Time(ended, TaskState.Waiting, ended.UpdatedAt),
        };
    }
}

/// <summary>When a task ran and when it waited for someone. Knows only states and times.</summary>
public static class TaskTimeline
{
    /// <summary>Later changes then count as part of the last step, except the end.</summary>
    public const int Maximum = 500;

    /// <summary>The same list when the state did not change.</summary>
    public static IReadOnlyList<TaskStep> Append(IReadOnlyList<TaskStep> steps, TaskState state, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(steps);
        bool goesOn = state is TaskState.Running or TaskState.Waiting;
        return steps.Count > 0 && (steps[^1].State == state || (goesOn && steps.Count >= Maximum)) ? steps : [.. steps, new TaskStep(state, at)];
    }

    /// <summary>In order. The last one of a task that goes on lasts until now.</summary>
    public static IReadOnlyList<TaskSpan> Spans(TaskItem task, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(task);
        IReadOnlyList<TaskStep> steps = task.Steps;
        return [.. steps.Select((s, i) => new TaskSpan(
            s.State, s.At,
            i < steps.Count - 1 ? Between(s.At, steps[i + 1].At) : task.IsActive ? Between(s.At, now) : null))];
    }

    public static TimeSpan Time(TaskItem task, TaskState state, DateTimeOffset now) =>
        Spans(task, now).Where(s => s.State == state).Aggregate(TimeSpan.Zero, (sum, s) => sum + (s.Length ?? TimeSpan.Zero));

    /// <summary>
    /// How long it took so far, such as "12 min, 5 min waiting". Seconds only once it ended, so rows do not change all
    /// the time. Empty when there is nothing worth saying.
    /// </summary>
    public static string Spent(TaskItem task, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(task);
        TimeSpan waited = Time(task, TaskState.Waiting, now), all = waited + Time(task, TaskState.Running, now);
        if (all < TimeSpan.FromMinutes(1) && (task.IsActive || all < TimeSpan.FromSeconds(1)))
        {
            return string.Empty;
        }

        return waited < TimeSpan.FromMinutes(1) ? Length(all) : $"{Length(all)}, {Length(waited)} waiting";
    }

    public static string Length(TimeSpan time) => time switch
    {
        { TotalMinutes: < 1 } => $"{(int)time.TotalSeconds} s",
        { TotalHours: < 1 } => $"{(int)time.TotalMinutes} min",
        { Minutes: 0 } => $"{(int)time.TotalHours} h",
        _ => $"{(int)time.TotalHours} h {time.Minutes} min",
    };

    /// <summary>One step in words, for a list where the time stands beside it.</summary>
    public static string Describe(TaskItem task, TaskState state)
    {
        ArgumentNullException.ThrowIfNull(task);
        return state == TaskState.Waiting ? "Waited for you" : TaskText.Describe(task with { State = state, Stale = false, Progress = null });
    }

    private static TimeSpan Between(DateTimeOffset from, DateTimeOffset to) =>
        to > from ? to - from : TimeSpan.Zero; // The clock of the PC can be set back.
}
