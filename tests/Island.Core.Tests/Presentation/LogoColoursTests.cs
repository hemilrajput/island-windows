using Island.Core.Presentation;

namespace Island.Core.Tests.Presentation;

public class LogoColoursTests
{
    private static readonly Rgb Black = new(0, 0, 0), White = new(255, 255, 255);

    [Fact]
    public void Strong_colours_come_in_order_of_their_size()
    {
        IReadOnlyList<Rgb> found = Of(Black, (White, 40), (new Rgb(230, 30, 30), 30), (new Rgb(30, 200, 80), 20), (new Rgb(60, 120, 240), 10));
        Assert.Equal([new Rgb(230, 30, 30), new Rgb(30, 200, 80), new Rgb(60, 120, 240)], found);
    }

    [Fact]
    public void Grey_clear_and_tiny_parts_do_not_count()
    {
        Assert.Empty(Of(Black, (White, 60), (new Rgb(90, 90, 95), 40)));
        Assert.Empty(LogoColours.Of(new byte[400], 10, 10, 40, Black));
        Assert.Single(Of(Black, (White, 60), (new Rgb(230, 30, 30), 39), (new Rgb(30, 200, 80), 1)));
    }

    [Fact]
    public void Dark_and_pale_colours_can_still_be_seen()
    {
        Assert.All(Of(Black, (new Rgb(70, 10, 70), 100)), c => Assert.True(Rgb.Contrast(c, Black) >= 3));
        Assert.All(Of(White, (new Rgb(255, 240, 90), 100)), c => Assert.True(Rgb.Contrast(c, White) >= 3));
        Assert.Single(Of(White, (new Rgb(255, 240, 90), 100)));
    }

    [Fact]
    public void Never_more_than_four()
    {
        Rgb[] many = [new(255, 0, 0), new(255, 200, 0), new(0, 255, 0), new(0, 200, 255), new(0, 0, 255), new(255, 0, 255)];
        Assert.Equal(4, Of(Black, [.. many.Select(c => (c, 16))]).Count);
    }

    /// <summary>A 10 x 10 picture with this many pixels of each colour.</summary>
    private static IReadOnlyList<Rgb> Of(Rgb surface, params (Rgb Colour, int Count)[] parts)
    {
        var pixels = new byte[400];
        int at = 0;
        foreach ((Rgb colour, int count) in parts)
        {
            for (int i = 0; i < count; i++, at += 4)
            {
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (colour.B, colour.G, colour.R, 255);
            }
        }

        return LogoColours.Of(pixels, 10, 10, 40, surface);
    }
}
