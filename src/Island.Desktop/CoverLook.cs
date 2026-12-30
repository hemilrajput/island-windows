using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Island.Core.Presentation;

namespace Island.Desktop;

/// <summary>
/// The frozen brushes that give the Music page the mood of its cover. Worked out once for each cover and
/// surface, and only when the page is open. Lives exactly as long as the cover does.
/// </summary>
internal sealed class CoverLook
{
    private static readonly ConditionalWeakTable<ImageSource, Dictionary<Color, CoverLook?>> Known = [];

    private CoverLook(CoverTint tint, bool dark)
    {
        var image = BitmapSource.Create(
            CoverTint.Width, CoverTint.Height, 96, 96, PixelFormats.Bgra32, null, tint.Pixels, CoverTint.Width * 4);
        image.Freeze();
        var background = new ImageBrush(image) { Stretch = Stretch.Fill };
        background.Freeze();
        Background = background;

        // The fields differ from place to place, so what lies on them is see-through.
        byte ink = dark ? (byte)255 : (byte)0;
        SolidColorBrush Veil(double share) => Theme.Frozen(Color.FromArgb((byte)(share * 255), ink, ink, ink));
        Color accent = Opaque(tint.Accent);
        Border = Veil(0.14);
        Resources = new ResourceDictionary
        {
            ["Island.Secondary"] = Theme.Frozen(dark ? Color.FromRgb(0xDC, 0xE1, 0xE8) : Color.FromRgb(0x32, 0x39, 0x42)),
            ["Island.Active"] = Theme.Frozen(accent),
            ["Island.ActiveHover"] = Theme.Frozen(Blend(accent, dark ? Colors.White : Colors.Black, 0.2)),
            ["Island.ActivePressed"] = Theme.Frozen(Blend(accent, dark ? Colors.White : Colors.Black, 0.35)),
            ["Island.OnActive"] = Theme.Frozen(Opaque(tint.OnAccent)),
            ["Island.Edge"] = Veil(0.52),
            ["Island.EdgeHover"] = Veil(0.7),
            ["Island.Tile"] = dark ? Veil(0.07) : Theme.Frozen(Color.FromArgb(0x73, 255, 255, 255)),
            ["Island.TileEdge"] = Veil(0.08),
            ["Island.TileHover"] = Veil(0.08),
            ["Island.Fill"] = Veil(dark ? 0.13 : 0.08),
            ["Island.FillHover"] = Veil(dark ? 0.13 : 0.08),
            ["Island.FillPressed"] = Veil(0.06),
        };
    }

    public ImageBrush Background { get; }

    public Brush Border { get; }

    /// <summary>Replaces the theme's colours for everything inside the card.</summary>
    public ResourceDictionary Resources { get; }

    /// <summary>Null for a missing cover or one without real colour.</summary>
    public static CoverLook? For(ImageSource? cover, Color surface)
    {
        if (cover is not BitmapSource bitmap)
        {
            return null;
        }

        Dictionary<Color, CoverLook?> looks = Known.GetOrCreateValue(bitmap);
        if (!looks.TryGetValue(surface, out CoverLook? look))
        {
            looks[surface] = look = Create(bitmap, new Rgb(surface.R, surface.G, surface.B));
        }

        return look;
    }

    private static CoverLook? Create(BitmapSource bitmap, Rgb surface)
    {
        BitmapSource plain = bitmap.Format == PixelFormats.Bgra32 ? bitmap : new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        int stride = plain.PixelWidth * 4;
        var pixels = new byte[stride * plain.PixelHeight];
        plain.CopyPixels(pixels, stride, 0);
        return CoverTint.Create(pixels, plain.PixelWidth, plain.PixelHeight, stride, surface) is { } tint
            ? new CoverLook(tint, surface.Luminance < 0.5) : null;
    }

    private static Color Opaque(Rgb c) => Color.FromRgb(c.R, c.G, c.B);

    private static Color Blend(Color from, Color to, double share) => Color.FromRgb(
        (byte)(from.R + (to.R - from.R) * share), (byte)(from.G + (to.G - from.G) * share), (byte)(from.B + (to.B - from.B) * share));
}
