using Island.Core.Presentation;

namespace Island.Core.Tests.Presentation;

public class CoverTintTests
{
    private const int Size = 96;
    private static readonly Rgb Dark = new(0x0B, 0x0D, 0x10), Light = new(0xF2, 0xF4, 0xF7);
    private static readonly Rgb White = new(255, 255, 255), Black = new(0, 0, 0);

    /// <summary>The words on the page, from the theme and from the desktop's colours for a tinted card.</summary>
    private static readonly Rgb[] OnDark = [new(0xF4, 0xF6, 0xF8), new(0xDC, 0xE1, 0xE8)], OnLight = [new(0x12, 0x16, 0x1B), new(0x32, 0x39, 0x42)];

    [Fact]
    public void Covers_without_colour_keep_the_plain_card()
    {
        foreach (Rgb surface in (Rgb[])[Dark, Light])
        {
            Assert.Null(Tint((_, _) => White, surface));
            Assert.Null(Tint((_, _) => Black, surface));
            Assert.Null(Tint((x, _) => new Rgb((byte)(x * 2), (byte)(x * 2), (byte)(x * 2)), surface));
            Assert.Null(Tint((x, y) => x < 6 && y < 6 ? new Rgb(255, 0, 0) : White, surface)); // A tiny logo is not a mood.
        }

        Assert.Null(CoverTint.Create([], 0, 0, 0, Dark));
        Assert.Null(CoverTint.Create(new byte[16], 4, 4, 16, Dark)); // Fewer pixels than it claims.
    }

    [Theory]
    [MemberData(nameof(Covers))]
    public void Text_stays_readable_on_every_cover(string name)
    {
        foreach ((Rgb surface, Rgb[] words) in ((Rgb, Rgb[])[])[(Dark, OnDark), (Light, OnLight)])
        {
            CoverTint tint = Assert.IsType<CoverTint>(Tint(Cover(name), surface));
            foreach (Rgb field in Fields(tint))
            {
                Assert.All(words, w => Assert.True(Rgb.Contrast(w, field) >= 4.5, $"{w} on {field}"));
                Assert.True(Rgb.Contrast(tint.Accent, field) >= 4.5, $"Accent {tint.Accent} on {field}");
            }

            Assert.True(Rgb.Contrast(tint.OnAccent, tint.Accent) >= 4.5);
        }
    }

    /// <summary>Dimming a pale cover as it is would give grey-brown.</summary>
    [Theory]
    [MemberData(nameof(Covers))]
    public void Fields_keep_a_clean_colour(string name)
    {
        CoverTint tint = Tint(Cover(name), Dark)!;
        double[] purity = [.. Fields(tint).Select(f => 1 - Math.Min(f.R, Math.Min(f.G, f.B)) / (double)Math.Max(f.R, Math.Max(f.G, f.B)))];
        Assert.True(purity.Average() > 0.5, $"{purity.Average():F2}");
    }

    [Fact]
    public void Padding_between_lines_is_not_read_as_colour()
    {
        const int stride = Size * 4 + 32;
        var pixels = new byte[stride * Size];
        Array.Fill(pixels, (byte)255);
        for (int y = 0; y < Size; y++)
        {
            pixels.AsSpan(y * stride + Size * 4, 32).Fill(0x40);
            pixels[y * stride + Size * 4] = 255;
        }

        Assert.Null(CoverTint.Create(pixels, Size, Size, stride, Dark));
    }

    public static TheoryData<string> Covers => ["neon", "pale", "sunset", "yellow", "noise", "half white"];

    private static Func<int, int, Rgb> Cover(string name) => name switch
    {
        "neon" => (x, y) => (x / 12 + y / 12) % 3 == 0 ? new Rgb(255, 0, 230) : (x + y) % 2 == 0 ? new Rgb(0, 255, 255) : new Rgb(57, 255, 20),
        "pale" => (x, _) => new Rgb(0xF3, (byte)(0xC8 + x / 8), 0xB4),
        "sunset" => (x, y) => new Rgb((byte)(255 - y), (byte)(120 - y / 2), (byte)(60 + x)),
        "yellow" => (_, _) => new Rgb(255, 240, 0),
        "noise" => (x, y) => new Rgb((byte)(x * 7919 + y * 104729), (byte)(x * 1299709 + y * 31), (byte)(x * 17 + y * 15485863)),
        _ => (x, _) => x < Size / 2 ? White : new Rgb(0, 90, 255),
    };

    private static IEnumerable<Rgb> Fields(CoverTint tint)
    {
        Assert.Equal(CoverTint.Width * CoverTint.Height * 4, tint.Pixels.Length);
        for (int i = 0; i < tint.Pixels.Length; i += 4)
        {
            Assert.Equal(255, tint.Pixels[i + 3]);
            yield return new Rgb(tint.Pixels[i + 2], tint.Pixels[i + 1], tint.Pixels[i]);
        }
    }

    private static CoverTint? Tint(Func<int, int, Rgb> cover, Rgb surface)
    {
        var pixels = new byte[Size * Size * 4];
        for (int i = 0; i < Size * Size; i++)
        {
            Rgb c = cover(i % Size, i / Size);
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = (c.B, c.G, c.R, 255);
        }

        return CoverTint.Create(pixels, Size, Size, Size * 4, surface);
    }
}
