namespace Island.Core.Presentation;

/// <summary>
/// Makes a small picture from a large one, with sharper edges than the usual average. Pixels are four bytes, with the
/// colours already multiplied by the last one.
/// </summary>
public static class PictureScale
{
    private const double Reach = 3;

    /// <summary>The same pixels when it is not larger than asked.</summary>
    public static (byte[] Pixels, int Width, int Height) Reduce(byte[] pixels, int width, int height, int side)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(side, 1);
        int longest = Math.Max(width, height);
        if (longest <= side)
        {
            return (pixels, width, height);
        }

        int w = Math.Max(1, (int)Math.Round((double)width * side / longest)), h = Math.Max(1, (int)Math.Round((double)height * side / longest));
        (int First, double[] Shares)[] across = Shares(width, w), down = Shares(height, h);
        var rows = new double[w * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < w; x++)
            {
                (int first, double[] shares) = across[x];
                for (int i = 0; i < shares.Length; i++)
                {
                    int from = ((y * width) + first + i) * 4, to = ((y * w) + x) * 4;
                    for (int c = 0; c < 4; c++)
                    {
                        rows[to + c] += pixels[from + c] * shares[i];
                    }
                }
            }
        }

        var result = new byte[w * h * 4];
        Span<double> sum = stackalloc double[4];
        for (int y = 0; y < h; y++)
        {
            (int first, double[] shares) = down[y];
            for (int x = 0; x < w; x++)
            {
                sum.Clear();
                for (int i = 0; i < shares.Length; i++)
                {
                    int from = (((first + i) * w) + x) * 4;
                    for (int c = 0; c < 4; c++)
                    {
                        sum[c] += rows[from + c] * shares[i];
                    }
                }

                int to = ((y * w) + x) * 4;
                double alpha = Math.Clamp(Math.Round(sum[3]), 0, 255);
                for (int c = 0; c < 3; c++)
                {
                    result[to + c] = (byte)Math.Clamp(Math.Round(sum[c]), 0, alpha); // Never brighter than it is solid.
                }

                result[to + 3] = (byte)alpha;
            }
        }

        return (result, w, h);
    }

    /// <summary>How much of its square the picture fills, from 0 to 1. Windows puts an old small icon in the middle of an empty large one.</summary>
    public static double Filled(byte[] pixels, int width, int height)
    {
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (pixels[(((y * width) + x) * 4) + 3] > 8)
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                }
            }
        }

        return right < 0 ? 0 : (double)Math.Max(right - left + 1, bottom - top + 1) / Math.Max(width, height);
    }

    /// <summary>For each new pixel: the first old one it is made of, and the share of each.</summary>
    private static (int First, double[] Shares)[] Shares(int from, int to)
    {
        double step = (double)from / to;
        var all = new (int, double[])[to];
        for (int i = 0; i < to; i++)
        {
            double middle = (i + 0.5) * step;
            int first = Math.Max(0, (int)Math.Floor(middle - (Reach * step))), last = Math.Min(from - 1, (int)Math.Ceiling(middle + (Reach * step)) - 1);
            double[] shares = [.. Enumerable.Range(first, last - first + 1).Select(p => Lanczos((p + 0.5 - middle) / step))];
            double sum = shares.Sum();
            all[i] = (first, [.. shares.Select(s => s / sum)]);
        }

        return all;
    }

    private static double Lanczos(double x)
    {
        if (Math.Abs(x) < 1e-9)
        {
            return 1;
        }

        double p = Math.PI * x;
        return Math.Abs(x) >= Reach ? 0 : Reach * Math.Sin(p) * Math.Sin(p / Reach) / (p * p);
    }
}
