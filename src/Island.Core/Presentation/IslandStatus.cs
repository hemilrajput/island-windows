namespace Island.Core.Presentation;

/// <summary>Shared counts shown on every island. Contains nothing that identifies a project.</summary>
public sealed record IslandStatus(int Active, int Waiting, int Unread)
{
    public static IslandStatus Empty { get; } = new(0, 0, 0);

    /// <summary>Neutral text that is safe on unknown and mirrored displays.</summary>
    public string GenericText =>
        Waiting > 0 ? "Task needs attention"
        : Active == 1 ? "1 task active"
        : Active > 1 ? $"{Active} tasks active"
        : Unread > 0 ? "Task updated"
        : "No active tasks";
}
