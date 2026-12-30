namespace Island.Core.Presentation;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>Relative luminance as WCAG defines it.</summary>
    public double Luminance => 0.2126 * Linear(R) + 0.7152 * Linear(G) + 0.0722 * Linear(B);

    public static double Contrast(double a, double b) => (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

    public static double Contrast(Rgb a, Rgb b) => Contrast(a.Luminance, b.Luminance);

    private static double Linear(byte value)
    {
        double v = value / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }
}

/// <summary>
/// Soft colour fields and one accent taken from a cover. The fields are kept so dark (or so pale) that text
/// stays readable whatever the cover looks like. Pure and window-free.
/// </summary>
public sealed class CoverTint
{
    public const int Width = 64, Height = 32;

    /// <summary>No dark field is brighter and no pale field darker, which leaves room for 4.5:1.</summary>
    public const double Brightest = 0.06, Dimmest = 0.64;

    private const int Columns = 6, Rows = 4, Hues = 24, MinimumChroma = 36;

    private CoverTint(byte[] pixels, Rgb accent, Rgb onAccent) => (Pixels, Accent, OnAccent) = (pixels, accent, onAccent);

    /// <summary>Opaque BGRA, <see cref="Width"/> by <see cref="Height"/>, meant to be stretched.</summary>
    public byte[] Pixels { get; }

    /// <summary>At least 4.5:1 against every field.</summary>
    public Rgb Accent { get; }

    /// <summary>For a symbol on the accent, at least 4.5:1.</summary>
    public Rgb OnAccent { get; }

    /// <summary>Returns null for a cover without real colour, which should look like no cover at all.</summary>
    public static CoverTint? Create(ReadOnlySpan<byte> bgra, int width, int height, int stride, Rgb surface)
    {
        if (width <= 0 || height <= 0 || stride < width * 4 || bgra.Length < stride * (height - 1) + width * 4)
        {
            return null;
        }

        var cells = new (double R, double G, double B, double Count)[Columns * Rows];
        var hues = new (double R, double G, double B, double Weight)[Hues];
        int step = Math.Max(1, Math.Max(width, height) / 96), samples = 0, colourful = 0;
        for (int y = 0; y < height; y += step)
        {
            for (int x = 0; x < width; x += step)
            {
                int at = y * stride + x * 4;
                double alpha = bgra[at + 3] / 255.0;
                double b = bgra[at] * alpha, g = bgra[at + 1] * alpha, r = bgra[at + 2] * alpha;
                ref (double R, double G, double B, double Count) cell = ref cells[y * Rows / height * Columns + x * Columns / width];
                cell = (cell.R + r, cell.G + g, cell.B + b, cell.Count + 1);
                samples++;
                double chroma = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
                if (chroma >= MinimumChroma)
                {
                    colourful++;
                    ref (double R, double G, double B, double Weight) hue = ref hues[(int)(Hue(r, g, b) * Hues) % Hues];
                    hue = (hue.R + r * chroma, hue.G + g * chroma, hue.B + b * chroma, hue.Weight + chroma);
                }
            }
        }

        if (colourful * 50 < samples) // Under 2%: compression noise, or a tiny logo on a grey cover.
        {
            return null;
        }

        (double R, double G, double B, double Weight) top = hues.MaxBy(h => h.Weight);
        (double R, double G, double B) main = (top.R / top.Weight, top.G / top.Weight, top.B / top.Weight);
        bool dark = surface.Luminance < 0.5;
        double mood = Shade(Hue(main.R, main.G, main.B));
        (double, double, double)[] field = [.. cells.Select(c => Soften(c.Count == 0 ? main : (c.R / c.Count, c.G / c.Count, c.B / c.Count)))];
        byte[] pixels = Stretch(field, dark, surface);
        double worst = Worst(pixels, dark);
        Rgb accent = Readable(main, worst, dark);
        Rgb onAccent = dark ? new Rgb(0x0B, 0x0D, 0x10) : new Rgb(0xFF, 0xFF, 0xFF);
        return new CoverTint(pixels, accent, onAccent);

        (double, double, double) Soften((double R, double G, double B) c)
        {
            double chroma = Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B));
            double grey = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;

            // Dimming or fading a colour as it is gives mud. So keep only its hue and how bright it was, and let
            // parts without a clear hue of their own take the main one.
            double light = dark ? 0.012 + 0.04 * grey / 255 : 0.69 + 0.13 * grey / 255, own = Math.Clamp((chroma - 24) / 72, 0, 1);
            Rgb a = Clean(mood, light), b = Clean(Shade(Hue(c.R, c.G, c.B)), light);
            return (a.R + (b.R - a.R) * own, a.G + (b.G - a.G) * own, a.B + (b.B - a.B) * own);
        }

        double Shade(double hue) => dark ? Deep(hue) : hue;

        // Blue would need more than 0.42 to get this bright, and would glow.
        Rgb Clean(double hue, double luminance) => dark ? Rich(hue, 0.72, luminance, 0.42) : Rich(hue, 0.55, luminance, 1);
    }

    /// <summary>
    /// Dark orange and yellow look brown, and dark yellow-green looks olive. Real shadows lean to red and to
    /// green instead, so these hues do too.
    /// </summary>
    private static double Deep(double hue)
    {
        double degrees = hue * 360;
        return degrees switch
        {
            >= 12 and < 62 => 12 + (degrees - 12) * 0.12,
            >= 62 and < 150 => 140 + (degrees - 62) * 10 / 88,
            _ => degrees,
        } / 360;
    }

    /// <summary>The colour of this hue and saturation that has the given luminance, up to a lightness.</summary>
    private static Rgb Rich(double hue, double saturation, double luminance, double lightest)
    {
        double low = 0, high = lightest;
        for (int i = 0; i < 10; i++)
        {
            double middle = (low + high) / 2;
            (low, high) = FromHsl(hue, saturation, middle).Luminance < luminance ? (middle, high) : (low, middle);
        }

        return FromHsl(hue, saturation, low);
    }

    /// <summary>A cubic B-spline never overshoots and leaves no edges or grid.</summary>
    private static byte[] Stretch((double R, double G, double B)[] field, bool dark, Rgb surface)
    {
        var pixels = new byte[Width * Height * 4];
        Span<double> across = stackalloc double[4], down = stackalloc double[4];
        for (int y = 0; y < Height; y++)
        {
            double v = (y + 0.5) * Rows / Height - 0.5;
            Weights(v - Math.Floor(v), down);
            for (int x = 0; x < Width; x++)
            {
                double u = (x + 0.5) * Columns / Width - 0.5;
                Weights(u - Math.Floor(u), across);
                double r = 0, g = 0, b = 0;
                for (int j = 0; j < 4; j++)
                {
                    int row = Math.Clamp((int)Math.Floor(v) + j - 1, 0, Rows - 1);
                    for (int i = 0; i < 4; i++)
                    {
                        (double R, double G, double B) c = field[row * Columns + Math.Clamp((int)Math.Floor(u) + i - 1, 0, Columns - 1)];
                        double w = across[i] * down[j];
                        (r, g, b) = (r + c.R * w, g + c.G * w, b + c.B * w);
                    }
                }

                if (dark)
                {
                    // Strongest around the cover on the left, and deeper toward the far edges.
                    double dx = (x + 0.5) / Width - 0.22, dy = ((y + 0.5) / Height - 0.55) * 0.62;
                    double far = Math.Clamp(Math.Sqrt(dx * dx + dy * dy) / 0.8, 0, 1), keep = 1.12 - 0.5 * far * far * (3 - 2 * far);
                    (r, g, b) = (surface.R + (r - surface.R) * keep, surface.G + (g - surface.G) * keep, surface.B + (b - surface.B) * keep);
                }

                Rgb pixel = Limit(r, g, b, dark, surface);
                int at = (y * Width + x) * 4;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (pixel.B, pixel.G, pixel.R, 255);
            }
        }

        return pixels;
    }

    private static void Weights(double t, Span<double> w)
    {
        w[0] = (1 - t) * (1 - t) * (1 - t) / 6;
        w[1] = (3 * t * t * t - 6 * t * t + 4) / 6;
        w[2] = (-3 * t * t * t + 3 * t * t + 3 * t + 1) / 6;
        w[3] = t * t * t / 6;
    }

    /// <summary>The scrim: moves a colour toward the surface only as far as its brightness requires.</summary>
    private static Rgb Limit(double r, double g, double b, bool dark, Rgb surface)
    {
        if (Fits(Pixel(1)))
        {
            return Pixel(1);
        }

        double low = 0, high = 1;
        for (int i = 0; i < 10; i++)
        {
            double middle = (low + high) / 2;
            (low, high) = Fits(Pixel(middle)) ? (middle, high) : (low, middle);
        }

        return Pixel(low);

        bool Fits(Rgb c) => dark ? c.Luminance <= Brightest : c.Luminance >= Dimmest;

        Rgb Pixel(double share) => new(Mix(surface.R, r, share), Mix(surface.G, g, share), Mix(surface.B, b, share));

        static byte Mix(byte from, double to, double share) => (byte)Math.Round(Math.Clamp(from + (to - from) * share, 0, 255));
    }

    private static double Worst(byte[] pixels, bool dark)
    {
        double worst = dark ? 0 : 1;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            double l = new Rgb(pixels[i + 2], pixels[i + 1], pixels[i]).Luminance;
            worst = dark ? Math.Max(worst, l) : Math.Min(worst, l);
        }

        return worst;
    }

    /// <summary>Keeps the hue and changes only the lightness until the text is readable.</summary>
    private static Rgb Readable((double R, double G, double B) colour, double background, bool dark)
    {
        double max = Math.Max(colour.R, Math.Max(colour.G, colour.B)) / 255, min = Math.Min(colour.R, Math.Min(colour.G, colour.B)) / 255;
        double lightness = (max + min) / 2, spread = max - min;
        double saturation = spread / Math.Max(0.001, 1 - Math.Abs(2 * lightness - 1));
        double hue = Hue(colour.R, colour.G, colour.B);
        for (double l = dark ? Math.Max(lightness, 0.55) : Math.Min(lightness, 0.45); ; l += dark ? 0.01 : -0.01)
        {
            Rgb candidate = FromHsl(hue, Math.Clamp(saturation, 0.6, 1), Math.Clamp(l, 0, 1));
            // A little above 4.5, so rounding elsewhere cannot fall below it.
            if (l is <= 0 or >= 1 || Rgb.Contrast(candidate.Luminance, background) >= 4.6)
            {
                return candidate;
            }
        }
    }

    /// <summary>From 0 up to 1 around the colour wheel.</summary>
    private static double Hue(double r, double g, double b)
    {
        double max = Math.Max(r, Math.Max(g, b)), spread = max - Math.Min(r, Math.Min(g, b));
        double sixth = spread <= 0 ? 0 : max == r ? (g - b) / spread + (g < b ? 6 : 0) : max == g ? (b - r) / spread + 2 : (r - g) / spread + 4;
        return sixth / 6 % 1;
    }

    private static Rgb FromHsl(double hue, double saturation, double lightness)
    {
        return new Rgb(Channel(0), Channel(8), Channel(4));

        byte Channel(int n)
        {
            double k = (n + hue * 12) % 12;
            double value = lightness - saturation * Math.Min(lightness, 1 - lightness) * Math.Max(-1, Math.Min(k - 3, Math.Min(9 - k, 1)));
            return (byte)Math.Round(value * 255);
        }
    }
}
