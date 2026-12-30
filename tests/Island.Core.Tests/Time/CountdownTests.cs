using Island.Core.Time;

namespace Island.Core.Tests.Time;

public class CountdownTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, "5:00")]
    [InlineData(0.4, "5:00")]
    [InlineData(1, "4:59")]
    [InlineData(299.5, "0:01")]
    [InlineData(300, "0:00")]
    [InlineData(9999, "0:00")]
    public void Text_starts_full_and_reaches_zero_only_at_the_end(double seconds, string expected)
    {
        Countdown timer = Countdown.Start(TimeSpan.FromMinutes(5), Now);
        DateTimeOffset at = Now.AddSeconds(seconds);
        Assert.Equal(expected, timer.TextAt(at));
        Assert.Equal(expected == "0:00", timer.IsOverAt(at));
    }

    [Fact]
    public void Pause_keeps_the_time_left_and_resume_continues_it()
    {
        Countdown paused = Countdown.Start(TimeSpan.FromMinutes(5), Now).Pause(Now.AddMinutes(2));
        Assert.Equal("3:00", paused.TextAt(Now.AddHours(8)));
        Assert.Null(paused.NextChangeAt(Now)); // Nothing needs to tick.
        Countdown again = paused.Resume(Now.AddHours(8));
        Assert.Equal("2:30", again.TextAt(Now.AddHours(8).AddSeconds(30)));
        Assert.Equal(paused, paused.Pause(Now.AddHours(9)));
    }

    [Fact]
    public void Added_time_counts_from_what_is_left_and_stays_in_range()
    {
        Countdown timer = Countdown.Start(TimeSpan.FromMinutes(5), Now);
        Assert.Equal("9:00", timer.Add(TimeSpan.FromMinutes(5), Now.AddMinutes(1)).TextAt(Now.AddMinutes(1)));
        Assert.Equal("1:00", timer.Add(TimeSpan.FromMinutes(1), Now.AddMinutes(30)).TextAt(Now.AddMinutes(30)));
        Assert.Equal("24:00:00", timer.Add(TimeSpan.FromDays(9), Now).TextAt(Now));
        Assert.True(timer.Pause(Now).Add(TimeSpan.FromMinutes(1), Now).IsPaused);
    }

    [Fact]
    public void Ticks_land_exactly_on_each_new_second()
    {
        Countdown timer = Countdown.Start(TimeSpan.FromSeconds(3), Now);
        DateTimeOffset at = Now.AddMilliseconds(250);
        var seen = new List<string> { timer.TextAt(at) };
        while (timer.NextChangeAt(at) is { } wait)
        {
            Assert.InRange(wait, TimeSpan.FromTicks(1), TimeSpan.FromSeconds(1));
            at += wait;
            seen.Add(timer.TextAt(at + TimeSpan.FromTicks(1)));
        }

        Assert.Equal(["0:03", "0:02", "0:01", "0:00"], seen);
    }
}
