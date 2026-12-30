namespace Island.Core.Displays;

public static class ScreenChooser
{
    /// <summary>
    /// Foreground, then pointer, then primary, then leftmost, topmost and lowest ID. Null only when
    /// there are no candidates.
    /// </summary>
    public static Surface? ForegroundFirst(
        IEnumerable<Surface> candidates, SurfaceId? foreground, SurfaceId? pointer) =>
        candidates.OrderBy(s => s.Id == foreground ? 0 : s.Id == pointer ? 1 : s.Primary ? 2 : 3)
            .ThenBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).ThenBy(s => s.Id.Value)
            .FirstOrDefault();
}
