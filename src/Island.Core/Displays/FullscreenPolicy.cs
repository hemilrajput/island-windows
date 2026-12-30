using Island.Core.Geometry;

namespace Island.Core.Displays;

/// <summary>A visible top-level window. <see cref="Frame"/> excludes invisible resize borders.</summary>
public readonly record struct DesktopWindow(PixelRect Frame, bool OrdinaryMaximized);

public static class FullscreenPolicy
{
    private const int Tolerance = 2;

    /// <summary>
    /// Finds surfaces occupied by a fullscreen window. Windows must be ordered topmost first. A normal
    /// window filling the work area hides anything fullscreen behind it, so the search stops there.
    /// </summary>
    public static IReadOnlySet<SurfaceId> FindOccupied(
        IReadOnlyList<DesktopWindow> windows, IReadOnlyList<Surface> screens)
    {
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(screens);
        var occupied = new HashSet<SurfaceId>();
        foreach (Surface screen in screens)
        {
            foreach (DesktopWindow window in windows)
            {
                if (!window.OrdinaryMaximized && Covers(window.Frame, screen.Bounds))
                {
                    occupied.Add(screen.Id);
                    break;
                }

                if (Covers(window.Frame, screen.Work))
                {
                    break;
                }
            }
        }

        return occupied;
    }

    private static bool Covers(PixelRect frame, PixelRect area) =>
        frame.Left <= (long)area.Left + Tolerance && frame.Top <= (long)area.Top + Tolerance
        && frame.Right >= (long)area.Right - Tolerance && frame.Bottom >= (long)area.Bottom - Tolerance;
}
