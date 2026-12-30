using Island.Core.Geometry;

namespace Island.Core.Looks;

/// <summary>How Windows lays a picture out. The values are the ones Windows uses.</summary>
public enum WallpaperPosition { Center, Tile, Stretch, Fit, Fill, Span }

/// <summary>A rectangle in picture pixels. It can be a fraction of a pixel wide.</summary>
public readonly record struct PictureRect(double X, double Y, double Width, double Height);

public static class WallpaperFit
{
    /// <summary>
    /// The piece of the picture behind an area of the screen, or null when some of that area shows the plain
    /// background colour or a repeated tile instead.
    /// </summary>
    /// <param name="screen">The display, or every display together when the picture spans them.</param>
    public static PictureRect? Behind(PixelRect area, PixelRect screen, int width, int height, WallpaperPosition position)
    {
        if (!area.IsValid || !screen.IsValid || width <= 0 || height <= 0)
        {
            return null;
        }

        double scaleX = (double)screen.Width / width, scaleY = (double)screen.Height / height;
        (scaleX, scaleY) = position switch
        {
            WallpaperPosition.Stretch => (scaleX, scaleY),
            WallpaperPosition.Fit => (Math.Min(scaleX, scaleY), Math.Min(scaleX, scaleY)),
            WallpaperPosition.Fill or WallpaperPosition.Span => (Math.Max(scaleX, scaleY), Math.Max(scaleX, scaleY)),
            _ => (1, 1),
        };

        // Tiles start in the corner. Everything else is centred.
        bool tile = position == WallpaperPosition.Tile;
        double left = tile ? screen.Left : screen.Left + (screen.Width - width * scaleX) / 2;
        double top = tile ? screen.Top : screen.Top + (screen.Height - height * scaleY) / 2;
        var piece = new PictureRect(
            (area.Left - left) / scaleX, (area.Top - top) / scaleY, area.Width / scaleX, area.Height / scaleY);

        const double Rounding = 0.01;
        return piece.X >= -Rounding && piece.Y >= -Rounding
            && piece.X + piece.Width <= width + Rounding && piece.Y + piece.Height <= height + Rounding ? piece : null;
    }
}
