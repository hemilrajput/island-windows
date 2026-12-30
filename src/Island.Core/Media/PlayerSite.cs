using Island.Core.Geometry;

namespace Island.Core.Media;

public enum PlayerKind { YouTubeMusic, Spotify }

/// <summary>
/// A website that Island can show in a window of its own. The size and zoom suit how each site lays itself out. One that
/// the user added has no kind.
/// </summary>
public sealed record PlayerSite(PlayerKind? Kind, string Name, Uri Home, Dip Width, Dip Height, double Zoom)
{
    public static IReadOnlyList<PlayerSite> All { get; } =
    [
        new(PlayerKind.YouTubeMusic, "YouTube Music", new Uri("https://music.youtube.com/"), new Dip(480), new Dip(640), 1),
        new(PlayerKind.Spotify, "Spotify", new Uri("https://open.spotify.com/"), new Dip(720), new Dip(640), 0.85),
    ];

    public static PlayerSite Of(PlayerKind kind) => All.Single(s => s.Kind == kind);

    /// <summary>
    /// Spotify forbids ad blockers in its rules and can close an account for one, so the blocker rests while it is open.
    /// </summary>
    public bool MayBlockAds => Kind != PlayerKind.Spotify && !Home.IdnHost.EndsWith("spotify.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>How many websites of their own someone can add.</summary>
    public const int MaximumOwn = 6;

    private const int MaximumAddress = 2_000, MaximumName = 60;

    /// <summary>Understands what someone types, with or without https. Null when Island would not open it.</summary>
    public static PlayerSite? TryOwn(string? typed)
    {
        string text = typed?.Trim() ?? string.Empty;
        if (text.Length is 0 or > MaximumAddress || text.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            return null;
        }

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = $"https://{text}";
        }

        // A single word is a typing mistake or a device at home, which has no certificate that the engine would accept.
        if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? address) || !MayOpen(address)
            || address.HostNameType != UriHostNameType.Dns || !address.IdnHost.Contains('.'))
        {
            return null;
        }

        address = new UriBuilder(address) { Host = address.IdnHost }.Uri; // Letters that imitate others stay visible, also in the file.
        string name = $"{Bare(address)}{address.AbsolutePath.TrimEnd('/')}"; // Without the query, which can hold a key.
        return new PlayerSite(
            null, name.Length <= MaximumName ? name : $"{name[..(MaximumName - 1)]}…", address, new Dip(960), new Dip(720), 1);
    }

    /// <summary>One word for a small button, such as "mail" for mail.example.com and "example" for app.example.com.</summary>
    public string Short
    {
        get
        {
            string[] parts = Bare(Home).Split('.');
            return parts.Length > 2 && parts[0] is "app" or "web" or "my" or "m" or "en" ? parts[1] : parts[0];
        }
    }

    /// <summary>
    /// Only encrypted websites open in the window. Signing in can lead through other companies' pages, so any host is
    /// allowed, but the window then says where it is.
    /// </summary>
    public static bool MayOpen(Uri? address) =>
        address is { IsAbsoluteUri: true, IsDefaultPort: true, UserInfo.Length: 0 } && address.Scheme == Uri.UriSchemeHttps;

    /// <summary>The host to show, or null on the player's own pages.</summary>
    public string? Elsewhere(Uri? address) => address is not { IsAbsoluteUri: true } || Owns(address) ? null : address.IdnHost;

    /// <summary>Whether a link that asks for a new window belongs in this one. Other links go to the browser.</summary>
    public bool Owns(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return MayOpen(address) && string.Equals(Bare(address), Bare(Home), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The host in the form that shows letters from other alphabets, without the usual start.</summary>
    private static string Bare(Uri address) =>
        address.IdnHost.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? address.IdnHost[4..] : address.IdnHost;
}
