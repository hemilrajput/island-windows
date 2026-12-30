using System.Globalization;
using Island.Core.Presentation;

namespace Island.Core.Capture;

/// <summary>A colour as style sheets write it.</summary>
public static class ColorText
{
    public static string Hex(Rgb c) => string.Create(CultureInfo.InvariantCulture, $"#{c.R:X2}{c.G:X2}{c.B:X2}");

    /// <summary>Reads "#0078D4" and the short "#07d". Null for anything else.</summary>
    public static Rgb? Read(string? text)
    {
        string t = text?.Trim() ?? string.Empty;
        if (t.Length is not (4 or 7) || t[0] != '#' || !t.AsSpan(1).ContainsOnlyHex())
        {
            return null;
        }

        string six = t.Length == 7 ? t[1..] : string.Concat(t[1..].Select(c => new string(c, 2)));
        int value = int.Parse(six, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        return new Rgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    private static bool ContainsOnlyHex(this ReadOnlySpan<char> text) => !text.ContainsAnyExcept("0123456789abcdefABCDEF");

    public static string Rgb(Rgb c) => string.Create(CultureInfo.InvariantCulture, $"rgb({c.R}, {c.G}, {c.B})");

    public static string Hsl(Rgb c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double high = Math.Max(r, Math.Max(g, b)), low = Math.Min(r, Math.Min(g, b)), range = high - low;
        double light = (high + low) / 2;
        double saturation = range == 0 ? 0 : range / (1 - Math.Abs(2 * light - 1));
        double hue = range == 0 ? 0
            : high == r ? 60 * ((g - b) / range)
            : high == g ? 60 * ((b - r) / range + 2)
            : 60 * ((r - g) / range + 4);
        int degrees = ((int)Math.Round(hue, MidpointRounding.AwayFromZero) + 360) % 360;
        return string.Create(CultureInfo.InvariantCulture, $"hsl({degrees}, {Percent(saturation)}%, {Percent(light)}%)");
    }

    private static int Percent(double value) => (int)Math.Round(value * 100, MidpointRounding.AwayFromZero);
}
