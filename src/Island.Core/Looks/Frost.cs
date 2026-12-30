using Island.Core.Presentation;

namespace Island.Core.Looks;

/// <summary>
/// The colours behind a frosted island: the wallpaper without any detail, pulled toward the surface until every
/// text colour of the theme stays readable on it. It shows the wallpaper and never what other windows contain.
/// </summary>
public static class Frost
{
    public const int Width = 48, Height = 32;

    /// <summary>No dark spot is brighter and no pale spot dimmer, which leaves room for 4.5:1.</summary>
    public const double Brightest = 0.045, Dimmest = 0.8;

    private const int Columns = 5, Rows = 4;

    /// <summary>
    /// Opaque BGRA, <see cref="Width"/> by <see cref="Height"/>, meant to be stretched over the area. Null when the
    /// picture data does not match its size.
    /// </summary>
    /// <param name="piece">The part of the picture behind the island, or null to use the plain colour.</param>
    public static byte[]? Create(ReadOnlySpan<byte> bgra, int width, int height, PictureRect? piece, Rgb plain, Rgb surface)
    {
        var field = new (double R, double G, double B)[Columns * Rows];
        Array.Fill(field, (plain.R, plain.G, plain.B));
        if (piece is { } p)
        {
            if (width <= 0 || height <= 0 || bgra.Length < (long)width * height * 4)
            {
                return null;
            }

            for (int row = 0; row < Rows; row++)
            {
                for (int column = 0; column < Columns; column++)
                {
                    field[row * Columns + column] = Average(
                        bgra, width, height,
                        p.X + p.Width * column / Columns, p.X + p.Width * (column + 1) / Columns,
                        p.Y + p.Height * row / Rows, p.Y + p.Height * (row + 1) / Rows);
                }
            }
        }

        bool dark = surface.Luminance < 0.5;
        return SoftField.Stretch(field, Columns, Rows, Width, Height, Tone);

        Rgb Tone(double r, double g, double b, double x, double y)
        {
            // Dimming alone turns colours grey, so strengthen them first.
            double grey = 0.299 * r + 0.587 * g + 0.114 * b, strength = dark ? 1.5 : 1.25, share = dark ? 0.62 : 0.5;
            (r, g, b) = (grey + (r - grey) * strength, grey + (g - grey) * strength, grey + (b - grey) * strength);

            // Light falls on glass from above.
            double shine = dark ? 10 * (1 - y) * (1 - y) : 0;
            return SoftField.Limit(
                surface.R + (r - surface.R) * share + shine, surface.G + (g - surface.G) * share + shine,
                surface.B + (b - surface.B) * share + shine, surface, dark ? Brightest : Dimmest);
        }
    }

    private static (double R, double G, double B) Average(
        ReadOnlySpan<byte> bgra, int width, int height, double left, double right, double top, double bottom)
    {
        int x0 = Math.Clamp((int)left, 0, width - 1), x1 = Math.Clamp((int)Math.Ceiling(right), x0 + 1, width);
        int y0 = Math.Clamp((int)top, 0, height - 1), y1 = Math.Clamp((int)Math.Ceiling(bottom), y0 + 1, height);
        double r = 0, g = 0, b = 0;
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                int at = (y * width + x) * 4;
                (r, g, b) = (r + bgra[at + 2], g + bgra[at + 1], b + bgra[at]);
            }
        }

        double count = (double)(x1 - x0) * (y1 - y0);
        return (r / count, g / count, b / count);
    }
}
