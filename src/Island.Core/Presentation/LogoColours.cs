namespace Island.Core.Presentation;

/// <summary>The few strong colours of an app's picture, the largest first.</summary>
public static class LogoColours
{
    public const int Most = 4;

    private const int Buckets = 24;

    /// <summary>Empty for a picture without real colour. Each one can be told from the surface.</summary>
    public static IReadOnlyList<Rgb> Of(ReadOnlySpan<byte> bgra, int width, int height, int stride, Rgb surface)
    {
        var sums = new (double R, double G, double B, double Weight)[Buckets];
        double all = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int at = (y * stride) + (x * 4);
                (double b, double g, double r) = (bgra[at], bgra[at + 1], bgra[at + 2]);
                double high = Math.Max(r, Math.Max(g, b)), spread = high - Math.Min(r, Math.Min(g, b));
                if (bgra[at + 3] < 128 || high < 60 || spread < high * 0.35)
                {
                    continue; // White, grey and black say nothing about an app.
                }

                double hue = high == r ? (g - b) / spread : high == g ? 2 + ((b - r) / spread) : 4 + ((r - g) / spread);
                int bucket = (int)Math.Floor((hue + 6) / 6 * Buckets) % Buckets;
                double weight = spread / 255;
                (double R, double G, double B, double Weight) sum = sums[bucket];
                sums[bucket] = (sum.R + (r * weight), sum.G + (g * weight), sum.B + (b * weight), sum.Weight + weight);
                all += weight;
            }
        }

        var chosen = new List<int>();
        foreach (int bucket in Enumerable.Range(0, Buckets).OrderByDescending(i => sums[i].Weight))
        {
            bool near = chosen.Any(c => Math.Min(Math.Abs(c - bucket), Buckets - Math.Abs(c - bucket)) < 2); // A shade of one that is there.
            if (chosen.Count < Most && !near && all > width * height * 0.005 && sums[bucket].Weight > all * 0.07)
            {
                chosen.Add(bucket);
            }
        }

        return [.. chosen.Select(i => Visible(sums[i].R / sums[i].Weight, sums[i].G / sums[i].Weight, sums[i].B / sums[i].Weight, surface))];
    }

    private static Rgb Visible(double r, double g, double b, Rgb surface)
    {
        double goal = surface.Luminance < 0.5 ? 255 : 0;
        for (double share = 0; ; share += 0.05)
        {
            var colour = new Rgb(Mix(r), Mix(g), Mix(b));
            if (share >= 1 || Rgb.Contrast(colour, surface) >= 3)
            {
                return colour;
            }

            byte Mix(double from) => (byte)Math.Round(from + ((goal - from) * Math.Min(share, 1)));
        }
    }
}
