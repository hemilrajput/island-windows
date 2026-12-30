namespace Island.Core.Presentation;

/// <summary>The one thing the small island says.</summary>
public enum IslandSignal { Idle, Waiting, Due, Running, Countdown, Music }

public static class SmallIsland
{
    /// <summary>What needs an answer comes first, then what is going on, then what is only nice to see.</summary>
    public static IslandSignal Choose(IslandStatus status, bool isDue, bool isCounting, bool isPlaying)
    {
        ArgumentNullException.ThrowIfNull(status);
        return status.Waiting > 0 ? IslandSignal.Waiting
            : isDue ? IslandSignal.Due
            : status.Active > 0 ? IslandSignal.Running
            : isCounting ? IslandSignal.Countdown
            : isPlaying ? IslandSignal.Music
            : IslandSignal.Idle;
    }
}
