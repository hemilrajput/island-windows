using Island.Core.Displays;
using Island.Core.Geometry;

namespace Island.Core.Tests.Geometry;

public class PlacementPropertyTests
{
    private const int Cases = 20_000;

    [Fact]
    public void Result_is_inside_inset_work_area_and_repeatable()
    {
        var random = new Random(1);
        int placed = 0;
        for (int i = 0; i < Cases; i++)
        {
            (PixelRect work, int dpi, PanelSpec panel) = Next(random);
            PixelRect? result = PlacementPolicy.CalculateBounds(work, dpi, panel);
            Assert.Equal(result, PlacementPolicy.CalculateBounds(work, dpi, panel));
            if (result is not { } r)
            {
                continue;
            }

            placed++;
            int edge = (int)new Dip(8).ToPixels(dpi);
            var inset = new PixelRect(work.Left + edge, work.Top + edge, work.Right - edge, work.Bottom - edge);
            Assert.True(r.IsValid && inset.Contains(r), $"{work} @{dpi} {panel} -> {r}");
        }

        Assert.True(placed > Cases / 2, "The generator should mostly produce usable work areas.");
    }

    [Fact]
    public void Translating_the_work_area_translates_the_result()
    {
        var random = new Random(2);
        for (int i = 0; i < Cases; i++)
        {
            (PixelRect work, int dpi, PanelSpec panel) = Next(random);
            int dx = random.Next(-20_000, 20_001);
            int dy = random.Next(-20_000, 20_001);

            PixelRect? original = PlacementPolicy.CalculateBounds(work, dpi, panel);
            PixelRect? moved = PlacementPolicy.CalculateBounds(Move(work, dx, dy), dpi, panel);

            Assert.Equal(original is { } o ? Move(o, dx, dy) : null, moved);
        }
    }

    [Theory]
    [InlineData(37, 144, 56)]
    [InlineData(-37, 144, -56)]
    [InlineData(1, 144, 2)]
    [InlineData(-1, 144, -2)]
    [InlineData(1, 120, 1)]
    [InlineData(0, 192, 0)]
    public void Dip_conversion_rounds_halves_away_from_zero(int dip, int dpi, long expected) =>
        Assert.Equal(expected, new Dip(dip).ToPixels(dpi));

    [Theory]
    [InlineData(0)]
    [InlineData(-96)]
    public void Rejects_nonpositive_dpi(int dpi) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PlacementPolicy.CalculateBounds(new PixelRect(0, 0, 100, 100), dpi, PanelSpec.Compact));

    [Fact]
    public void Rejects_invalid_dimensions()
    {
        Assert.Throws<ArgumentException>(
            () => PlacementPolicy.CalculateBounds(new PixelRect(10, 0, 10, 100), 96, PanelSpec.Compact));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => PlacementPolicy.CalculateBounds(
                new PixelRect(0, 0, 1000, 1000), 96, PanelSpec.Compact with { Width = new Dip(0) }));
    }

    [Theory]
    [InlineData(296, 176, false)] // exactly 280 x 160 usable
    [InlineData(295, 176, true)]
    [InlineData(296, 175, true)]
    public void Small_surface_uses_task_window_but_keeps_compact(int width, int height, bool taskWindow)
    {
        var work = new PixelRect(0, 0, width, height);
        var screen = new Surface(new SurfaceId(Guid.NewGuid()), null, work, work, 96, true, false, false);

        Placement placement = new PlacementPolicy().Calculate(screen, PanelSpec.Compact);

        Assert.NotNull(placement.Bounds);
        Assert.Equal(taskWindow, placement.UseTaskWindow);
    }

    private static (PixelRect Work, int Dpi, PanelSpec Panel) Next(Random random)
    {
        int left = random.Next(-20_000, 20_001);
        int top = random.Next(-20_000, 20_001);
        var work = new PixelRect(left, top, left + random.Next(1, 8_000), top + random.Next(1, 8_000));
        var panel = new PanelSpec(
            new Dip(random.Next(120, 401)), new Dip(random.Next(32, 321)), (PanelAnchor)random.Next(5),
            new Dip(random.Next(-4096, 4097)), new Dip(random.Next(8, 241)));
        return (work, random.Next(96, 481), panel);
    }

    private static PixelRect Move(PixelRect r, int dx, int dy) =>
        new(r.Left + dx, r.Top + dy, r.Right + dx, r.Bottom + dy);
}
