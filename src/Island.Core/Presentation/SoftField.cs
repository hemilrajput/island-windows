namespace Island.Core.Presentation;

/// <summary>A few colours melted into each other, for a background with no detail in it.</summary>
internal static class SoftField
{
    /// <summary>
    /// Opaque BGRA. A cubic B-spline never overshoots and leaves no edges or grid. <paramref name="tone"/> gets a
    /// colour with its place, both from 0 to 1, and decides the pixel.
    /// </summary>
    public static byte[] Stretch(
        (double R, double G, double B)[] field, int columns, int rows, int width, int height,
        Func<double, double, double, double, double, Rgb> tone)
    {
        var pixels = new byte[width * height * 4];
        Span<double> across = stackalloc double[4], down = stackalloc double[4];
        for (int y = 0; y < height; y++)
        {
            double v = (y + 0.5) * rows / height - 0.5;
            Weights(v - Math.Floor(v), down);
            for (int x = 0; x < width; x++)
            {
                double u = (x + 0.5) * columns / width - 0.5;
                Weights(u - Math.Floor(u), across);
                double r = 0, g = 0, b = 0;
                for (int j = 0; j < 4; j++)
                {
                    int row = Math.Clamp((int)Math.Floor(v) + j - 1, 0, rows - 1);
                    for (int i = 0; i < 4; i++)
                    {
                        (double R, double G, double B) c = field[row * columns + Math.Clamp((int)Math.Floor(u) + i - 1, 0, columns - 1)];
                        double w = across[i] * down[j];
                        (r, g, b) = (r + c.R * w, g + c.G * w, b + c.B * w);
                    }
                }

                Rgb pixel = tone(r, g, b, (x + 0.5) / width, (y + 0.5) / height);
                int at = (y * width + x) * 4;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (pixel.B, pixel.G, pixel.R, 255);
            }
        }

        return pixels;
    }

    /// <summary>
    /// The scrim: moves a colour toward the surface only as far as its brightness requires. On a dark surface the
    /// limit is the brightest luminance allowed, on a pale one the dimmest.
    /// </summary>
    public static Rgb Limit(double r, double g, double b, Rgb surface, double limit)
    {
        bool dark = surface.Luminance < 0.5;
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

        bool Fits(Rgb c) => dark ? c.Luminance <= limit : c.Luminance >= limit;

        Rgb Pixel(double share) => new(Mix(surface.R, r, share), Mix(surface.G, g, share), Mix(surface.B, b, share));

        static byte Mix(byte from, double to, double share) => (byte)Math.Round(Math.Clamp(from + (to - from) * share, 0, 255));
    }

    private static void Weights(double t, Span<double> w)
    {
        w[0] = (1 - t) * (1 - t) * (1 - t) / 6;
        w[1] = (3 * t * t * t - 6 * t * t + 4) / 6;
        w[2] = (-3 * t * t * t + 3 * t * t + 3 * t + 1) / 6;
        w[3] = t * t * t / 6;
    }
}
