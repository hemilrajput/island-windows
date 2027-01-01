using Island.Core.Capture;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Alerts;
using Island.Core.Media;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>One host per surface, one expanded card overall. Dispatcher-owned.</summary>
internal sealed class WindowCoordinator(IslandFeeds feeds) : IDisposable
{
    private readonly Dictionary<SurfaceId, IslandHost> _hosts = [];
    private readonly HashSet<SurfaceId> _shown = [];
    private bool _redacted;
    private Topology _topology = Topology.Empty;
    private IslandSettings _settings = IslandSettings.Default;
    private IReadOnlySet<SurfaceId> _occupied = new HashSet<SurfaceId>();
    private IslandHost? _expanded;
    private bool _locked;
    private bool _reliable;
    private bool _excluded;
    private TaskbarLayout _taskbar = TaskbarLayout.Unknown;
    private DesktopWidgets? _widgets;
    private GameStrips? _strips;

    public int HostCount => _hosts.Count;

    /// <summary>The strip or a small display needs the shared task window.</summary>
    public event Action<Surface>? TaskWindowRequested;

    /// <summary>Someone wants to change what this display shows.</summary>
    public event Action<SurfaceId>? SettingsRequested;

    public event Action? CalendarRequested;

    /// <summary>Someone wants to see project names on this display.</summary>
    public event Action<Surface>? PrivacyRequested;

    /// <summary>Someone wants a music website on this display.</summary>
    public event Action<Surface, PlayerSite>? PlayerRequested;

    /// <summary>Someone wants songs named on displays that hide names.</summary>
    public event Action? SongNamesRequested;

    /// <summary>Someone wants a screenshot or a colour and asked on this display.</summary>
    public event Action<SurfaceId, CaptureKind>? CaptureRequested;

    /// <summary>Someone wants to record this display, or to stop the recording of any.</summary>
    public event Action<Surface>? RecordingRequested;

    /// <summary>
    /// An island that could present alerts no longer can. Raised only after every window is up to date.
    /// </summary>
    public event Action<SurfaceId>? SurfaceLost;

    public SurfaceId? Expanded => _expanded?.SurfaceId;

    /// <summary>Islands may be shown at all. Fullscreen hiding is decided per display.</summary>
    public bool IsVisible => _reliable && !_locked && !_settings.PresentationHidden;

    internal IReadOnlyCollection<IslandHost> Hosts => _hosts.Values;

    internal DesktopWidgets Widgets => _widgets ??= CreateWidgets();

    internal GameStrips Strips => _strips ??= new GameStrips(feeds.Pc);

    /// <summary>Reconciles windows with a snapshot whose profiles were matched against these settings.</summary>
    public void Apply(Topology topology, IslandSettings settings)
    {
        if (settings.Shape != _settings.Shape)
        {
            CollapseAll(); // Release an open page and its subscriptions before switching interaction modes.
        }

        // Only enabled surfaces get a window, so disabling one behaves like removing it.
        Topology enabled = topology with
        {
            Screens = [.. topology.Screens.Where(s => DisplayPolicy.Resolve(s, settings).Enabled)],
        };
        TopologyDiff diff = TopologyDiff.Between(_topology, enabled);
        bool settingsChanged = !ReferenceEquals(settings, _settings);
        _topology = enabled;
        _settings = settings;

        foreach (Surface surface in diff.Removed)
        {
            if (_hosts.Remove(surface.Id, out IslandHost? host))
            {
                Release(host);
            }
        }

        foreach (RetainedSurface retained in diff.Retained)
        {
            if (!_hosts.TryGetValue(retained.Current.Id, out IslandHost? host))
            {
                Create(retained.Current); // Creation failed for an earlier snapshot; try again.
            }
            else if (retained.Changed || settingsChanged)
            {
                Surface current = retained.Current;
                Guard(host, () => host.Update(current, DisplayPolicy.Resolve(current, settings), settings));
            }
        }

        foreach (Surface surface in diff.Added)
        {
            Create(surface);
        }

        RefreshVisibility();
        Widgets.Apply(enabled, settings);
        Strips.Apply(enabled, settings);
    }

    /// <summary>Where the buttons on the taskbars are now.</summary>
    public void SetTaskbar(TaskbarLayout layout)
    {
        _taskbar = layout;
        foreach (IslandHost host in _hosts.Values.ToArray())
        {
            Guard(host, () => host.SetTaskbar(layout));
        }
    }

    /// <summary>Using the taskbar brings it to the front, and islands on it belong above it.</summary>
    /// <param name="own">Island's own taskbars, which count as well.</param>
    public void KeepAboveTaskbar(IReadOnlyList<nint> own)
    {
        IReadOnlyList<nint>? bars = null;
        foreach (IslandHost host in _hosts.Values.Where(h => h is { IsInTaskbar: true, IsShown: true }).ToArray())
        {
            bars ??= [.. OverlayWindow.FindTaskbars(), .. own];
            Guard(host, () => OverlayWindow.KeepAbove(host.Handle, bars));
        }
    }

    /// <summary>Surfaces currently covered by another application's fullscreen window.</summary>
    public bool SetOccupied(IReadOnlySet<SurfaceId> occupied)
    {
        if (!_occupied.SetEquals(occupied))
        {
            _occupied = occupied;
            RefreshVisibility();
            return true;
        }

        return false;
    }

    /// <summary>Re-evaluate against the hosts that can actually show work, including fullscreen policy.</summary>
    public Surface? FindPersonal(SurfaceId? asking) =>
        !IsVisible || _redacted ? null : WindowPrivacy.FindPersonal(VisibleTopology(), _settings, asking);

    private Topology VisibleTopology() => _topology with
    {
        Screens = [.. _hosts.Values.Where(h => h.IsShown).Select(h => h.Surface)],
    };

    public void SetReliable(bool reliable)
    {
        _reliable = reliable;
        RefreshVisibility();
    }

    public void SetLocked(bool locked)
    {
        _locked = locked;
        RefreshVisibility();
    }

    /// <summary>Runs something short while no island is on the screen, such as taking a picture of it.</summary>
    public void WithoutIslands(Action action)
    {
        nint[] shown = [.. _hosts.Values.Where(h => h.IsShown).SelectMany(h => h.Handles), .. Widgets.Shown];
        try
        {
            foreach (nint handle in shown)
            {
                OverlayWindow.Cloak(handle, true);
            }

            if (shown.Length > 0)
            {
                ScreenReader.WaitForScreen();
            }

            action();
        }
        finally
        {
            foreach (nint handle in shown)
            {
                OverlayWindow.Cloak(handle, false);
            }
        }
    }

    public void RefreshBackdrop()
    {
        foreach (IslandHost host in _hosts.Values)
        {
            host.RefreshBackdrop();
        }
    }

    /// <summary>Anything shown on an island changed.</summary>
    public void Refresh()
    {
        foreach (IslandHost host in _hosts.Values.ToArray())
        {
            Guard(host, host.Refresh); // An open card may grow with its list.
        }

        Widgets.Refresh();
    }

    /// <summary>While a recording runs, islands stay on the screen and out of the file.</summary>
    public void RefreshRecording()
    {
        RecordingStatus status = feeds.Recording?.Status ?? RecordingStatus.None;
        foreach (IslandHost host in _hosts.Values.ToArray())
        {
            if (_excluded != status.IsActive)
            {
                foreach (nint handle in host.Handles)
                {
                    _ = OverlayWindow.ExcludeFromCapture(handle, status.IsActive);
                }
            }

            Guard(host, () => host.RefreshRecording(status));
        }

        if (_excluded != status.IsActive)
        {
            Widgets.ExcludeFromCapture(status.IsActive);
            Strips.ExcludeFromCapture(status.IsActive);
        }

        _excluded = status.IsActive;
    }

    public void RefreshControls()
    {
        foreach (IslandHost host in _hosts.Values.ToArray())
        {
            Guard(host, host.RefreshControls);
        }
    }

    /// <summary>Withholds details everywhere until a suspected display change is confirmed.</summary>
    public void SetRedacted(bool redacted)
    {
        _redacted = redacted;
        foreach (IslandHost host in _hosts.Values)
        {
            host.SetRedacted(redacted);
        }

        Widgets.SetRedacted(redacted);
        Strips.SetRedacted(redacted);
    }

    public IReadOnlyList<RoutingScreen> GetRoutingScreens() =>
        [.. _topology.Screens.Select(s => new RoutingScreen(
            s, _hosts.TryGetValue(s.Id, out IslandHost? host) && host.IsShown,
            DisplayPolicy.Resolve(s, _settings).Privacy))];

    public void ShowAlert(SurfaceId surface, Alert alert, bool inline, Action rendered)
    {
        if (_hosts.TryGetValue(surface, out IslandHost? host))
        {
            Guard(host, () => host.ShowAlert(alert, inline, rendered));
        }
    }

    public void HideAlert(SurfaceId surface)
    {
        if (_hosts.TryGetValue(surface, out IslandHost? host))
        {
            Guard(host, host.HideAlert);
        }
    }

    public void CollapseAll() => Collapse(_expanded);

    /// <summary>
    /// Opens the card of this display with the keyboard on it, or closes it when it has the keyboard already. False where
    /// no card can be shown.
    /// </summary>
    public bool ToggleForKeyboard(SurfaceId surface)
    {
        if (!_hosts.TryGetValue(surface, out IslandHost? host) || !IsShown(host))
        {
            return false;
        }

        if (_expanded == host && host.HasKeyboard)
        {
            Collapse(host);
            return true;
        }

        if (!Expand(host))
        {
            return false;
        }

        Guard(host, host.TakeKeyboard);
        return true;
    }

    /// <summary>Opens the card of this display on a page, or closes it when it shows that page already. False where that page can't be shown.</summary>
    public bool TogglePage(SurfaceId surface, CardPage page)
    {
        if (!_hosts.TryGetValue(surface, out IslandHost? host) || !IsShown(host) || !host.Offers(page))
        {
            return false;
        }

        if (_expanded == host && host.Page == page)
        {
            Collapse(host);
            return true;
        }

        if (_expanded != host && !Expand(host))
        {
            return false;
        }

        Guard(host, () => host.OpenPage(page));
        return host.Page == page;
    }

    /// <summary>Turns the card of this display into a website, and opens it when needed. False where there is no card.</summary>
    public bool OpenSite(SurfaceId surface, PlayerWindow window, PlayerSite site)
    {
        bool opened = false;
        if (_hosts.TryGetValue(surface, out IslandHost? host) && IsShown(host) && (host.IsExpanded || Expand(host)))
        {
            Guard(host, () => opened = host.OpenSite(window, site));
        }

        if (!opened)
        {
            CollapseAll();
        }

        return opened;
    }

    private bool Expand(IslandHost host)
    {
        if (_expanded == host)
        {
            return true;
        }

        Collapse(_expanded);
        if (!host.TrySetExpanded(true))
        {
            return false;
        }

        _expanded = host;
        return true;
    }

    /// <summary>Saves what someone types in a card, before the feature behind it is switched off.</summary>
    public void StopWriting()
    {
        foreach (IslandHost host in _hosts.Values.ToArray())
        {
            Guard(host, () => host.StopWriting(giveBack: true));
        }
    }

    public void Dispose()
    {
        _widgets?.Dispose();
        _strips?.Dispose();
        foreach (IslandHost host in _hosts.Values)
        {
            Release(host);
        }

        _hosts.Clear();
    }

    /// <summary>A passing pointer never steals an open card; only a click moves it.</summary>
    private void RequestExpand(IslandHost host, bool deliberate)
    {
        if (!IsShown(host) || _expanded == host || (_expanded is not null && !deliberate))
        {
            return;
        }

        Collapse(_expanded);
        if (host.TrySetExpanded(true))
        {
            _expanded = host;
        }
        else if (deliberate)
        {
            TaskWindowRequested?.Invoke(host.Surface);
        }
    }

    private void Collapse(IslandHost? host)
    {
        if (host is not null && host == _expanded)
        {
            _expanded = null;
            host.TrySetExpanded(false);
        }
    }

    private void Create(Surface surface)
    {
        IslandHost? host = null;
        try
        {
            host = new IslandHost(surface, DisplayPolicy.Resolve(surface, _settings), _settings, feeds);
            host.SetTaskbar(_taskbar);
            host.SetRedacted(_redacted);
            host.ExpandRequested += RequestExpand;
            host.BoardRequested += h =>
            {
                if (IsShown(h))
                {
                    CollapseAll();
                    TaskWindowRequested?.Invoke(h.Surface);
                }
            };
            host.CalendarRequested += () => CalendarRequested?.Invoke();
            host.SettingsRequested += h => SettingsRequested?.Invoke(h.SurfaceId);
            host.PrivacyRequested += h => PrivacyRequested?.Invoke(h.Surface);
            host.PlayerRequested += (surface, site) => PlayerRequested?.Invoke(surface, site);
            host.SongNamesRequested += () => SongNamesRequested?.Invoke();
            host.RecordingRequested += surface => RecordingRequested?.Invoke(surface);
            host.CaptureRequested += (h, kind) =>
            {
                CollapseAll();
                CaptureRequested?.Invoke(h.SurfaceId, kind);
            };
            host.CollapseRequested += Collapse;
            _hosts.Add(surface.Id, host);
            _ = OverlayWindow.ExcludeFromCapture(host.Handle, _excluded);
        }
        catch (Exception error) when (IsNative(error))
        {
            host?.Dispose(); // Other displays keep working; the next refresh retries this one.
        }
    }

    /// <summary>Drops a host whose native window failed, without affecting the other displays.</summary>
    private void Guard(IslandHost host, Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (IsNative(error))
        {
            _hosts.Remove(host.SurfaceId);
            Release(host);
        }
    }

    private static bool IsNative(Exception error) =>
        error is InvalidOperationException or System.ComponentModel.Win32Exception;

    private bool IsShown(IslandHost host) =>
        IsVisible && !(host.HidesForFullscreen && _occupied.Contains(host.SurfaceId));

    private void Release(IslandHost host)
    {
        if (_expanded == host)
        {
            _expanded = null;
        }

        host.Dispose();
    }

    private DesktopWidgets CreateWidgets()
    {
        var widgets = new DesktopWidgets(feeds);
        widgets.PageRequested += (id, page) =>
        {
            if (_hosts.TryGetValue(id, out IslandHost? host))
            {
                RequestExpand(host, deliberate: true);
                if (_expanded == host)
                {
                    Guard(host, () => host.OpenPage(page));
                }
            }
        };
        widgets.SettingsRequested += id => SettingsRequested?.Invoke(id);
        widgets.SiteRequested += (id, site) =>
        {
            if (_topology.Screens.FirstOrDefault(s => s.Id == id) is { } screen)
            {
                PlayerRequested?.Invoke(screen, site);
            }
        };
        return widgets;
    }

    private void RefreshVisibility()
    {
        Widgets.SetVisible(IsVisible);
        Strips.SetVisible(IsVisible, _occupied);
        if (_expanded is not null && !IsShown(_expanded))
        {
            CollapseAll();
        }

        foreach (IslandHost host in _hosts.Values.ToArray())
        {
            Guard(host, () => host.SetVisible(IsShown(host)));
        }

        SurfaceId[] lost = [.. _shown.Where(id => !_hosts.TryGetValue(id, out IslandHost? h) || !h.IsShown)];
        _shown.Clear();
        _shown.UnionWith(_hosts.Values.Where(h => h.IsShown).Select(h => h.SurfaceId));
        foreach (SurfaceId id in lost)
        {
            SurfaceLost?.Invoke(id);
        }
    }
}
