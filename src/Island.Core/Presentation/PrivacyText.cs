using Island.Core.Settings;

namespace Island.Core.Presentation;

/// <summary>How much a display says about a task.</summary>
public enum TaskWording
{
    /// <summary>That there is something, and nothing about it. For displays others may be watching.</summary>
    Neutral,

    /// <summary>What happens and in which tool, without the name of a project.</summary>
    States,

    Names,
}

/// <summary>Explains a restricted display. Contains nothing that identifies a project or a monitor.</summary>
public static class PrivacyText
{
    public static TaskWording WordingOf(PrivacyReason reason) => reason switch
    {
        PrivacyReason.None => TaskWording.Names,
        PrivacyReason.Unsaved or PrivacyReason.CountsOnly => TaskWording.States,
        _ => TaskWording.Neutral,
    };

    public static string Message(PrivacyReason reason) => reason switch
    {
        PrivacyReason.None => string.Empty,
        PrivacyReason.Unsaved => "This display hasn’t been saved. Only counts are visible.",
        PrivacyReason.CountsOnly => "Project details are off for this display.",
        PrivacyReason.Mirrored => "These screens share the same picture. Project details stay hidden.",
        _ => "Island can’t verify this display yet. Only counts are visible.",
    };

    /// <summary>What to do about it, for the settings window. Saving alone never reveals details.</summary>
    public static string NextStep(PrivacyReason reason) => reason switch
    {
        PrivacyReason.None => string.Empty,
        PrivacyReason.Unsaved => "To see project names here, save it, then set Project details to Show project names.",
        PrivacyReason.CountsOnly => "To see project names here, set Project details to Show project names.",
        PrivacyReason.Mirrored => "Press Win+P and choose Extend to use the screens separately.",
        _ => "Try Refresh displays. Two screens of the same model cannot be told apart.",
    };

    public static string Action(PrivacyReason reason) =>
        reason == PrivacyReason.Unsaved ? "Set up this display" : "Display settings";
}
