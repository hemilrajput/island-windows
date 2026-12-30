using System.Windows;
using System.Windows.Media;

namespace Island.Desktop;

/// <summary>
/// Theme colours for content on a background that differs from place to place. Blocks and controls are see-through
/// instead of solid, so the background carries on behind them.
/// </summary>
internal static class Glass
{
    public static ResourceDictionary Colours(bool dark) => new()
    {
        ["Island.Secondary"] = Theme.Frozen(dark ? Color.FromRgb(0xDC, 0xE1, 0xE8) : Color.FromRgb(0x32, 0x39, 0x42)),
        ["Island.Edge"] = Veil(dark, 0.52),
        ["Island.EdgeHover"] = Veil(dark, 0.7),
        ["Island.Tile"] = dark ? Veil(dark, 0.07) : Theme.Frozen(Color.FromArgb(0x73, 255, 255, 255)),
        ["Island.TileEdge"] = Veil(dark, 0.13),
        ["Island.TileHover"] = Veil(dark, 0.08),
        ["Island.Fill"] = Veil(dark, dark ? 0.13 : 0.08),
        ["Island.FillHover"] = Veil(dark, dark ? 0.13 : 0.08),
        ["Island.FillPressed"] = Veil(dark, 0.06),
        ["Island.Track"] = Veil(dark, 0.16),
    };

    /// <summary>White over dark colours and black over pale ones.</summary>
    public static SolidColorBrush Veil(bool dark, double share)
    {
        byte ink = dark ? (byte)255 : (byte)0;
        return Theme.Frozen(Color.FromArgb((byte)(share * 255), ink, ink, ink));
    }

    /// <summary>An edge that catches light from above.</summary>
    public static Brush Rim(bool dark)
    {
        var rim = new LinearGradientBrush(
            dark ? Color.FromArgb(0x52, 255, 255, 255) : Color.FromArgb(0xD0, 255, 255, 255),
            dark ? Color.FromArgb(0x1C, 255, 255, 255) : Color.FromArgb(0x24, 0, 0, 0), 90);
        rim.Freeze();
        return rim;
    }
}
