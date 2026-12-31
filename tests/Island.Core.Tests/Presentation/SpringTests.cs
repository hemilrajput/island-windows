using Island.Core.Geometry;
using Island.Core.Presentation;
using Island.Core.Settings;

namespace Island.Core.Tests.Presentation;

public class SpringTests
{
    [Fact]
    public void Spring_is_quick_goes_slightly_too_far_and_settles()
    {
        double[] way = [.. Enumerable.Range(0, 101).Select(i => Spring.At(i / 100.0))];
        Assert.Equal((0, 1), (way[0], way[^1]));
        Assert.True(way[30] > 0.7); // Most of the way in the first third.
        Assert.InRange(way.Max(), 1.005, 1 + Spring.Overshoot + 1e-9);
        Assert.InRange(Spring.Overshoot, 0.01, 0.02); // Low bounce.
        int top = Array.IndexOf(way, way.Max());
        Assert.Equal(way[..top].Order(), way[..top]); // One swing, without a stutter.
        Assert.All(way[90..], w => Assert.InRange(w, 0.995, 1.01));
        Assert.Equal((0, 1), (Spring.At(-1), Spring.At(2)));
    }

    [Theory]
    [InlineData(168, 216)]
    [InlineData(400, 448)]
    [InlineData(560, 580)] // Never wider than the card.
    public void Live_signs_get_a_little_more_room(int width, int expected)
    {
        var display = new EffectiveDisplay(true, PanelSpec.Compact with { Width = new Dip(width) }, PrivacyReason.None, FullscreenMode.Hide);
        Assert.Equal(new Dip(expected), display.Active.Width);
        Assert.Equal(display.Compact.Height, display.Active.Height);
    }
}
