namespace Island.Core.Displays;

public sealed record RetainedSurface(Surface Previous, Surface Current)
{
    public bool Changed => Previous != Current;
}

/// <summary>Window work needed to move between snapshots. Apply removals, then retained, then additions.</summary>
public sealed record TopologyDiff(
    IReadOnlyList<Surface> Removed,
    IReadOnlyList<RetainedSurface> Retained,
    IReadOnlyList<Surface> Added)
{
    public bool IsEmpty => Removed.Count == 0 && Added.Count == 0 && Retained.All(r => !r.Changed);

    /// <summary>
    /// Compares by surface ID only. Output order is left, top, then ID, so enumeration order is irrelevant.
    /// </summary>
    public static TopologyDiff Between(Topology previous, Topology current)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);
        Dictionary<SurfaceId, Surface> before = Index(previous);
        Dictionary<SurfaceId, Surface> after = Index(current);

        return new TopologyDiff(
            Sort(before.Values.Where(s => !after.ContainsKey(s.Id))),
            [.. Sort(after.Values.Where(s => before.ContainsKey(s.Id)))
                .Select(s => new RetainedSurface(before[s.Id], s))],
            Sort(after.Values.Where(s => !before.ContainsKey(s.Id))));
    }

    private static Dictionary<SurfaceId, Surface> Index(Topology topology)
    {
        var result = new Dictionary<SurfaceId, Surface>();
        foreach (Surface surface in topology.Screens)
        {
            if (!result.TryAdd(surface.Id, surface))
            {
                throw new ArgumentException("A snapshot contains a duplicate surface ID.", nameof(topology));
            }
        }

        return result;
    }

    private static List<Surface> Sort(IEnumerable<Surface> surfaces) =>
        [.. surfaces.OrderBy(s => s.Bounds.Left).ThenBy(s => s.Bounds.Top).ThenBy(s => s.Id.Value)];
}
