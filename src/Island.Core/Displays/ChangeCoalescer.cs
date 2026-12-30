namespace Island.Core.Displays;

/// <summary>
/// Computes when a burst of change signals should trigger one scan: after a quiet period,
/// but never later than a maximum wait from the first signal.
/// </summary>
public sealed class ChangeCoalescer(TimeProvider clock)
{
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(150);
    public static readonly TimeSpan MaximumWait = TimeSpan.FromMilliseconds(750);

    private long? _firstSignal;

    /// <summary>Records a signal and returns how long to wait before scanning.</summary>
    public TimeSpan Signal()
    {
        long now = clock.GetTimestamp();
        _firstSignal ??= now;
        TimeSpan remaining = MaximumWait - clock.GetElapsedTime(_firstSignal.Value, now);
        return remaining <= TimeSpan.Zero ? TimeSpan.Zero : remaining < QuietPeriod ? remaining : QuietPeriod;
    }

    /// <summary>Call when the scan starts, so the next signal begins a new burst.</summary>
    public void Reset() => _firstSignal = null;
}
