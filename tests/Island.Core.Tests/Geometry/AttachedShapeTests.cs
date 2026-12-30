using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;

namespace Island.Core.Tests.Geometry;

public class AttachedShapeTests
{
    [Theory]
    [InlineData(0, 0, 1920, 1032, 96)]
    [InlineData(-2560, -300, 0, 1092, 144)] // Left of and above the primary display.
    [InlineData(0, 48, 1920, 1080, 120)] // The taskbar is at the top, so the island hangs from it.
    public void Attached_island_touches_the_top_and_keeps_its_place_sideways(int left, int top, int right, int bottom, int dpi)
    {
        var work = new PixelRect(left, top, right, bottom);
        PanelSpec floating = PanelSpec.Compact with { TopGap = new Dip(40), OffsetX = new Dip(-30) };
        PixelRect free = PlacementPolicy.CalculateBounds(work, dpi, floating)!.Value;
        PixelRect attached = PlacementPolicy.CalculateBounds(work, dpi, floating with { Attached = true })!.Value;
        Assert.Equal(top, attached.Top);
        Assert.Equal((free.Left, free.Right, free.Height), (attached.Left, attached.Right, attached.Height));
        Assert.True(work.Contains(attached));
    }

    [Fact]
    public void Every_view_of_a_display_follows_the_chosen_shape()
    {
        var bounds = new PixelRect(0, 0, 1920, 1080);
        var surface = new Surface(new SurfaceId(Guid.NewGuid()), null, bounds, bounds, 96, true, false, false);
        EffectiveDisplay display = DisplayPolicy.Resolve(surface, IslandSettings.Default with { Shape = IslandShape.Attached });
        Assert.True(display.Compact.Attached);
        Assert.True(display.Banner.Attached);
        Assert.False(DisplayPolicy.Resolve(surface, IslandSettings.Default).Compact.Attached);
    }
}
