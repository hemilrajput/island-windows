using System.IO;
using Island.Core.Files;

namespace Island.Desktop;

/// <summary>
/// The shelf shared by every display. Held in memory and cleared on exit. The disk is only asked away from the
/// dispatcher, because a network folder can take many seconds to answer. Dispatcher-owned.
/// </summary>
internal sealed class ShelfHub
{
    private int _session;

    public event Action? Changed;

    public bool IsEnabled { get; private set; }

    public Shelf Shelf { get; private set; } = Shelf.Empty;

    public void Apply(bool enabled)
    {
        if (IsEnabled != enabled)
        {
            IsEnabled = enabled;
            _session++; // A slow drop from before must not come back.
            Set(Shelf.Empty);
        }
    }

    /// <summary>Returns how many were added and how many were not.</summary>
    public async Task<(int Added, int Refused)> AddAsync(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!IsEnabled)
        {
            return (0, paths.Count);
        }

        int session = _session;
        (string Path, bool IsFolder)[] found = await Task.Run(() => Look(paths));
        if (session != _session)
        {
            return (0, paths.Count);
        }

        ShelfChange change = Shelf.Add(found);
        Set(change.Shelf);
        return (change.Added, change.Refused + paths.Count - found.Length);
    }

    /// <summary>The chosen files that still exist, ready to drag out. The others leave the shelf.</summary>
    public async Task<string[]> TakeAsync(IReadOnlySet<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        int session = _session;
        ShelfItem[] chosen = [.. Shelf.Items.Where(i => ids.Contains(i.Id))];
        HashSet<string> found = [.. (await Task.Run(() => Look([.. chosen.Select(i => i.Path)]))).Select(f => f.Path)];
        if (session != _session)
        {
            return [];
        }

        HashSet<Guid> gone = [.. chosen.Where(i => !found.Contains(i.Path)).Select(i => i.Id)];
        if (gone.Count > 0)
        {
            Set(Shelf.Remove(gone));
        }

        return [.. chosen.Where(i => !gone.Contains(i.Id)).Select(i => i.Path)];
    }

    public void Remove(Guid id) => Set(Shelf.Remove(new HashSet<Guid> { id }));

    public void Clear() => Set(Shelf.Empty);

    private static (string Path, bool IsFolder)[] Look(IReadOnlyList<string> paths) =>
        [.. paths.Take(Shelf.Maximum * 2).Where(Path.Exists).Select(p => (p, Directory.Exists(p)))];

    private void Set(Shelf shelf)
    {
        if (!shelf.Items.SequenceEqual(Shelf.Items))
        {
            Shelf = shelf;
            Changed?.Invoke();
        }
    }
}
