namespace Island.Core.Taskbar;

/// <summary>An app on the taskbar of Windows, pinned or running.</summary>
/// <param name="Id">What Windows calls it.</param>
/// <param name="Path">The program behind it, when there is one.</param>
public sealed record ListedApp(string Id, string? Path = null);

/// <summary>A window that belongs on a taskbar. Its title is not part of it, because few places may show that.</summary>
public sealed record BarWindowInfo(long Window, string? AppId, string? Path, bool IsActive = false, bool IsMinimized = false);

/// <summary>One symbol on Island's taskbar.</summary>
public sealed record BarApp(string Key, string? AppId, string? Path, IReadOnlyList<BarWindowInfo> Windows)
{
    public bool IsRunning => Windows.Count > 0;

    public bool IsActive => Windows.Any(w => w.IsActive);

    /// <summary>What a click does to its only window: away when it is in front, to the front otherwise.</summary>
    public bool WouldMinimize => Windows is [{ IsActive: true, IsMinimized: false }];

    public bool SameAs(BarApp other) => Key == other.Key && AppId == other.AppId && Path == other.Path && Windows.SequenceEqual(other.Windows);
}

public static class BarApps
{
    /// <summary>
    /// The apps in the order of Windows, each with its windows. An app that Windows did not list yet comes last, in the
    /// order its windows were given, so nothing that is open is ever missing.
    /// </summary>
    public static IReadOnlyList<BarApp> Merge(IReadOnlyList<ListedApp> listed, IReadOnlyList<BarWindowInfo> windows)
    {
        ArgumentNullException.ThrowIfNull(listed);
        ArgumentNullException.ThrowIfNull(windows);
        ListedApp[] known = [.. listed.DistinctBy(a => a.Id, StringComparer.OrdinalIgnoreCase)];
        var groups = known.ToDictionary(a => a.Id, _ => new List<BarWindowInfo>(), StringComparer.OrdinalIgnoreCase);
        var others = new List<(string Key, List<BarWindowInfo> Windows)>();
        foreach (BarWindowInfo window in windows)
        {
            if (Find(window) is { } app)
            {
                groups[app.Id].Add(window);
                continue;
            }

            string key = window.AppId ?? window.Path ?? $"window {window.Window}";
            int at = others.FindIndex(o => string.Equals(o.Key, key, StringComparison.OrdinalIgnoreCase));
            if (at < 0)
            {
                others.Add((key, [window]));
            }
            else
            {
                others[at].Windows.Add(window);
            }
        }

        // By handle, so the windows of an app keep their places whichever of them is in front.
        return [
            .. known.Select(a => new BarApp(a.Id, a.Id, a.Path ?? groups[a.Id].Select(w => w.Path).FirstOrDefault(p => p is not null), [.. groups[a.Id].OrderBy(w => w.Window)])),
            .. others.Select(o => new BarApp(o.Key, o.Windows[0].AppId, o.Windows[0].Path, [.. o.Windows.OrderBy(w => w.Window)]))];

        // The name an app gives its window counts first, because a browser also hosts windows of other apps.
        ListedApp? Find(BarWindowInfo window) =>
            (window.AppId is { } id ? known.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)) : null)
            ?? (window.Path is { } path ? known.FirstOrDefault(a => string.Equals(a.Path ?? a.Id, path, StringComparison.OrdinalIgnoreCase))
                ?? known.FirstOrDefault(a => string.Equals(a.Id, path, StringComparison.OrdinalIgnoreCase)) // Named by its path, so it must not come twice.
                ?? known.FirstOrDefault(a => a.Path is { } start && IsNewerCopy(start, path)) : null);
    }

    /// <summary>Apps that update themselves keep a small starter, and run a program of the same name from a folder below it.</summary>
    private static bool IsNewerCopy(string start, string path)
    {
        int folder = start.LastIndexOf('\\') + 1, name = path.LastIndexOf('\\') + 1;
        return folder > 0 && name > folder && path.StartsWith(start[..folder], StringComparison.OrdinalIgnoreCase)
            && string.Equals(start[folder..], path[name..], StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Where the parts of the bar go. In DIPs from its left end.</summary>
public static class BarLayout
{
    public const double Widest = 44, Narrowest = 30, Gap = 8;

    /// <summary>Kept free for the island and its banners, between the apps and the clock.</summary>
    public const double Island = 264;

    /// <summary>The width of one app. They become narrower before they run into something.</summary>
    public static double AppWidth(double bar, double right, double fixedPart, int apps) => apps <= 0 ? Widest
        : Math.Clamp(Math.Floor((bar - Island - right - (2 * Gap) - fixedPart) / apps), Narrowest, Widest);

    /// <summary>In the middle of the display, unless the island would lose its room before the right part.</summary>
    public static double DockStart(double bar, double right, double dock) =>
        Math.Max(Gap, Math.Min((bar - dock) / 2, bar - right - Island - dock));
}
