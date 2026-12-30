using Island.Core.Media;

namespace Island.Desktop;

/// <summary>The websites the user chose. Addresses are personal, so only a display with details shows them. Dispatcher-owned.</summary>
internal sealed class SitesHub
{
    public event Action? Changed;

    public IReadOnlyList<PlayerSite> Sites { get; private set; } = [];

    public void Apply(IReadOnlyList<string> addresses)
    {
        PlayerSite[] sites = [.. addresses.Select(PlayerSite.TryOwn).OfType<PlayerSite>()];
        if (!sites.SequenceEqual(Sites))
        {
            Sites = sites;
            Changed?.Invoke();
        }
    }
}
