namespace Island.Core.Tests;

internal sealed class ManualClock : TimeProvider
{
    private TimeSpan _elapsed;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => _elapsed.Ticks;

    public override DateTimeOffset GetUtcNow() => new DateTimeOffset(2026, 12, 30, 9, 0, 0, TimeSpan.Zero) + _elapsed;

    public void Advance(TimeSpan time) => _elapsed += time;
}
