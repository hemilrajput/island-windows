using System.Text.RegularExpressions;

namespace Island.Core.Tasks;

/// <summary>Synthetic never arrives over the wire; it is used by demos and tests.</summary>
public enum TaskSource { BuildCli, Codex, ClaudeCode, Synthetic }

public enum TaskActivity { Build, Test, AgentTurn }

public enum TaskState { Running, Waiting, Succeeded, Failed, Finished, Cancelled }

/// <summary>Identifies one command execution or agent turn.</summary>
public readonly record struct TaskKey(TaskSource Source, Guid RunId);

/// <summary>One status update. Field rules are owned by INTEGRATIONS.md section 1.</summary>
public sealed partial record TaskReport(
    Guid EventId, Guid RunId, long Sequence, TaskSource Source, string Project,
    TaskActivity Activity, TaskState State, DateTimeOffset OccurredAt, int? ExitCode = null, int? Progress = null)
{
    public static readonly TimeSpan MaximumAge = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan MaximumLead = TimeSpan.FromSeconds(30);

    public TaskKey Key => new(Source, RunId);

    public bool IsTerminal => State is not (TaskState.Running or TaskState.Waiting);

    public bool IsValid(DateTimeOffset now)
    {
        bool agent = Activity == TaskActivity.AgentTurn;
        bool sourceMatches = Source switch
        {
            TaskSource.BuildCli => !agent,
            TaskSource.Codex or TaskSource.ClaudeCode => agent,
            _ => true,
        };

        // An agent turn can only finish: a response says nothing about whether code works.
        bool stateMatches = State switch
        {
            TaskState.Succeeded => !agent && ExitCode == 0,
            TaskState.Failed => agent ? ExitCode is null : ExitCode is not null and not 0,
            TaskState.Finished => agent && ExitCode is null,
            _ => ExitCode is null,
        };
        bool progressMatches = Progress is null || (!agent && State == TaskState.Running && Progress is >= 0 and <= 100);
        return EventId != Guid.Empty && RunId != Guid.Empty && Sequence > 0
            && Alias().IsMatch(Project) && sourceMatches && stateMatches && progressMatches
            && OccurredAt <= now + MaximumLead && OccurredAt >= now - MaximumAge;
    }

    [GeneratedRegex(@"\A[a-zA-Z0-9_-]{1,32}\z")]
    private static partial Regex Alias();
}
