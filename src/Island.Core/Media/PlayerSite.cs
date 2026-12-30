using Island.Core.Geometry;

namespace Island.Core.Media;

public enum PlayerKind { YouTubeMusic, Spotify }

/// <summary>A music website that Island can show in a window of its own. The size and zoom suit how each site lays itself out.</summary>
public sealed record PlayerSite(PlayerKind Kind, string Name, Uri Home, Dip Width, Dip Height, double Zoom)
{
    public static IReadOnlyList<PlayerSite> All { get; } =
    [
        new(PlayerKind.YouTubeMusic, "YouTube Music", new Uri("https://music.youtube.com/"), new Dip(480), new Dip(640), 1),
        new(PlayerKind.Spotify, "Spotify", new Uri("https://open.spotify.com/"), new Dip(720), new Dip(640), 0.85),
    ];

    public static PlayerSite Of(PlayerKind kind) => All.Single(s => s.Kind == kind);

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
        return MayOpen(address) && string.Equals(address.IdnHost, Home.IdnHost, StringComparison.OrdinalIgnoreCase);
    }
}
