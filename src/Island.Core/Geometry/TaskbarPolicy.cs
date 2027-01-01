using Island.Core.Displays;

namespace Island.Core.Geometry;

/// <summary>The taskbars of Windows and what is on them, in physical pixels.</summary>
/// <param name="Taken">The buttons. What they are is never read.</param>
public sealed record TaskbarLayout(IReadOnlyList<PixelRect> Bars, IReadOnlyList<PixelRect> Taken)
{
    public static TaskbarLayout Unknown { get; } = new([], []);

    /// <summary>Taskbars of Island's own, which already show the time and the network.</summary>
    public IReadOnlyList<PixelRect> Own { get; init; } = [];
}

/// <summary>A free part of a taskbar.</summary>
/// <param name="AtEnd">It lies after the buttons, so the island sits at its right end and the buttons can grow towards it.</param>
/// <param name="HasClock">The time is right beside it, so the island does not repeat it.</param>
public sealed record TaskbarRoom(PixelRect Area, bool AtEnd, bool HasClock = false);

/// <summary>Implements MULTI_MONITOR.md, "In the taskbar".</summary>
public static class TaskbarPolicy
{
    private static readonly Dip Edge = new(8), Around = new(4), MinimumWidth = new(96), MinimumHeight = new(28);
    private static readonly Dip Comfortable = new(232); // The small island with its signs, and a gap on both sides.

    /// <summary>The whole taskbar of a display. Null when it has none along the bottom, or one that hides by itself.</summary>
    public static PixelRect? FindStrip(Surface screen, TaskbarLayout layout)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(layout);
        (PixelRect all, PixelRect work) = (screen.Bounds, screen.Work);
        return all.Bottom > work.Bottom && layout.Bars.Any(b => b.Left < all.Right && b.Right > all.Left && b.Top < all.Bottom && b.Bottom > work.Bottom)
            ? new PixelRect(all.Left, work.Bottom, all.Right, all.Bottom) : null;
    }

    /// <summary>
    /// Null when the display has no taskbar along the bottom, when nothing is known about it or when it is full. The
    /// start of the taskbar comes first, because it stays free while apps come and go in the middle.
    /// </summary>
    public static TaskbarRoom? FindRoom(Surface screen, TaskbarLayout layout)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(layout);
        (PixelRect all, PixelRect work) = (screen.Bounds, screen.Work);
        if (FindStrip(screen, layout) is null)
        {
            return null;
        }

        PixelRect[] taken = [.. layout.Taken
            .Where(t => t.IsValid && t.Left < all.Right && t.Right > all.Left && t.Top < all.Bottom && t.Bottom > work.Bottom)
            .OrderBy(t => t.Left)];
        if (taken.Length == 0)
        {
            return null; // A taskbar always has a Start button, so it was not read.
        }

        bool clock = layout.Own.Any(o => o.Left < all.Right && o.Right > all.Left && o.Top < all.Bottom && o.Bottom > work.Bottom);
        PixelRect Part(int left, int right) => new(left, work.Bottom, right, all.Bottom);
        PixelRect first = Part(all.Left, Math.Max(all.Left, taken[0].Left));
        if (first.Width >= Comfortable.ToPixels(screen.Dpi))
        {
            return new TaskbarRoom(first, false, clock);
        }

        PixelRect widest = first;
        int end = taken[0].Right;
        foreach (PixelRect next in taken.Skip(1))
        {
            if (next.Left - (long)end > widest.Width)
            {
                widest = Part(end, next.Left);
            }

            end = Math.Max(end, next.Right);
        }

        if (all.Right - (long)end > widest.Width)
        {
            widest = Part(end, all.Right);
        }

        return widest.Width < (MinimumWidth.Value + 2L * Edge.Value) * screen.Dpi / Dip.BaseDpi ? null : new TaskbarRoom(widest, widest.Left > all.Left, clock);
    }

    /// <summary>The island on the taskbar, in the middle of its height. Null when the taskbar is too low.</summary>
    public static PixelRect? OnTaskbar(TaskbarRoom room, int dpi, PanelSpec panel)
    {
        ArgumentNullException.ThrowIfNull(room);
        ArgumentNullException.ThrowIfNull(panel);
        PixelRect area = room.Area;
        long edge = Edge.ToPixels(dpi);
        long width = Math.Min(panel.Width.ToPixels(dpi), area.Width - 2 * edge);
        long height = Math.Min(panel.Height.ToPixels(dpi), area.Height - 2 * Around.ToPixels(dpi));
        if (width < Math.Min(MinimumWidth.Value, panel.Width.Value) * (long)dpi / Dip.BaseDpi || height < MinimumHeight.ToPixels(dpi))
        {
            return null;
        }

        long least = area.Left + edge, most = area.Right - edge - width;
        long x = Math.Clamp((room.AtEnd ? most : least) + panel.OffsetX.ToPixels(dpi), least, most);
        long y = area.Top + (area.Height - height) / 2;
        return new PixelRect((int)x, (int)y, (int)(x + width), (int)(y + height));
    }

    /// <summary>A card or a tall banner right above the taskbar, in line with the small island on it.</summary>
    public static PixelRect? Above(PixelRect work, int dpi, PanelSpec panel, PixelRect small, bool atEnd)
    {
        if (PlacementPolicy.CalculateBounds(work, dpi, panel) is not { } card)
        {
            return null;
        }

        long edge = Edge.ToPixels(dpi);
        long x = Math.Clamp(atEnd ? small.Right - card.Width : small.Left, work.Left + edge, work.Right - edge - card.Width);
        return new PixelRect((int)x, card.Top, (int)(x + card.Width), card.Bottom);
    }
}
