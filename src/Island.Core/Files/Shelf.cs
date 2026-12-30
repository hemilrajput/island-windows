using Island.Core.Media;
using Island.Core.Settings;

namespace Island.Core.Files;

/// <summary>A reference to a file or folder. Island never copies, moves or deletes what it points to.</summary>
public sealed record ShelfItem(Guid Id, string Path, bool IsFolder)
{
    /// <summary>The last part, without characters that could disguise the real ending. For display only.</summary>
    public string Name
    {
        get
        {
            string name = NowPlaying.Clean(Path[(Path.TrimEnd('\\').LastIndexOf('\\') + 1)..]);
            return name.Length == 0 ? "Unnamed" : name;
        }
    }
}

/// <summary>What happened to a drop. Files already on the shelf count as added.</summary>
public sealed record ShelfChange(Shelf Shelf, int Added, int Refused);

/// <summary>Immutable list, newest drop first. Paths are personal.</summary>
public sealed record Shelf(IReadOnlyList<ShelfItem> Items)
{
    public const int Maximum = 50;
    private const int MaximumPath = 32_000;

    public static Shelf Empty { get; } = new([]);

    /// <summary>Keeps the order of the drop. When full, new files are refused rather than old ones lost.</summary>
    public ShelfChange Add(IEnumerable<(string Path, bool IsFolder)> dropped)
    {
        ArgumentNullException.ThrowIfNull(dropped);
        var added = new List<ShelfItem>();
        var rest = Items.ToList();
        int refused = 0;
        foreach ((string raw, bool isFolder) in dropped)
        {
            if (Normalise(raw) is not { } path)
            {
                refused++;
                continue;
            }

            if (added.Exists(i => Same(i.Path, path)))
            {
                continue;
            }

            int known = rest.FindIndex(i => Same(i.Path, path));
            if (known < 0 && added.Count + rest.Count >= Maximum)
            {
                refused++;
                continue;
            }

            added.Add(new ShelfItem(known < 0 ? Guid.NewGuid() : rest[known].Id, path, isFolder));
            if (known >= 0)
            {
                rest.RemoveAt(known);
            }
        }

        return new ShelfChange(added.Count == 0 ? this : new Shelf([.. added, .. rest]), added.Count, refused);
    }

    public Shelf Remove(IReadOnlySet<Guid> ids) => new([.. Items.Where(i => !ids.Contains(i.Id))]);

    /// <summary>A name needs a single item and a display that allows details. Everything else is a count.</summary>
    public string Describe(PrivacyLevel level)
    {
        int folders = Items.Count(i => i.IsFolder), files = Items.Count - folders;
        return Items.Count == 0 ? "Shelf is empty"
            : Items.Count == 1 && level == PrivacyLevel.Details ? Items[0].Name
            : folders == 0 ? Count(files, "file")
            : files == 0 ? Count(folders, "folder")
            : $"{Count(files, "file")} and {Count(folders, "folder")}";

        static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";
    }

    /// <summary>
    /// Accepts a full drive or network path. Refuses device paths, relative parts and hidden control characters,
    /// which no normal drop contains.
    /// </summary>
    private static string? Normalise(string? raw)
    {
        if (raw is null || raw.Length is < 3 or > MaximumPath || raw.Any(char.IsControl))
        {
            return null;
        }

        string path = raw.Replace('/', '\\');
        bool drive = char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\';
        string[] parts = path[(drive ? 3 : 2)..].TrimEnd('\\').Split('\\');
        bool share = path.StartsWith(@"\\", StringComparison.Ordinal) && parts.Length >= 2 && parts[0] is not ("?" or ".");
        if (!drive && !share)
        {
            return null;
        }

        if (drive && parts is [""])
        {
            return path[..3]; // A whole drive.
        }

        // A colon after the drive names a hidden stream inside a file.
        return parts.Any(p => p is "" or "." or ".." || p.Contains(':')) ? null : path.TrimEnd('\\');
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
