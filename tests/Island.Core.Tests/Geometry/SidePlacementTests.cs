using System.Text;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;

namespace Island.Core.Tests.Geometry;

public class SidePlacementTests
{
    private static readonly PixelRect Tall = new(0, 0, 2560, 1552);

    [Theory]
    [InlineData(PanelAnchor.LeftSide)]
    [InlineData(PanelAnchor.RightSide)]
    public void Card_opens_downward_from_the_small_island(PanelAnchor side)
    {
        EffectiveDisplay display = Resolve(Tall, side);
        PixelRect small = Bounds(Tall, 96, display.Compact), card = Bounds(Tall, 96, display.Expanded(new Dip(300)));
        Assert.Equal(small.Top, card.Top);
        Assert.Equal(300, card.Height);
        Assert.Equal(small.Top, Bounds(Tall, 96, display.Banner).Top);
        Assert.Equal(side == PanelAnchor.LeftSide ? small.Left : small.Right, side == PanelAnchor.LeftSide ? card.Left : card.Right);
    }

    [Fact]
    public void Pages_of_different_heights_start_at_the_same_place_even_near_the_bottom()
    {
        var work = new PixelRect(0, 0, 1920, 1032);
        foreach (int offset in new[] { 0, 200, 4096 })
        {
            EffectiveDisplay display = Resolve(work, PanelAnchor.RightSide, offset); // 125%: the tallest page does not fit below the middle.
            PixelRect small = Bounds(work, 120, display.Compact);
            PixelRect[] pages = [.. new[] { 440, 600, 720 }.Select(h => Bounds(work, 120, display.Expanded(new Dip(h))))];
            if (offset == 0)
            {
                Assert.Single(pages.Select(p => p.Top).Distinct());
            }

            foreach (PixelRect page in pages.Append(Bounds(work, 120, display.Expanded(new Dip(120)))))
            {
                Assert.True(work.Contains(page));
                Assert.True(page.Top <= small.Top && page.Bottom >= small.Bottom); // Else the card would close under the pointer.
            }
        }
    }

    [Fact]
    public void Attached_island_touches_its_side_and_never_leaves_the_work_area()
    {
        var random = new Random(30);
        for (int i = 0; i < 2000; i++)
        {
            int left = random.Next(-5000, 5000), top = random.Next(-5000, 5000), dpi = random.Next(96, 289);
            var work = new PixelRect(left, top, left + random.Next(900, 5000), top + random.Next(300, 3000));
            PanelAnchor side = random.Next(2) == 0 ? PanelAnchor.LeftSide : PanelAnchor.RightSide;
            EffectiveDisplay display = Resolve(work, side, random.Next(-4096, 4097), attached: true);
            foreach (PanelSpec view in new[] { display.Compact, display.Banner, display.Expanded(new Dip(random.Next(1, 600))) })
            {
                PixelRect r = Bounds(work, dpi, view);
                Assert.True(work.Contains(r));
                Assert.Equal(side == PanelAnchor.LeftSide ? work.Left : work.Right, side == PanelAnchor.LeftSide ? r.Left : r.Right);
            }
        }
    }

    [Theory]
    [InlineData(PanelAnchor.Left, ScreenEdge.Top)]
    [InlineData(PanelAnchor.Center, ScreenEdge.Top)]
    [InlineData(PanelAnchor.LeftSide, ScreenEdge.Left)]
    [InlineData(PanelAnchor.RightSide, ScreenEdge.Right)]
    public void Only_an_attached_island_touches_an_edge(PanelAnchor anchor, ScreenEdge edge)
    {
        Assert.Equal(ScreenEdge.None, Resolve(Tall, anchor).Compact.Touches);
        EffectiveDisplay attached = Resolve(Tall, anchor, attached: true);
        Assert.All(new[] { attached.Compact, attached.Banner, attached.Largest }, p => Assert.Equal(edge, p.Touches));
    }

    [Fact]
    public void Side_and_roundness_survive_saving_and_are_written_only_when_used()
    {
        Assert.DoesNotContain("cornerRadiusDip", Text(IslandSettings.Default));
        IslandSettings settings = IslandSettings.Default with
        {
            CornerRadiusDip = 6, Defaults = new DisplayDefaults { Anchor = PanelAnchor.RightSide },
        };
        string json = Text(settings);
        Assert.Contains("\"rightSide\"", json);
        IslandSettings read = SettingsJson.Read(Encoding.UTF8.GetBytes(json)).Settings!;
        Assert.Equal((6, PanelAnchor.RightSide), (read.CornerRadiusDip, read.Defaults.Anchor));
        string tooRound = json.Replace("\"cornerRadiusDip\": 6", "\"cornerRadiusDip\": 19");
        Assert.NotEqual(json, tooRound);
        Assert.Null(SettingsJson.Read(Encoding.UTF8.GetBytes(tooRound)).Settings);
    }

    private static string Text(IslandSettings settings) => Encoding.UTF8.GetString(SettingsJson.Write(settings));

    private static PixelRect Bounds(PixelRect work, int dpi, PanelSpec panel) => PlacementPolicy.CalculateBounds(work, dpi, panel)!.Value;

    private static EffectiveDisplay Resolve(PixelRect work, PanelAnchor anchor, int offset = 0, bool attached = false) => DisplayPolicy.Resolve(
        new Surface(new SurfaceId(Guid.NewGuid()), null, work, work, 96, true, false, false),
        IslandSettings.Default with
        {
            Shape = attached ? IslandShape.Attached : IslandShape.Floating,
            Defaults = new DisplayDefaults { Anchor = anchor, OffsetXDip = offset },
        });
}
