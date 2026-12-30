namespace Island.Windows.Displays;

/// <summary>One active display path. The GDI name is null when Windows could not report it.</summary>
internal sealed record RawPath(ulong Adapter, uint SourceId, string? GdiName, RawTarget Target);

/// <summary>
/// Groups paths by the source they show before using any name, so a mirrored output still counts
/// when only one of its paths can be named.
/// </summary>
internal sealed record TargetMap(ILookup<string, RawTarget> Targets, bool Complete)
{
    public static TargetMap Create(IEnumerable<RawPath> paths)
    {
        bool complete = true;
        var pairs = new List<(string Name, RawTarget Target)>();
        foreach (var source in paths.GroupBy(p => (p.Adapter, p.SourceId)))
        {
            string[] names = [.. source.Select(p => p.GdiName).OfType<string>()
                .Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];
            complete &= names.Length == 1; // Otherwise any display could be the mirrored one.
            pairs.AddRange(names.SelectMany(n => source.Select(p => (n, p.Target))));
        }

        return new TargetMap(pairs.ToLookup(p => p.Name, p => p.Target, StringComparer.OrdinalIgnoreCase), complete);
    }
}
