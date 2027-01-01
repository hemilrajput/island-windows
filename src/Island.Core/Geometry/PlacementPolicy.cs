using Island.Core.Displays;

namespace Island.Core.Geometry;

/// <summary>
/// Null <see cref="Bounds"/> means NoRoom. <see cref="UseTaskWindow"/> means the surface cannot hold
/// a usable expanded card, so the caller keeps the compact island and offers the task window.
/// </summary>
public sealed record Placement(PixelRect? Bounds, bool UseTaskWindow);

public interface IPlacementPolicy
{
    Placement Calculate(Surface screen, PanelSpec panel);
}

/// <summary>Implements the normative formula in MULTI_MONITOR.md section 3.</summary>
public sealed class PlacementPolicy : IPlacementPolicy
{
    private static readonly Dip Edge = new(8);
    private static readonly Dip MinimumWidth = new(96);
    private static readonly Dip MinimumHeight = new(28);
    private static readonly Dip ExpandedMinimumWidth = new(280);
    private static readonly Dip ExpandedMinimumHeight = new(160);

    public Placement Calculate(Surface screen, PanelSpec panel)
    {
        ArgumentNullException.ThrowIfNull(screen);
        return new Placement(
            CalculateBounds(screen.Work, screen.Dpi, panel),
            !FitsExpandedCard(screen.Work, screen.Dpi));
    }

    /// <summary>Returns null when the inset work area cannot hold a minimum island.</summary>
    public static PixelRect? CalculateBounds(PixelRect work, int dpi, PanelSpec panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        Validate(work, dpi);
        if (panel.Width.Value <= 0 || panel.Height.Value <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(panel), "Panel dimensions must be positive.");
        }

        long edge = Edge.ToPixels(dpi);
        long availableWidth = work.Width - 2 * edge;
        long availableHeight = work.Height - 2 * edge;
        if (availableWidth < MinimumWidth.ToPixels(dpi) || availableHeight < MinimumHeight.ToPixels(dpi))
        {
            return null;
        }

        long width = Math.Min(panel.Width.ToPixels(dpi), availableWidth);
        long height = Math.Min(panel.Height.ToPixels(dpi), availableHeight);
        long minX = work.Left + edge;
        long maxX = work.Right - edge - width;
        if (panel.OnSide)
        {
            return OnSide();
        }

        if (panel.InTaskbar)
        {
            // Above the taskbar. TaskbarPolicy lines it up with the small island, which lies on the taskbar itself.
            long start = Math.Clamp(minX + panel.OffsetX.ToPixels(dpi), minX, maxX), top = work.Bottom - edge - height;
            return new PixelRect((int)start, (int)top, (int)(start + width), (int)(top + height));
        }

        long anchorX = panel.Anchor switch
        {
            PanelAnchor.Left => minX,
            // Width never exceeds the work area, so integer division is a true floor here.
            PanelAnchor.Center => work.Left + (work.Width - width) / 2,
            PanelAnchor.Right => maxX,
            _ => throw new ArgumentOutOfRangeException(nameof(panel), panel.Anchor, "Unknown anchor."),
        };

        long x = Math.Clamp(anchorX + panel.OffsetX.ToPixels(dpi), minX, maxX);
        long y = panel.Attached ? work.Top : Math.Clamp(
            work.Top + panel.TopGap.ToPixels(dpi), work.Top + edge, work.Bottom - edge - height);
        return new PixelRect((int)x, (int)y, (int)(x + width), (int)(y + height));

        PixelRect OnSide()
        {
            bool left = panel.Anchor == PanelAnchor.LeftSide;
            long gap = panel.Attached ? 0 : panel.TopGap.ToPixels(dpi);
            long sideX = left ? work.Left + gap : work.Right - gap - width;
            if (!panel.Attached)
            {
                sideX = Math.Clamp(sideX, minX, maxX);
            }

            long rest = Math.Min((panel.RestHeight ?? panel.Height).ToPixels(dpi), availableHeight);
            long room = Math.Clamp((panel.RoomHeight ?? panel.Height).ToPixels(dpi), height, availableHeight);
            long centred = work.Top + (work.Height - rest) / 2 + panel.OffsetX.ToPixels(dpi);
            long small = Math.Clamp(centred, work.Top + edge, work.Bottom - edge - rest);
            // A short card that had to make room for the tallest one still covers the small island, and so the pointer.
            long sideY = Math.Max(Math.Clamp(centred, work.Top + edge, work.Bottom - edge - room), small + rest - height);
            return new PixelRect((int)sideX, (int)sideY, (int)(sideX + width), (int)(sideY + height));
        }
    }

    /// <summary>True when the usable area is at least 280 x 160 DIPs.</summary>
    public static bool FitsExpandedCard(PixelRect work, int dpi)
    {
        Validate(work, dpi);
        long edge = Edge.ToPixels(dpi);
        return work.Width - 2 * edge >= ExpandedMinimumWidth.ToPixels(dpi)
            && work.Height - 2 * edge >= ExpandedMinimumHeight.ToPixels(dpi);
    }

    private static void Validate(PixelRect work, int dpi)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        if (!work.IsValid)
        {
            throw new ArgumentException("Work area must have positive dimensions.", nameof(work));
        }
    }
}
