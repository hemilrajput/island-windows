using Island.Core.Controls;

namespace Island.Core.Tests.Controls;

public class QuickControlsTests
{
    [Theory]
    [InlineData(0, 30, 100, 30)]
    [InlineData(20, 20, 80, 0)]
    [InlineData(20, 50, 80, 50)]
    [InlineData(20, 200, 80, 100)] // Outside its own range.
    [InlineData(0, 0, 0, null)]
    public void Monitor_range_becomes_percent(uint minimum, uint current, uint maximum, int? expected) =>
        Assert.Equal(expected, Levels.ToPercent(minimum, current, maximum));

    [Fact]
    public void Percent_survives_the_round_trip_and_stays_in_range()
    {
        for (int percent = 0; percent <= 100; percent++)
        {
            Assert.Equal(percent, Levels.ToPercent(10, Levels.FromPercent(10, percent, 210), 210));
        }

        Assert.Equal(80u, Levels.FromPercent(20, 500, 80));
        Assert.Equal(20u, Levels.FromPercent(20, -5, 80));
    }

    [Fact]
    public void Next_plan_goes_round_and_one_plan_offers_no_choice()
    {
        PowerPlan a = new(Guid.NewGuid(), "a", false), b = new(Guid.NewGuid(), "b", true);
        Assert.Equal(a, PowerPlan.Next([a, b]));
        Assert.Equal(b, PowerPlan.Next([a with { Active = true }, b with { Active = false }])! with { Active = true });
        Assert.Null(PowerPlan.Next([b]));
        Assert.Null(PowerPlan.Next([]));
    }
}
