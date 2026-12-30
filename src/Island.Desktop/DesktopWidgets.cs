using System.ComponentModel;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Media;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>One overview on the desktop of each enabled display. Follows the same rules as the islands. Dispatcher-owned.</summary>
internal sealed class DesktopWidgets(IslandFeeds feeds) : IDisposable
{
    private readonly Dictionary<SurfaceId, WidgetWindow> _windows = [];
    private IReadOnlyDictionary<SurfaceId, Surface> _screens = new Dictionary<SurfaceId, Surface>();
    private IReadOnlyList<DesktopWindow> _others = [];
    private IslandSettings _settings = IslandSettings.Default;
    private bool _visible, _redacted, _excluded, _disposed;

    public event Action<SurfaceId, CardPage>? PageRequested;

    public event Action<SurfaceId>? SettingsRequested;

    public event Action<SurfaceId, PlayerSite>? SiteRequested;

    internal IReadOnlyCollection<WidgetWindow> Windows => _windows.Values;

    /// <summary>Those on the screen now.</summary>
    public IEnumerable<nint> Shown => _windows.Values.Where(w => w.IsVisible).Select(w => w.Handle);

    /// <summary>Expects only enabled displays.</summary>
    public void Apply(Topology enabled, IslandSettings settings)
    {
        _settings = settings;
        bool wanted = settings.DesktopWidget != WidgetCorner.None && settings.Home;
        _screens = wanted ? enabled.Screens.ToDictionary(s => s.Id) : [];
        foreach (SurfaceId gone in _windows.Keys.Where(id => !_screens.ContainsKey(id)).ToArray())
        {
            Drop(gone);
        }

        Refresh();
        foreach (WidgetWindow window in _windows.Values)
        {
            Motions.SetAreAllowed(window, settings.Motion == MotionMode.System);
        }
    }

    public void SetVisible(bool visible)
    {
        if (_visible != visible)
        {
            _visible = visible;
            Refresh();
        }
    }

    public void SetRedacted(bool redacted)
    {
        if (_redacted != redacted)
        {
            _redacted = redacted;
            Refresh();
        }
    }

    public void ExcludeFromCapture(bool excluded)
    {
        _excluded = excluded;
        foreach (WidgetWindow window in _windows.Values)
        {
            _ = OverlayWindow.ExcludeFromCapture(window.Handle, excluded);
        }
    }

    /// <summary>Other applications' windows moved.</summary>
    public void SetOthers(IReadOnlyList<DesktopWindow> windows)
    {
        _others = windows;
        foreach ((SurfaceId id, WidgetWindow window) in _windows.ToArray())
        {
            Guard(id, () => Settle(window));
        }
    }

    /// <summary>Anything shown changed.</summary>
    public void Refresh()
    {
        foreach (Surface screen in _screens.Values)
        {
            Guard(screen.Id, () => Arrange(screen));
        }
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (SurfaceId id in _windows.Keys.ToArray())
        {
            Drop(id);
        }
    }

    private void Arrange(Surface screen)
    {
        WidgetWindow? window = _windows.GetValueOrDefault(screen.Id);
        if (!_visible)
        {
            window?.Hide();
            window?.View.Clear();
            return;
        }

        window ??= Create(screen.Id);
        Theme.SetBlack(window, _settings.Surface == IslandSurface.Black);
        window.View.Update(feeds, _redacted ? PrivacyReason.Unverified : DisplayPolicy.Resolve(screen, _settings).Reason);
        if (WidgetPolicy.Place(screen.Work, screen.Dpi, _settings.DesktopWidget, window.MeasureHeight()) is not { } bounds)
        {
            window.Hide();
            window.View.Clear();
            return;
        }

        window.Place(bounds);
        window.SetCovered(WidgetPolicy.IsCovered(bounds, _others)); // First, so a covered one does not start to measure.
        if (!window.IsVisible)
        {
            window.Show();
            window.Place(bounds); // Correct anything the framework adjusted while showing.
        }

        Settle(window);
    }

    private void Settle(WidgetWindow window)
    {
        if (window is { IsVisible: true, Bounds: { } bounds })
        {
            window.SetCovered(WidgetPolicy.IsCovered(bounds, _others));
            OverlayWindow.PutOnDesktop(window.Handle);
        }
    }

    private WidgetWindow Create(SurfaceId id)
    {
        var window = new WidgetWindow();
        _windows.Add(id, window);
        _ = OverlayWindow.ExcludeFromCapture(window.Handle, _excluded);
        window.View.PageRequested += page => PageRequested?.Invoke(id, page);
        window.View.SettingsRequested += () => SettingsRequested?.Invoke(id);
        window.View.SiteRequested += site => SiteRequested?.Invoke(id, site);
        window.DpiChanged += (_, _) => window.Dispatcher.BeginInvoke(() =>
        {
            if (!_disposed && _windows.GetValueOrDefault(id) == window && _screens.TryGetValue(id, out Surface? screen))
            {
                Guard(id, () => Arrange(screen)); // The framework applies the suggested size first.
            }
        });
        return window;
    }

    /// <summary>A window that failed goes, and the next change tries again. Other displays are not affected.</summary>
    private void Guard(SurfaceId id, Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is InvalidOperationException or Win32Exception)
        {
            Drop(id);
        }
    }

    private void Drop(SurfaceId id)
    {
        if (_windows.Remove(id, out WidgetWindow? window))
        {
            window.View.Clear();
            window.Close();
        }
    }
}
