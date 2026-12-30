using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>
/// Owns one overlay HWND for one surface. Win32 is the only writer of its position:
/// WPF Left, Top, Width and Height are never assigned.
/// </summary>
internal sealed class IslandHost : IDisposable
{
    private static readonly Dip CornerRadius = new(18);

    private readonly IslandWindow _window = new();
    private readonly HwndSource _source;
    private readonly DispatcherTimer _hover;
    private Surface _surface;
    private EffectiveDisplay _display;
    private TimeSpan _hoverOpen;
    private TimeSpan _hoverClose;
    private readonly TaskHub _tasks;
    private IslandView _view;
    private TaskItem? _alert;
    private bool _redacted;
    private bool _requestedVisible;
    private bool _hasRoom;
    private bool _disposed;
    private (long Width, long Height, int Dpi) _clip;

    public IslandHost(Surface surface, EffectiveDisplay display, IslandSettings settings, TaskHub tasks)
    {
        _tasks = tasks;
        _surface = surface;
        _display = display;
        ApplyView(settings);
        _hover = new DispatcherTimer(DispatcherPriority.Input, _window.Dispatcher);
        _hover.Tick += OnHoverElapsed;
        Handle = new WindowInteropHelper(_window).EnsureHandle();
        _source = HwndSource.FromHwnd(Handle);
        _source.AddHook(OnMessage);
        _window.DpiChanged += OnDpiChanged;
        _window.MouseEnter += OnMouseEnter;
        _window.MouseLeave += OnMouseLeave;
        _window.MouseLeftButtonUp += OnClick;
        try
        {
            OverlayWindow.MakePassive(Handle);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>The flag is true for a deliberate click and false for hover.</summary>
    public event Action<IslandHost, bool>? ExpandRequested;

    public event Action<IslandHost>? CollapseRequested;

    public nint Handle { get; }

    public SurfaceId SurfaceId => _surface.Id;

    public Surface Surface => _surface;

    public bool HidesForFullscreen => _display.Fullscreen == FullscreenMode.Hide;

    internal bool IsShown => _window.IsVisible;

    public void Update(Surface surface, EffectiveDisplay display, IslandSettings settings)
    {
        _surface = surface;
        _display = display;
        ApplyView(settings);
        ApplyVisibility();
    }

    private PrivacyLevel Privacy => _redacted ? PrivacyLevel.Generic : _display.Privacy;

    public void RefreshTasks() => _window.SetTasks(_tasks, _tasks.Snapshot, Privacy);

    /// <summary>Withholds details while a display change is unconfirmed.</summary>
    public void SetRedacted(bool redacted)
    {
        if (_redacted != redacted)
        {
            _redacted = redacted;
            RefreshPrivacy();
        }
    }

    /// <summary>Shows one alert and runs the callback after its first rendered frame.</summary>
    public void ShowAlert(TaskItem task, bool inline, Action rendered)
    {
        _alert = task;
        _window.SetAlert(task, Privacy, inline);
        if (!inline)
        {
            SetView(IslandView.Banner);
        }

        // Loaded runs after Render, so the frame has been produced by then.
        _window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!_disposed && _alert == task && _window.IsVisible)
            {
                rendered();
            }
        });
    }

    public void HideAlert()
    {
        _alert = null;
        _window.SetAlert(null, Privacy, false);
        if (_view == IslandView.Banner)
        {
            SetView(IslandView.Compact);
        }
    }

    public void SetVisible(bool visible)
    {
        _requestedVisible = visible;
        ApplyVisibility();
    }

    /// <summary>Returns false when the surface is too small for a card.</summary>
    public bool TrySetExpanded(bool expanded)
    {
        _hover.Stop();
        if (expanded && !PlacementPolicy.FitsExpandedCard(_surface.Work, _surface.Dpi))
        {
            return false;
        }

        if (expanded && _view == IslandView.Banner)
        {
            HideAlert(); // The card already lists the task.
        }

        SetView(expanded ? IslandView.Expanded : IslandView.Compact);
        return true;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _hover.Stop();
        _hover.Tick -= OnHoverElapsed;
        _window.DpiChanged -= OnDpiChanged;
        _window.MouseEnter -= OnMouseEnter;
        _window.MouseLeave -= OnMouseLeave;
        _window.MouseLeftButtonUp -= OnClick;
        ExpandRequested = null;
        CollapseRequested = null;
        _source.RemoveHook(OnMessage);
        _window.Close();
    }

    private void ApplyView(IslandSettings settings)
    {
        _hoverOpen = TimeSpan.FromMilliseconds(settings.HoverOpenMs);
        _hoverClose = TimeSpan.FromMilliseconds(settings.HoverCloseMs);
        RefreshPrivacy();
    }

    private void RefreshPrivacy()
    {
        RefreshTasks();
        if (_alert is not null)
        {
            _window.SetAlert(_alert, Privacy, _view == IslandView.Expanded);
        }
    }

    private void SetView(IslandView view)
    {
        _hover.Stop();
        _view = view;
        _window.SetView(view);
        RefreshTasks();
        Place();
    }

    private void Place()
    {
        PanelSpec panel = _view switch
        {
            IslandView.Expanded => _display.Expanded,
            IslandView.Banner => _display.Banner,
            _ => _display.Compact,
        };
        PixelRect? target = PlacementPolicy.CalculateBounds(_surface.Work, _surface.Dpi, panel);
        _hasRoom = target is not null;
        if (target is null)
        {
            return;
        }

        // Resizing a transparent window that was never shown leaks GDI objects, so wait until it is needed.
        if (!_requestedVisible)
        {
            return;
        }

        // The first move puts the HWND on its monitor. Its own DPI then decides the final rectangle.
        MoveIfNeeded(target.Value);
        int dpi = OverlayWindow.GetDpi(Handle);
        if (dpi == 0)
        {
            throw new InvalidOperationException("The overlay handle is no longer valid.");
        }

        target = PlacementPolicy.CalculateBounds(_surface.Work, dpi, panel);
        _hasRoom = target is not null;
        if (target is not { } bounds)
        {
            return;
        }

        MoveIfNeeded(bounds);
        if (_clip != (bounds.Width, bounds.Height, dpi))
        {
            OverlayWindow.ClipToRoundedShape(
                Handle, (int)bounds.Width, (int)bounds.Height, (int)CornerRadius.ToPixels(dpi));
            _clip = (bounds.Width, bounds.Height, dpi);
        }
    }

    private void MoveIfNeeded(PixelRect bounds)
    {
        if (OverlayWindow.GetBounds(Handle) != bounds)
        {
            OverlayWindow.Move(Handle, bounds);
        }
    }

    private void ApplyVisibility()
    {
        Place(); // Does nothing to the window unless it should be visible.
        if (_requestedVisible && _hasRoom)
        {
            _window.Show();
            Place(); // Correct anything the framework adjusted while showing.
        }
        else
        {
            _hover.Stop();
            _window.Hide();
        }
    }

    // WPF applies the suggested rectangle first; correct it once afterwards.
    private void OnDpiChanged(object sender, DpiChangedEventArgs e) =>
        _window.Dispatcher.BeginInvoke(() =>
        {
            if (!_disposed)
            {
                Place();
            }
        });

    private void OnMouseEnter(object sender, MouseEventArgs e) => StartHover(_hoverOpen, _view == IslandView.Compact);

    private void OnMouseLeave(object sender, MouseEventArgs e) => StartHover(_hoverClose, _view == IslandView.Expanded);

    private void StartHover(TimeSpan delay, bool needed)
    {
        _hover.Stop();
        if (needed)
        {
            _hover.Interval = delay;
            _hover.Start();
        }
    }

    private void OnHoverElapsed(object? sender, EventArgs e)
    {
        _hover.Stop();
        if (_view == IslandView.Expanded && !_window.IsMouseOver)
        {
            CollapseRequested?.Invoke(this);
        }
        else if (_view == IslandView.Compact && _window.IsMouseOver)
        {
            ExpandRequested?.Invoke(this, false);
        }
    }

    private void OnClick(object sender, MouseButtonEventArgs e) => ExpandRequested?.Invoke(this, true);

    private static nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != OverlayWindow.WmMouseActivate)
        {
            return 0;
        }

        handled = true;
        return OverlayWindow.MaNoActivate;
    }
}
