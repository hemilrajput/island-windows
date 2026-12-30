using Island.Core.Displays;

namespace Island.Core.Tests.Displays;

public class ChangeCoalescerTests
{
    private sealed class ManualClock : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => _now;

        public void Advance(int milliseconds) => _now += milliseconds;
    }

    [Fact]
    public void Fifty_changes_in_a_second_respect_quiet_period_and_maximum_wait()
    {
        var clock = new ManualClock();
        var coalescer = new ChangeCoalescer(clock);
        int scans = 0;
        long due = long.MaxValue;
        for (int i = 0; i < 50; i++)
        {
            due = clock.GetTimestamp() + (long)coalescer.Signal().TotalMilliseconds;
            clock.Advance(20);
            if (clock.GetTimestamp() >= due)
            {
                scans++;
                due = long.MaxValue;
                coalescer.Reset();
            }
        }

        Assert.Equal(1, scans);
        Assert.NotEqual(long.MaxValue, due); // one trailing scan remains scheduled
    }

    [Fact]
    public void Reset_starts_a_new_burst()
    {
        var clock = new ManualClock();
        var coalescer = new ChangeCoalescer(clock);
        Assert.Equal(ChangeCoalescer.QuietPeriod, coalescer.Signal());
        clock.Advance(700);
        Assert.Equal(TimeSpan.FromMilliseconds(50), coalescer.Signal());
        clock.Advance(100);
        Assert.Equal(TimeSpan.Zero, coalescer.Signal());
        coalescer.Reset();
        Assert.Equal(ChangeCoalescer.QuietPeriod, coalescer.Signal());
    }
}
