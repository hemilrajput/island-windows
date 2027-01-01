using Island.Core.Presentation;

namespace Island.Core.Tests;

public class PictureScaleTests
{
    [Theory]
    [InlineData(256, 30)]
    [InlineData(96, 36)]
    [InlineData(48, 47)]
    public void Plain_picture_keeps_its_colour(int from, int to)
    {
        byte[] pixels = Fill(from, from, (_, _) => (40, 80, 120, 200));
        (byte[] small, int width, int height) = PictureScale.Reduce(pixels, from, from, to);
        Assert.Equal((to, to), (width, height));
        Assert.All(small.Chunk(4), p => Assert.Equal<byte>([40, 80, 120, 200], p));
    }

    [Fact]
    public void Colours_never_exceed_how_solid_the_pixel_is()
    {
        byte[] pixels = Fill(256, 256, (x, y) => (x / 20 + y / 20) % 2 == 0 ? (255, 255, 255, 255) : (0, 0, 0, 0));
        byte[] small = PictureScale.Reduce(pixels, 256, 256, 30).Pixels;
        Assert.All(small.Chunk(4), p => Assert.True(p[0] <= p[3] && p[1] <= p[3] && p[2] <= p[3]));
    }

    [Fact]
    public void Shape_is_kept_and_nothing_is_enlarged()
    {
        byte[] wide = Fill(200, 100, (_, _) => (1, 1, 1, 255));
        (_, int width, int height) = PictureScale.Reduce(wide, 200, 100, 30);
        Assert.Equal((30, 15), (width, height));
        Assert.Same(wide, PictureScale.Reduce(wide, 200, 100, 200).Pixels);
    }

    [Fact]
    public void Small_icon_in_a_large_empty_square_is_noticed()
    {
        Assert.Equal(0.1875, PictureScale.Filled(Fill(256, 256, (x, y) => x is >= 104 and < 152 && y is >= 104 and < 152 ? (9, 9, 9, 255) : (0, 0, 0, 0)), 256, 256));
        Assert.Equal(0, PictureScale.Filled(new byte[16], 2, 2));
    }

    private static byte[] Fill(int width, int height, Func<int, int, (int B, int G, int R, int A)> at)
    {
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            (int b, int g, int r, int a) = at(i % width, i / width);
            (pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 2], pixels[(i * 4) + 3]) = ((byte)b, (byte)g, (byte)r, (byte)a);
        }

        return pixels;
    }
}
