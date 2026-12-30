using Island.Core.Geometry;

namespace Island.Core.Displays;

/// <summary>Where the overview sits on the desktop of each display.</summary>
public enum WidgetCorner { None, TopLeft, TopRight, BottomLeft, BottomRight }

public static class WidgetPolicy
{
    public static readonly Dip Width = new(400);

    private static readonly Dip Margin = new(24);

    /// <summary>The widget's place in the work area, or null when the display is too small for it.</summary>
    public static PixelRect? Place(PixelRect work, int dpi, WidgetCorner corner, Dip height)
    {
        long width = Width.ToPixels(dpi), tall = height.ToPixels(dpi), margin = Margin.ToPixels(dpi);
        if (corner == WidgetCorner.None || tall <= 0 || width + (2 * margin) > work.Width || tall + (2 * margin) > work.Height)
        {
            return null;
        }

        long left = corner is WidgetCorner.TopLeft or WidgetCorner.BottomLeft ? work.Left + margin : work.Right - margin - width;
        long top = corner is WidgetCorner.TopLeft or WidgetCorner.TopRight ? work.Top + margin : work.Bottom - margin - tall;
        return new PixelRect((int)left, (int)top, (int)(left + width), (int)(top + tall));
    }

    /// <summary>
    /// Whether one window hides all of it. Several windows that only hide it together count as not covering, which costs
    /// a little work and never leaves the widget still while someone can see a part of it.
    /// </summary>
    public static bool IsCovered(PixelRect widget, IReadOnlyList<DesktopWindow> windows)
    {
        ArgumentNullException.ThrowIfNull(windows);
        return windows.Any(w => w.Frame.Left <= widget.Left && w.Frame.Top <= widget.Top
            && w.Frame.Right >= widget.Right && w.Frame.Bottom >= widget.Bottom);
    }
}
