using Island.Core.Displays;

namespace Island.Core.Tests.Displays;

public class ChangeCoalescerTests
{
    [Fact]
    public void Fifty_changes_in_a_second_respect_quiet_period_and_maximum_wait()
    {
        var clock = new ManualClock();
        var coalescer = new ChangeCoalescer(clock);
        int scans = 0;
        long due = long.MaxValue;
        for (int i = 0; i < 50; i++)
        {
            due = clock.GetTimestamp() + coalescer.Signal().Ticks;
            clock.Advance(TimeSpan.FromMilliseconds(20));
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
        clock.Advance(TimeSpan.FromMilliseconds(700));
        Assert.Equal(TimeSpan.FromMilliseconds(50), coalescer.Signal());
        clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(TimeSpan.Zero, coalescer.Signal());
        coalescer.Reset();
        Assert.Equal(ChangeCoalescer.QuietPeriod, coalescer.Signal());
    }
}
