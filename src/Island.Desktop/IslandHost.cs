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
    private readonly IslandFeeds _feeds;
    private IslandView _view;
    private TaskItem? _alert;
    private bool _redacted;
    private bool _personalAvailable;
    private bool _requestedVisible;
    private bool _motion;
    private bool _hasRoom;
    private bool _hasMedia;
    private bool _controlsOpen;
    private bool _disposed;
    private (PixelRect Shape, int Dpi)? _clip; // Relative to the window.

    public IslandHost(Surface surface, EffectiveDisplay display, IslandSettings settings, IslandFeeds feeds)
    {
        _feeds = feeds;
        _hasMedia = feeds.Media.Current is not null;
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
        _window.ControlsRequested += OnControls;
        _window.Tasks.SettingsRequested += OnSettings;
        _window.Tasks.PersonalRequested += OnPersonal;
        _window.Tasks.TestRequested += OnTest;
        _window.Tasks.IntegrationsRequested += OnIntegrations;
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

    public event Action<IslandHost>? SettingsRequested;

    public event Action<IslandHost>? PersonalRequested;

    public event Action? TestRequested;

    public event Action? IntegrationsRequested;

    public event Action<IslandHost>? CollapseRequested;

    public nint Handle { get; }

    public SurfaceId SurfaceId => _surface.Id;

    public Surface Surface => _surface;

    public bool HidesForFullscreen => _display.Fullscreen == FullscreenMode.Hide;

    internal bool IsShown => _window.IsVisible;

    public void Update(Surface surface, EffectiveDisplay display, IslandSettings settings)
    {
        bool moved = _surface != surface;
        _surface = surface;
        _display = display;
        ApplyView(settings);
        ApplyVisibility();
        if (moved && _controlsOpen)
        {
            _feeds.Controls.Open(OverlayWindow.GetMonitor(Handle)); // The old monitor handle no longer counts.
        }
    }

    private PrivacyReason Reason => _redacted ? PrivacyReason.Unverified : _display.Reason;

    private PrivacyLevel Privacy => Reason == PrivacyReason.None ? PrivacyLevel.Details : PrivacyLevel.Generic;

    private bool OffersPersonal => _personalAvailable && !_redacted && Reason != PrivacyReason.None;

    public void RefreshTasks()
    {
        TaskSnapshot tasks = _feeds.Tasks.Snapshot;
        _window.SetTasks(_feeds.Tasks, tasks, Reason, OffersPersonal);
        _window.SetMedia(_feeds.Media, tasks.Status, Privacy);
        _window.SetMicrophone(_feeds.Microphone, _feeds.Sensors.Current, Privacy);
    }

    public void RefreshControls()
    {
        if (_controlsOpen && !_feeds.Controls.IsEnabled)
        {
            CloseControls();
            RefreshTasks();
            Place();
        }

        _window.SetControls(_feeds.Controls);
    }

    private void OnControls()
    {
        if (_controlsOpen)
        {
            CloseControls();
        }
        else if (_view == IslandView.Expanded)
        {
            _controlsOpen = true;
            _window.ShowControls(true);
            _feeds.Controls.Open(OverlayWindow.GetMonitor(Handle));
        }

        RefreshTasks();
        Place(true);
    }

    /// <summary>Lets go of every device, because nothing is on screen to need it.</summary>
    private void CloseControls()
    {
        if (_controlsOpen)
        {
            _controlsOpen = false;
            _feeds.Controls.Close();
            _window.ShowControls(false);
        }
    }

    public void RefreshMedia()
    {
        RefreshTasks(); // The small island returns to its task text when a song ends.
        if (_hasMedia != _feeds.Media.Current is not null)
        {
            _hasMedia = !_hasMedia;
            Place(); // The controls need their own row.
        }
    }

    /// <summary>Whether another display may show the details withheld here.</summary>
    public void SetPersonalAvailable(bool available)
    {
        if (_personalAvailable != available)
        {
            _personalAvailable = available;
            RefreshTasks();
            Place(); // The offer needs its own row.
        }
    }

    public void Explain(string text) => _window.Tasks.Explain(text);

    /// <summary>Withholds details while a display change is unconfirmed.</summary>
    public void SetRedacted(bool redacted)
    {
        if (_redacted != redacted)
        {
            _redacted = redacted;
            RefreshPrivacy();
            Place(); // The open card is shorter without details.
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
        CloseControls();
        _hover.Stop();
        _hover.Tick -= OnHoverElapsed;
        _window.DpiChanged -= OnDpiChanged;
        _window.MouseEnter -= OnMouseEnter;
        _window.MouseLeave -= OnMouseLeave;
        _window.MouseLeftButtonUp -= OnClick;
        _window.ControlsRequested -= OnControls;
        _window.Tasks.SettingsRequested -= OnSettings;
        _window.Tasks.PersonalRequested -= OnPersonal;
        _window.Tasks.TestRequested -= OnTest;
        _window.Tasks.IntegrationsRequested -= OnIntegrations;
        ExpandRequested = null;
        SettingsRequested = null;
        PersonalRequested = null;
        TestRequested = null;
        IntegrationsRequested = null;
        CollapseRequested = null;
        _source.RemoveHook(OnMessage);
        _window.Close();
    }

    private void ApplyView(IslandSettings settings)
    {
        _hoverOpen = TimeSpan.FromMilliseconds(settings.HoverOpenMs);
        _hoverClose = TimeSpan.FromMilliseconds(settings.HoverCloseMs);
        _motion = settings.Motion == MotionMode.System;
        RefreshPrivacy();
        _window.SetControls(_feeds.Controls);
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
        bool changed = _view != view;
        if (view != IslandView.Expanded)
        {
            CloseControls();
        }

        _view = view;
        _window.SetView(view);
        RefreshTasks();
        if (changed || !_window.IsMoving)
        {
            Place(changed);
        }
    }

    /// <summary>Replaced in tests, because the answer depends on the Windows animation setting.</summary>
    internal static Func<bool> SystemAllowsMotion { get; set; } = () => SystemParameters.ClientAreaAnimation;

    internal bool IsMoving => _window.IsMoving;

    /// <summary>Only a change of view is animated. Everything else ends any motion and applies at once.</summary>
    private void Place(bool animate = false)
    {
        _hasRoom = Bounds(_surface.Dpi) is not null;

        // Resizing a transparent window that was never shown leaks GDI objects, so wait until it is needed.
        if (!_hasRoom || !_requestedVisible)
        {
            _window.StopMotion();
            return;
        }

        // The first move puts the HWND on its monitor. Its own DPI then decides the final rectangle.
        // Skip it when the window is already there, or a display with another DPI would resize it twice.
        int dpi = OverlayWindow.GetDpi(Handle);
        if (dpi != 0 && OverlayWindow.GetBounds(Handle) != Stage(dpi) && Stage(_surface.Dpi) is { } first)
        {
            MoveIfNeeded(first);
            dpi = OverlayWindow.GetDpi(Handle);
        }

        if (dpi == 0)
        {
            throw new InvalidOperationException("The overlay handle is no longer valid.");
        }

        _hasRoom = Bounds(dpi) is not null;
        if (Bounds(dpi) is not { } bounds || Stage(dpi) is not { } stage)
        {
            _window.StopMotion();
            return;
        }

        MoveIfNeeded(stage);
        double scale = dpi / 96.0;
        PixelRect target = Within(bounds, stage);
        var shape = new Rect(target.Left / scale, target.Top / scale, target.Width / scale, target.Height / scale);
        if (animate && _motion && _window.IsVisible && _clip is { } clip && clip.Dpi == dpi && SystemAllowsMotion())
        {
            bool grows = shape.Width * shape.Height > _window.ShapeBounds.Width * _window.ShapeBounds.Height;
            Clip(Union(clip.Shape, target), dpi); // Transparent pixels take no clicks meanwhile.
            _window.StartMotion(shape, TimeSpan.FromMilliseconds(grows ? 240 : 180), () => Clip(target, dpi));
            return;
        }

        _window.SetShape(shape);
        Clip(target, dpi);
    }

    private PixelRect? Bounds(int dpi) => Bounds(_view, dpi);

    private PixelRect? Bounds(IslandView view, int dpi) => PlacementPolicy.CalculateBounds(_surface.Work, dpi, view switch
    {
        IslandView.Expanded => _display.Expanded(Privacy, OffersPersonal, _hasMedia, _controlsOpen),
        IslandView.Banner => _display.Banner,
        _ => _display.Compact,
    });

    /// <summary>
    /// The window has room for every view, and only its region and drawn shape change between them.
    /// Resizing it would show the old picture in the wrong place for one frame.
    /// </summary>
    private PixelRect? Stage(int dpi) =>
        Bounds(IslandView.Compact, dpi) is { } compact && Bounds(IslandView.Banner, dpi) is { } banner
        && PlacementPolicy.CalculateBounds(_surface.Work, dpi, _display.Expanded(PrivacyLevel.Details, media: true, controls: true)) is { } card
            ? Union(Union(compact, banner), card) : null;

    private static PixelRect Union(PixelRect a, PixelRect b) => new(
        Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));

    private static PixelRect Within(PixelRect r, PixelRect stage) =>
        new(r.Left - stage.Left, r.Top - stage.Top, r.Right - stage.Left, r.Bottom - stage.Top);

    private void Clip(PixelRect shape, int dpi)
    {
        if (_clip != (shape, dpi))
        {
            OverlayWindow.ClipToRoundedShape(Handle, shape, (int)CornerRadius.ToPixels(dpi));
            _clip = (shape, dpi);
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

    private void OnSettings() => SettingsRequested?.Invoke(this);

    private void OnTest() => TestRequested?.Invoke();

    private void OnIntegrations() => IntegrationsRequested?.Invoke();

    private void OnPersonal() => PersonalRequested?.Invoke(this);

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
