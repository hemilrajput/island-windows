using Island.Core.Displays;

namespace Island.Core.Capture;

public enum RecordingState { Idle, Starting, Recording, Saving }

/// <summary>What every display shows about a recording. There is at most one.</summary>
public sealed record RecordingStatus(RecordingState State, SurfaceId? Surface, TimeSpan Elapsed)
{
    public static RecordingStatus None { get; } = new(RecordingState.Idle, null, TimeSpan.Zero);

    /// <summary>From the moment it is asked for until the file is complete.</summary>
    public bool IsActive => State != RecordingState.Idle;

    public string Text => State switch
    {
        RecordingState.Idle => string.Empty,
        RecordingState.Starting => "Starting recording",
        RecordingState.Saving => "Saving recording",
        _ => $"Recording {Clock(Elapsed)}",
    };

    /// <summary>For places without room for words.</summary>
    public string Digits => State == RecordingState.Recording ? Clock(Elapsed) : "…";

    /// <summary>There is still something to stop.</summary>
    public bool CanStop => State is RecordingState.Starting or RecordingState.Recording;

    private static string Clock(TimeSpan time) => time.TotalHours >= 1
        ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : $"{time.Minutes}:{time.Seconds:00}";
}

public static class RecordingRules
{
    /// <summary>A forgotten recording ends itself.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromHours(2);

    /// <summary>Stop while there is still room to finish the file and for Windows to work.</summary>
    public const long SmallestFreeSpace = 1L << 30;

    /// <summary>H.264 needs even sides, so an odd last row or column is left out.</summary>
    public static (int Width, int Height) Size(int width, int height) => (width & ~1, height & ~1);

    /// <summary>About 8 Mbit/s for a 1080p display, between 2 and 40.</summary>
    public static uint Bitrate(int width, int height) => (uint)Math.Clamp((long)width * height * 4, 2_000_000, 40_000_000);
}
