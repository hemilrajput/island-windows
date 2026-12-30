using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Media;

namespace Island.Desktop;

/// <summary>
/// Keeps one window for websites. <paramref name="intoCard"/> puts it on the card of that display, and is false where there
/// is none. <paramref name="makeRoom"/> says where it goes then, or null while that display may not show it at all.
/// </summary>
internal sealed class WebDoor(
    Func<PlayerWindow> create, Func<Surface, PlayerSite, PixelRect?> makeRoom, Func<Surface, PlayerWindow, PlayerSite, bool>? intoCard = null)
{
    private PlayerWindow? _window;
    private Surface? _screen;
    private bool _black;

    public void Open(Surface screen, PlayerSite site)
    {
        if (makeRoom(screen, site) is not { } bounds)
        {
            return;
        }

        if (_window is null)
        {
            _window = create();
            _window.SetBlack(_black);
            _window.SiteRequested += chosen =>
            {
                if (_screen is { } on)
                {
                    Open(on, chosen);
                }
            };
        }

        _screen = screen;
        if (intoCard?.Invoke(screen, _window, site) != true)
        {
            _window.Open(site, bounds);
        }
    }

    /// <summary>Call after the displays changed. The window may now sit in the wrong place, or where others can see it.</summary>
    public void Check(Topology topology)
    {
        if (_screen is { } before && !topology.Screens.Any(s => s.Id == before.Id && s.Work == before.Work && s.Dpi == before.Dpi && !s.IsClone))
        {
            Conceal();
            _screen = null;
        }
    }

    public void Offer(IReadOnlyList<PlayerSite> sites) => _window?.Offer(sites);

    public void SetBlack(bool black)
    {
        _black = black;
        _window?.SetBlack(black);
    }

    public void Refit() => _window?.Refit();

    /// <summary>Takes the window away. Sound goes on, as it does in any player.</summary>
    public void Conceal() => _window?.Conceal();

    public void End()
    {
        _window?.End();
        (_window, _screen) = (null, null);
    }
}
