using System.Globalization;

namespace Island.Core.Time;

/// <summary>One countdown. It stores when it ends, so a slept PC or a late tick cannot make it drift.</summary>
public sealed record Countdown
{
    public static readonly TimeSpan Longest = TimeSpan.FromHours(24);

    private Countdown(DateTimeOffset? endsAt, TimeSpan left) => (EndsAt, Left) = (endsAt, left);

    /// <summary>Null while paused.</summary>
    public DateTimeOffset? EndsAt { get; }

    /// <summary>Time left when it was paused.</summary>
    private TimeSpan Left { get; }

    public bool IsPaused => EndsAt is null;

    public static Countdown Start(TimeSpan duration, DateTimeOffset now) => new(now + Limit(duration), default);

    public TimeSpan RemainingAt(DateTimeOffset now)
    {
        TimeSpan left = EndsAt is { } end ? end - now : Left;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    public bool IsOverAt(DateTimeOffset now) => RemainingAt(now) == TimeSpan.Zero;

    public Countdown Pause(DateTimeOffset now) => IsPaused ? this : new(null, RemainingAt(now));

    public Countdown Resume(DateTimeOffset now) => IsPaused ? new(now + Left, default) : this;

    public Countdown Add(TimeSpan extra, DateTimeOffset now)
    {
        TimeSpan left = Limit(RemainingAt(now) + extra);
        return IsPaused ? new(null, left) : new(now + left, default);
    }

    /// <summary>Rounded up, so it starts at the full time and shows 0:00 only when it is over.</summary>
    public string TextAt(DateTimeOffset now)
    {
        TimeSpan shown = TimeSpan.FromSeconds(Math.Ceiling(RemainingAt(now).TotalSeconds));
        return shown.TotalHours >= 1
            ? $"{(int)shown.TotalHours}:{shown.ToString(@"mm\:ss", CultureInfo.InvariantCulture)}"
            : $"{shown.Minutes}:{shown.Seconds:00}";
    }

    /// <summary>How long the text stays right. Null when nothing will change by itself.</summary>
    public TimeSpan? NextChangeAt(DateTimeOffset now)
    {
        TimeSpan left = RemainingAt(now);
        long part = left.Ticks % TimeSpan.TicksPerSecond;
        return IsPaused || left == TimeSpan.Zero ? null : TimeSpan.FromTicks(part == 0 ? TimeSpan.TicksPerSecond : part);
    }

    private static TimeSpan Limit(TimeSpan time) =>
        time < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : time > Longest ? Longest : time;
}
