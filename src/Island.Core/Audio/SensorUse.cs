using Island.Core.Media;

namespace Island.Core.Audio;

/// <summary>Who is using the microphone and camera. Null means nobody. App names are personal.</summary>
public sealed record SensorUse(string? Microphone, string? Camera)
{
    public static SensorUse None { get; } = new(null, null);

    public bool IsActive => Microphone is not null || Camera is not null;

    public string Describe(bool details)
    {
        string what = (Microphone, Camera) switch
        {
            (null, null) => string.Empty,
            (_, null) => "Microphone in use",
            (null, _) => "Camera in use",
            _ => "Microphone and camera in use",
        };
        string? app = Microphone is null || Camera is null || Microphone == Camera ? Microphone ?? Camera : null;
        return details && !string.IsNullOrEmpty(app) ? $"{what} by {app}" : what;
    }

    /// <summary>Null when the list is empty.</summary>
    public static string? Summarise(IEnumerable<string> apps)
    {
        string[] names = [.. apps.Distinct(StringComparer.OrdinalIgnoreCase)];
        return names.Length switch { 0 => null, 1 => names[0], _ => $"{names.Length} apps" };
    }

    /// <summary>A short name from Windows' own key: a package name, or a path with # for each separator.</summary>
    public static string AppName(string key, bool packaged)
    {
        ArgumentNullException.ThrowIfNull(key);
        string name = packaged ? key.Split('_')[0].Split('.')[^1] : key.Split('#')[^1];
        if (!packaged && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return NowPlaying.Clean(name);
    }
}
