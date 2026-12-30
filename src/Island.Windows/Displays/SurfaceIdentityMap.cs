using Island.Core.Displays;
using Island.Core.Geometry;

namespace Island.Windows.Displays;

/// <summary>One enumerated desktop rectangle plus the display targets that show it, if known.</summary>
internal sealed record RawMonitor(
    string GdiName, PixelRect Bounds, PixelRect Work, int Dpi, bool Primary, IReadOnlyList<string> Targets);

/// <summary>
/// Assigns session-only surface IDs. Known targets decide identity; the GDI name is used only as
/// short-lived evidence when the target lookup failed and the rectangle has not changed.
/// </summary>
internal sealed class SurfaceIdentityMap
{
    private sealed record Entry(SurfaceId Id, string? TargetKey, string GdiName, PixelRect Bounds);

    private List<Entry> _live = [];

    public IReadOnlyList<Surface> Assign(IReadOnlyList<RawMonitor> monitors)
    {
        var next = new List<Entry>();
        var surfaces = new List<Surface>();
        foreach (IGrouping<PixelRect, RawMonitor> group in monitors.GroupBy(m => m.Bounds))
        {
            // Identical rectangles cannot be addressed separately: show one generic island.
            RawMonitor monitor = group.OrderByDescending(m => m.Primary)
                .ThenBy(m => m.GdiName, StringComparer.OrdinalIgnoreCase).First();
            string[] targets = [.. group.SelectMany(m => m.Targets)
                .Select(t => t.ToUpperInvariant()).Distinct().Order(StringComparer.Ordinal)];
            string? key = targets.Length == 0 ? null : string.Join('\n', targets);

            Entry? match = _live.Find(e => !next.Exists(n => n.Id == e.Id) && (key is not null && e.TargetKey is not null
                ? e.TargetKey == key
                : e.Bounds == monitor.Bounds
                    && string.Equals(e.GdiName, monitor.GdiName, StringComparison.OrdinalIgnoreCase)));
            SurfaceId id = match?.Id ?? new SurfaceId(Guid.NewGuid());
            next.Add(new Entry(id, key ?? match?.TargetKey, monitor.GdiName, monitor.Bounds));

            // Saved profiles arrive with I-09. Until then every surface is unconfirmed and generic.
            surfaces.Add(new Surface(
                id, null, monitor.Bounds, monitor.Work, monitor.Dpi, monitor.Primary,
                IsClone: targets.Length > 1 || group.Count() > 1, IdentityConfirmed: false));
        }

        _live = next;
        return surfaces;
    }
}
