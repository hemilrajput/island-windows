namespace Island.Core.Displays;

public readonly record struct DiagramRect(double X, double Y, double Width, double Height);

public static class Arrangement
{
    /// <summary>Scales the virtual desktop into a diagram, centred, with one scale for both axes.</summary>
    public static IReadOnlyList<DiagramRect> Fit(IReadOnlyList<Surface> screens, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(screens);
        if (screens.Count == 0 || !(width > 0) || !(height > 0))
        {
            return [];
        }

        double left = screens.Min(s => s.Bounds.Left), top = screens.Min(s => s.Bounds.Top);
        double totalWidth = screens.Max(s => s.Bounds.Right) - left;
        double totalHeight = screens.Max(s => s.Bounds.Bottom) - top;
        double scale = Math.Min(width / totalWidth, height / totalHeight);
        double marginX = (width - totalWidth * scale) / 2, marginY = (height - totalHeight * scale) / 2;
        return [.. screens.Select(s => new DiagramRect(
            marginX + (s.Bounds.Left - left) * scale, marginY + (s.Bounds.Top - top) * scale,
            s.Bounds.Width * scale, s.Bounds.Height * scale))];
    }
}
