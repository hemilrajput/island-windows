using Island.Core.Looks;
using Island.Core.Presentation;

namespace Island.Core.Tests.Looks;

public class FrostTests
{
    private static readonly Rgb Dark = new(0x0B, 0x0D, 0x10), Light = new(0xF2, 0xF4, 0xF7);

    [Fact]
    public void Brightness_stays_within_its_limit_on_any_wallpaper()
    {
        var random = new Random(5);
        var picture = new byte[40 * 30 * 4];
        for (int i = 0; i < 200; i++)
        {
            random.NextBytes(picture);
            if (i % 2 == 0)
            {
                byte b = (byte)random.Next(256), g = (byte)random.Next(256), r = (byte)random.Next(256);
                for (int at = 0; at < picture.Length; at += 4)
                {
                    (picture[at], picture[at + 1], picture[at + 2]) = (b, g, r);
                }
            }

            foreach (Rgb surface in new[] { Dark, Light })
            {
                byte[] frost = Frost.Create(picture, 40, 30, new PictureRect(3.5, 0, 20.2, 11), default, surface)!;
                Assert.Equal(Frost.Width * Frost.Height * 4, frost.Length);
                foreach (Rgb c in Pixels(frost))
                {
                    Assert.True(surface == Dark ? c.Luminance <= Frost.Brightest : c.Luminance >= Frost.Dimmest);
                }
            }
        }
    }

    [Fact]
    public void Colour_follows_the_wallpaper_and_its_place()
    {
        var picture = new byte[100 * 10 * 4]; // Red on the left, blue on the right.
        for (int i = 0; i < 1000; i++)
        {
            picture[i * 4 + (i % 100 < 50 ? 2 : 0)] = 200;
        }

        Rgb[] all = Pixels(Frost.Create(picture, 100, 10, new PictureRect(0, 0, 100, 10), default, Dark)!);
        Assert.True(all[0].R > all[0].B + 20 && all[Frost.Width - 1].B > all[Frost.Width - 1].R + 20);
        Rgb[] right = Pixels(Frost.Create(picture, 100, 10, new PictureRect(60, 0, 40, 10), default, Dark)!);
        Assert.All(right, c => Assert.True(c.B > c.R));
    }

    [Fact]
    public void Plain_background_and_bad_data_are_handled()
    {
        Rgb[] plain = Pixels(Frost.Create([], 0, 0, null, new Rgb(0, 160, 0), Dark)!);
        Assert.All(plain, c => Assert.True(c.G > c.R && c.G > c.B));
        Assert.Null(Frost.Create(new byte[8], 100, 100, new PictureRect(0, 0, 10, 10), default, Dark));
        Assert.NotNull(Frost.Create(new byte[4], 1, 1, new PictureRect(-5, 9, 50, 50), default, Dark)); // Clamped.
    }

    private static Rgb[] Pixels(byte[] bgra) =>
        [.. Enumerable.Range(0, bgra.Length / 4).Select(i => new Rgb(bgra[i * 4 + 2], bgra[i * 4 + 1], bgra[i * 4]))];
}
