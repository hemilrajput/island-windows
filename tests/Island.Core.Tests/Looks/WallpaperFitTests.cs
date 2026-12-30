using Island.Core.Geometry;
using Island.Core.Looks;

namespace Island.Core.Tests.Looks;

public class WallpaperFitTests
{
    private static readonly PixelRect Screen = new(1920, 0, 3840, 1080);
    private static readonly PixelRect Card = new(2690, 10, 3070, 330);

    [Theory]
    [InlineData(WallpaperPosition.Fill, 1920, 1080, 770, 10, 380, 320)]
    [InlineData(WallpaperPosition.Fill, 3840, 2160, 1540, 20, 760, 640)]
    [InlineData(WallpaperPosition.Fill, 3840, 1080, 1730, 10, 380, 320)] // Wider picture: the sides are cut off.
    [InlineData(WallpaperPosition.Stretch, 960, 1080, 385, 10, 190, 320)]
    [InlineData(WallpaperPosition.Fit, 1920, 1080, 770, 10, 380, 320)]
    [InlineData(WallpaperPosition.Center, 3840, 2160, 1730, 550, 380, 320)]
    [InlineData(WallpaperPosition.Tile, 1200, 600, 770, 10, 380, 320)]
    public void Finds_the_piece_behind_the_card(
        WallpaperPosition position, int width, int height, double x, double y, double w, double h) =>
        Assert.Equal(new PictureRect(x, y, w, h), WallpaperFit.Behind(Card, Screen, width, height, position));

    [Theory]
    [InlineData(WallpaperPosition.Center, 800, 600)] // Too small to reach the top edge.
    [InlineData(WallpaperPosition.Fit, 1920, 400)] // A band above the picture.
    [InlineData(WallpaperPosition.Tile, 1000, 600)] // The card crosses into the next tile.
    [InlineData(WallpaperPosition.Fill, 0, 0)]
    public void Gives_up_when_the_picture_does_not_cover_the_card(WallpaperPosition position, int width, int height) =>
        Assert.Null(WallpaperFit.Behind(Card, Screen, width, height, position));

    [Fact]
    public void Spanned_picture_uses_every_display_together()
    {
        var all = new PixelRect(-1920, 0, 1920, 1080);
        var card = new PixelRect(-1150, 8, -770, 328);
        Assert.Equal(
            new PictureRect(770, 8, 380, 320), WallpaperFit.Behind(card, all, 3840, 1080, WallpaperPosition.Span));
    }

    [Fact]
    public void Card_at_the_very_edge_of_the_screen_still_counts() =>
        Assert.NotNull(WallpaperFit.Behind(
            new PixelRect(0, 0, 1366, 300), new PixelRect(0, 0, 1366, 768), 5120, 2880, WallpaperPosition.Fill));
}
