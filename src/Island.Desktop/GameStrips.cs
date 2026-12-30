using System.ComponentModel;
using Island.Core.Displays;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>
/// How busy the PC is, over the full-screen app of each enabled display. Measures only while one is shown. Never on a
/// mirrored display, because an audience may be watching. Dispatcher-owned.
/// </summary>
internal sealed class GameStrips : IDisposable
{
    private readonly PcHub _pc;
    private readonly Dictionary<SurfaceId, GameStripWindow> _windows = [];
    private IReadOnlyList<Surface> _screens = [];
    private IReadOnlySet<SurfaceId> _occupied = new HashSet<SurfaceId>();
    private WidgetCorner _corner;
    private bool _visible, _redacted, _excluded, _hidden;

    public GameStrips(PcHub pc)
    {
        _pc = pc;
        _pc.Sampled += ShowLoad;
    }

    internal IReadOnlyCollection<GameStripWindow> Windows => _windows.Values;

    /// <summary>Expects only enabled displays.</summary>
    public void Apply(Topology enabled, IslandSettings settings)
    {
        _screens = [.. enabled.Screens.Where(s => DisplayPolicy.Resolve(s, settings).Reason != PrivacyReason.Mirrored)];
        if (_corner != settings.GameStrip)
        {
            _corner = settings.GameStrip;
            _hidden = false; // Choosing a corner asks to see it.
        }

        Refresh();
    }

    /// <summary>The shortcut. Remembered until Island ends.</summary>
    public void Toggle()
    {
        _hidden = !_hidden;
        Refresh();
    }

    public void SetVisible(bool visible, IReadOnlySet<SurfaceId> occupied)
    {
        (_visible, _occupied) = (visible, occupied);
        Refresh();
    }

    public void SetRedacted(bool redacted)
    {
        _redacted = redacted;
        Refresh();
    }

    public void ExcludeFromCapture(bool excluded)
    {
        _excluded = excluded;
        foreach (GameStripWindow window in _windows.Values)
        {
            _ = OverlayWindow.ExcludeFromCapture(window.Handle, excluded);
        }
    }

    /// <summary>A full-screen app can put itself above every window that was there before it.</summary>
    public void KeepOnTop()
    {
        foreach ((SurfaceId id, GameStripWindow window) in _windows.ToArray())
        {
            Guard(id, () => OverlayWindow.PutOnTop(window.Handle));
        }
    }

    public void Dispose()
    {
        _pc.Sampled -= ShowLoad;
        _screens = [];
        Refresh();
    }

    /// <summary>There is a window only while it is shown, because most of the time no app is full screen.</summary>
    private void Refresh()
    {
        bool wanted = _visible && !_redacted && !_hidden && _corner != WidgetCorner.None;
        Surface[] shown = wanted ? [.. _screens.Where(s => _occupied.Contains(s.Id))] : [];
        foreach (SurfaceId gone in _windows.Keys.Except(shown.Select(s => s.Id)).ToArray())
        {
            Drop(gone);
        }

        foreach (Surface screen in shown)
        {
            Guard(screen.Id, () => Arrange(screen));
        }

        _pc.SetViewer(this, _windows.Count > 0);
    }

    private void Arrange(Surface screen)
    {
        if (!_windows.TryGetValue(screen.Id, out GameStripWindow? window))
        {
            window = new GameStripWindow();
            _windows.Add(screen.Id, window);
            _ = OverlayWindow.ExcludeFromCapture(window.Handle, _excluded);
        }

        window.Show(_pc.Load);
        if (!window.Place(screen.Bounds, screen.Dpi, _corner))
        {
            Drop(screen.Id);
        }
        else if (!window.IsVisible)
        {
            window.Show();
            window.Place(screen.Bounds, screen.Dpi, _corner); // Correct anything the framework adjusted while showing.
            OverlayWindow.PutOnTop(window.Handle);
        }
    }

    private void ShowLoad()
    {
        if (_windows.Count > 0)
        {
            Refresh();
        }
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
        if (_windows.Remove(id, out GameStripWindow? window))
        {
            window.Close();
        }
    }
}
