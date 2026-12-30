using Island.Core.Displays;
using Island.Core.Presentation;

namespace Island.Desktop;

/// <summary>One host per surface, one expanded card overall. Dispatcher-owned.</summary>
internal sealed class WindowCoordinator : IDisposable
{
    private readonly Dictionary<SurfaceId, IslandHost> _hosts = [];
    private IslandStatus _status = IslandStatus.Empty;
    private IslandHost? _expanded;
    private bool _locked;
    private bool _reliable;

    public int HostCount => _hosts.Count;

    public bool PresentationHidden { get; private set; }

    private bool Visible => _reliable && !_locked && !PresentationHidden;

    internal IReadOnlyCollection<IslandHost> Hosts => _hosts.Values;

    public void Apply(TopologyDiff diff)
    {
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
            else if (retained.Changed)
            {
                host.Update(retained.Current);
            }
        }

        foreach (Surface surface in diff.Added)
        {
            Create(surface);
        }
    }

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

    public void SetPresentationHidden(bool hidden)
    {
        PresentationHidden = hidden;
        RefreshVisibility();
    }

    public void SetStatus(IslandStatus status)
    {
        _status = status;
        foreach (IslandHost host in _hosts.Values)
        {
            host.SetStatus(status);
        }
    }

    public void CollapseAll() => Collapse(_expanded);

    public void Dispose()
    {
        foreach (IslandHost host in _hosts.Values)
        {
            Release(host);
        }

        _hosts.Clear();
    }

    /// <summary>A passing pointer never steals an open card; only a click moves it.</summary>
    private void RequestExpand(IslandHost host, bool deliberate)
    {
        if (!Visible || _expanded == host || (_expanded is not null && !deliberate))
        {
            return;
        }

        Collapse(_expanded);
        if (host.TrySetExpanded(true))
        {
            _expanded = host;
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
            host = new IslandHost(surface);
            host.SetStatus(_status);
            host.ExpandRequested += RequestExpand;
            host.CollapseRequested += Collapse;
            host.SetVisible(Visible);
            _hosts.Add(surface.Id, host);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            host?.Dispose(); // Other displays keep working; the next refresh retries this one.
        }
    }

    private void Release(IslandHost host)
    {
        if (_expanded == host)
        {
            _expanded = null;
        }

        host.Dispose();
    }

    private void RefreshVisibility()
    {
        if (!Visible)
        {
            CollapseAll();
        }

        foreach (IslandHost host in _hosts.Values)
        {
            host.SetVisible(Visible);
        }
    }
}
