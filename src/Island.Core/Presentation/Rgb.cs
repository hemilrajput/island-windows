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
