using Island.Core.Geometry;

namespace Island.Core.Displays;

/// <summary>Where the overview sits on the desktop, or the strip over a full-screen app.</summary>
public enum WidgetCorner { None, TopLeft, TopRight, BottomLeft, BottomRight }

public static class WidgetPolicy
{
    public static readonly Dip Width = new(400);

    private static readonly Dip Margin = new(24), StripMargin = new(12);

    /// <summary>The widget's place in the work area, or null when the display is too small for it.</summary>
    public static PixelRect? Place(PixelRect work, int dpi, WidgetCorner corner, Dip height) =>
        Place(work, corner, Width.ToPixels(dpi), height.ToPixels(dpi), Margin.ToPixels(dpi));

    /// <summary>The place of the game strip on a whole display, because a full-screen app also covers the taskbar.</summary>
    public static PixelRect? PlaceStrip(PixelRect screen, int dpi, WidgetCorner corner, Dip width, Dip height) =>
        Place(screen, corner, width.ToPixels(dpi), height.ToPixels(dpi), StripMargin.ToPixels(dpi));

    private static PixelRect? Place(PixelRect work, WidgetCorner corner, long width, long tall, long margin)
    {
        if (corner == WidgetCorner.None || width <= 0 || tall <= 0 || width + (2 * margin) > work.Width || tall + (2 * margin) > work.Height)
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
