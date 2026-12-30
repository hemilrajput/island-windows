namespace Island.Core.Displays;

/// <summary>
/// Holds the last accepted snapshot and drops scans older than the latest requested generation.
/// Not thread-safe: the owner calls it from a single thread (the dispatcher in the desktop app).
/// </summary>
public sealed class TopologyTracker
{
    public Topology Current { get; private set; } = Topology.Empty;

    public long RequestedGeneration { get; private set; }

    /// <summary>Invalidates every scan already in flight and returns the generation to scan for.</summary>
    public long Invalidate() => ++RequestedGeneration;

    /// <summary>Returns false, leaving state untouched, when the snapshot is stale.</summary>
    public bool TryAccept(Topology snapshot, out TopologyDiff? diff)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Generation != RequestedGeneration)
        {
            diff = null;
            return false;
        }

        diff = TopologyDiff.Between(Current, snapshot);
        Current = snapshot;
        return true;
    }
}
