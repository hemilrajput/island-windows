using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Island.Core.Alerts;
using Island.Core.Capture;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Media;
using Island.Core.Presentation;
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

    private readonly IslandWindow _window = new();
    private readonly HwndSource _source;
    private readonly DispatcherTimer _hover;
    private RecordingState _recording;
    private Surface _surface;
    private EffectiveDisplay _display;
    private TimeSpan _hoverOpen;
    private TimeSpan _hoverClose;
    private readonly IslandFeeds _feeds;
    private IslandView _view;
    private Alert? _alert;
    private bool _redacted;
    private bool _requestedVisible;
    private bool _motion;
    private bool _hasRoom;
    private int _restWidth; // Of the small island beside another clock, in DIPs.
    private CardPage _page = CardPage.Main;
    private (bool Playing, PrivacyLevel Privacy) _song;
    private int _cardHeight; // In DIPs. Only grows while a page is open, so it never shrinks away from the pointer.
    private int _controlsHeight; // From last time, because some controls answer late.
    private bool _filesOver; // Windows reports no ordinary pointer moves during a drag.
    private bool _wantsShelf; // The next card opens there.
    private Writing? _writing; // While the card has the keyboard.
    private (PlayerWindow Window, PlayerSite Site)? _site; // In place of the page.
    private int _siteWidth; // Of the widest one so far. The window grows once for it and stays, because each change shows for a moment.
    private nint _beforeSite; // Who had the keyboard before the website.
    private bool _siteTakesKeyboard; // Once it is there.
    private TaskbarLayout _taskbar = TaskbarLayout.Unknown;
    private TaskbarRoom? _room; // On the taskbar. Null while the island lies above it, as on a display without one.
    private bool _low; // The banner fits on the taskbar.
    private bool _disposed;
    private (PixelRect Shape, int Dpi, int Radius, ScreenEdge Touches)? _clip; // Relative to the window.

    /// <param name="Before">Who had the keyboard.</param>
    /// <param name="Whole">The card was opened with the keyboard, not only one text in it.</param>
    private sealed record Writing(nint Before, bool Whole);

    public IslandHost(Surface surface, EffectiveDisplay display, IslandSettings settings, IslandFeeds feeds)
    {
        _feeds = feeds;
        _surface = surface;
        _display = display;
        _hover = new DispatcherTimer(DispatcherPriority.Input, _window.Dispatcher);
        _hover.Tick += OnHoverElapsed;
        ApplyView(settings);
        Handle = new WindowInteropHelper(_window).EnsureHandle();
        _source = HwndSource.FromHwnd(Handle);
        _source.AddHook(OnMessage);
        _window.DpiChanged += OnDpiChanged;
        _window.MouseEnter += OnMouseEnter;
        _window.MouseLeave += OnMouseLeave;
        _window.MouseLeftButtonUp += OnClick;
        _window.CardRequested += OnCard;
        _window.TurnChanged += OnTurn;
        _window.PageRequested += OnPage;
        _window.SettingsRequested += OnSettings;
        _window.CalendarRequested += OnCalendar;
        _window.BoardRequested += OnBoard;
        _window.CaptureRequested += OnCapture;
        _window.RecordingRequested += OnRecording;
        _window.FilesOver += OnFilesOver;
        _window.FilesDropped += OnFilesDropped;
        _window.WritingRequested += OnWriting;
        _window.WritingFinished += OnWritten;
        _window.EscapePressed += OnEscape;
        _window.Deactivated += OnDeactivated;
        _window.SiteResized += OnSiteResized;
        _window.Media.PlayerRequested += OnPlayer;
        _window.Media.NamesRequested += OnNames;
        _window.Home.SiteRequested += OnPlayer;
        _window.Time.Grown += Grow;
        _window.Notes.Grown += Grow;
        _window.PrivacyRequested += OnPrivacy;
        _window.SourceRequested += OnSource;
        _window.Tasks.Grown += Grow;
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

    public event Action? CalendarRequested;

    public event Action<IslandHost>? BoardRequested;

    public event Action<IslandHost, CaptureKind>? CaptureRequested;

    /// <summary>Someone wants to record this display, or to stop the recording of any.</summary>
    public event Action<Surface>? RecordingRequested;

    /// <summary>Someone wants to see project names on this display.</summary>
    public event Action<IslandHost>? PrivacyRequested;

    /// <summary>Someone wants a music website, which needs a window of its own.</summary>
    public event Action<Surface, PlayerSite>? PlayerRequested;

    public event Action? SongNamesRequested;

    public event Action<IslandHost>? CollapseRequested;

    public nint Handle { get; }

    public SurfaceId SurfaceId => _surface.Id;

    public Surface Surface => _surface;

    /// <summary>The wallpaper changed, or the frosted look was switched.</summary>
    public void RefreshBackdrop() => _window.RefreshBackdrop();

    public bool IsInTaskbar => _display.Compact.InTaskbar;

    public bool HidesForFullscreen => _display.Fullscreen == FullscreenMode.Hide;

    internal bool IsShown => _window.IsVisible;

    public void Update(Surface surface, EffectiveDisplay display, IslandSettings settings)
    {
        bool moved = _surface != surface;
        _surface = surface;
        _display = display;
        _cardHeight = 0;
        ApplyView(settings);
        ApplyVisibility();
        if (moved && _page == CardPage.Controls)
        {
            _feeds.Controls.Open(OverlayWindow.GetMonitor(Handle)); // The old monitor handle no longer counts.
        }
    }

    /// <summary>The taskbar changed. An open card or banner stays where it is, and the small island moves afterwards.</summary>
    public void SetTaskbar(TaskbarLayout layout)
    {
        _taskbar = layout;
        if (_view == IslandView.Compact && FindRoom())
        {
            Place(true, MotionContent.Growth);
        }
    }

    private bool FindRoom()
    {
        TaskbarRoom? room = IsInTaskbar ? TaskbarPolicy.FindRoom(_surface, _taskbar) : null;
        if (_room == room)
        {
            return false;
        }

        _room = room;
        _low = room is not null && TaskbarPolicy.OnTaskbar(room, _surface.Dpi, _display.LowBanner) is { } banner
            && banner.Width >= new Dip(240).ToPixels(_surface.Dpi);
        _window.SetLow(_low);
        _window.SetBesideClock(IsBesideClock);
        MeasureRest();
        SetOutline();
        return true;
    }

    /// <summary>Next to the time on Island's own taskbar, where it looks like the other blocks.</summary>
    private bool IsBesideClock => _room?.HasClock == true && !_window.IsStrip;

    private Dip CornerRadius => IsBesideClock && _view != IslandView.Expanded ? new Dip(Math.Min(BarWindow.Corner, _display.CornerRadius.Value)) : _display.CornerRadius;

    private void SetOutline() => _window.SetOutline(CornerRadius.Value, _display.Compact.Touches, IsInTaskbar);

    private bool MeasureRest()
    {
        int before = _restWidth;
        _restWidth = IsBesideClock ? _window.MeasureRest() : 0;
        return before != _restWidth;
    }

    private void OnTurn()
    {
        if (MeasureRest() && _view == IslandView.Compact)
        {
            Place(true, MotionContent.Growth);
        }
    }

    private PrivacyReason Reason => _redacted ? PrivacyReason.Unverified : _display.Reason;

    private PrivacyLevel Privacy => Reason == PrivacyReason.None ? PrivacyLevel.Details : PrivacyLevel.Generic;

    internal CardPage Page => _page;

    /// <summary>
    /// Redraws everything the feeds decide. The card grows when the open page needs it, and shows the main page when what
    /// another page showed is gone.
    /// </summary>
    public void Refresh()
    {
        if (!KeepPage())
        {
            bool busy = _window.IsBusy;
            (bool, PrivacyLevel) song = (_feeds.Media.Current is not null, _feeds.SongPrivacy(Reason));
            if (_page == CardPage.Music && _song != song)
            {
                _cardHeight = 0; // The page changes a lot, so it takes the height it needs.
            }

            _song = song;
            Fill();
            Grow();
            if ((MeasureRest() | busy != _window.IsBusy) && _view == IslandView.Compact && !_window.IsStrip)
            {
                Place(true, MotionContent.Growth); // Wider for live signs, and back.
            }
        }
    }

    public void RefreshControls()
    {
        if (_window.IsStrip)
        {
            return; // Nothing on the strip depends on them.
        }

        if (_feeds.Controls.IsEnabled && _page == CardPage.Controls)
        {
            _window.SetControls(_feeds.Controls); // Often while a slider moves.
            Grow();
        }
        else if (_page == CardPage.Music && _feeds.Controls.IsEnabled && _window.Offers(CardPage.Controls))
        {
            _window.Media.ShowVolume(); // The same.
        }
        else
        {
            Refresh();
        }
    }

    /// <summary>The digits change every second, so they do not redraw everything else.</summary>
    public void RefreshRecording(RecordingStatus status)
    {
        if (_recording == status.State)
        {
            _window.SetRecording(status);
            return;
        }

        _recording = status.State;
        Refresh();
    }

    private void Fill() => _window.Update(_feeds, Reason);

    /// <summary>Makes room for new content. It joins a motion that someone started, and is not animated by itself.</summary>
    private void Grow()
    {
        if (Measure())
        {
            Place(_window.IsMoving, MotionContent.Growth);
        }
    }

    /// <summary>Asks the open page how tall it is, once, before anything moves. Returns whether it needs more room.</summary>
    private bool Measure()
    {
        PanelSpec room = _site is { } site ? _display.Site(site.Site.Width) : _display.Largest;
        if (_view != IslandView.Expanded || PlacementPolicy.CalculateBounds(_surface.Work, _surface.Dpi, room) is not { } largest)
        {
            return false;
        }

        int needed = (int)Math.Ceiling(_window.MeasureCard(largest.Width * 96.0 / _surface.Dpi));
        if (_site is not null)
        {
            return false; // As tall as the display allows, whatever is around it.
        }

        if (_page == CardPage.Controls)
        {
            _controlsHeight = needed;
        }

        bool taller = needed > _cardHeight;
        _cardHeight = Math.Max(_cardHeight, needed);
        return taller;
    }

    /// <summary>Does nothing while the card is closed.</summary>
    public void OpenPage(CardPage page) => OnPage(page);

    /// <summary>The feature behind the page is on, and this display may show it.</summary>
    public bool Offers(CardPage page) => CardPages.Keep(page, _feeds.Offers(Reason)) == page;

    private void OnPage(CardPage page)
    {
        if (_view == IslandView.Expanded && (page != _page || _site is not null))
        {
            ShowPage(page);
            Place(true, MotionContent.Page);
        }
    }

    /// <summary>Falls back to the main page when what is behind the open page is gone, or may not be shown here any more.</summary>
    private bool KeepPage()
    {
        CardPage page = CardPages.Keep(_page, _feeds.Offers(Reason));
        if (page == _page)
        {
            return false;
        }

        ShowPage(page);
        Place();
        return true;
    }

    /// <summary>The controls hold on to devices, so they open with their page and let go when it is left.</summary>
    private void ShowPage(CardPage page)
    {
        CloseSite();
        if (page == CardPage.Controls)
        {
            _feeds.Controls.Open(OverlayWindow.GetMonitor(Handle));
        }
        else if (_page == CardPage.Controls)
        {
            _feeds.Controls.Close();
        }

        _page = page;
        _cardHeight = page == CardPage.Controls ? _controlsHeight : 0;
        _window.ShowPage(page);
        Fill();
        Measure();
    }

    /// <summary>Withholds details while a display change is unconfirmed.</summary>
    public void SetRedacted(bool redacted)
    {
        if (_redacted != redacted)
        {
            _redacted = redacted;
            _cardHeight = 0;
            if (redacted)
            {
                OnWritten(); // Others can see it now.
            }

            RefreshPrivacy();
            Place(); // The open card is shorter without details.
        }
    }

    /// <summary>Shows one alert and runs the callback after its first rendered frame.</summary>
    public void ShowAlert(Alert alert, bool inline, Action rendered)
    {
        _alert = alert;
        _window.SetAlert(alert, Reason, inline, CanOpen(alert));
        // Strip notices replace only the counters. Keep the Tasks button and native region fixed.
        if (inline && !_window.IsStrip)
        {
            Grow(); // Makes room below the open page.
        }
        else if (!_window.IsStrip)
        {
            SetView(IslandView.Banner);
        }

        // Loaded runs after Render, so the frame has been produced by then.
        _window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!_disposed && _alert == alert && _window.IsVisible)
            {
                rendered();
            }
        });
    }

    private bool CanOpen(Alert alert) => alert switch
    {
        TaskAlert task => _feeds.Tasks.CanOpen(task.Transition.Task.Key),
        AppAlert app => app.Notice.AppId.Length > 0,
        _ => false,
    };

    public void HideAlert()
    {
        _alert = null;
        _window.SetAlert(null, Reason, false);
        if (_view == IslandView.Banner)
        {
            SetView(IslandView.Compact);
        }
        else if (_view == IslandView.Expanded)
        {
            _cardHeight = 0;
            Measure();
            Place();
        }
    }

    public void SetVisible(bool visible)
    {
        _requestedVisible = visible;
        ApplyVisibility();
    }

    /// <summary>Returns false when a deliberate open should use the shared task window.</summary>
    public bool TrySetExpanded(bool expanded)
    {
        _hover.Stop();
        if (expanded && (_window.IsStrip || !PlacementPolicy.FitsExpandedCard(_surface.Work, _surface.Dpi)))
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
        StopWriting(giveBack: true);
        CloseSite();
        if (_page == CardPage.Controls)
        {
            _feeds.Controls.Close();
        }

        _hover.Stop();
        _hover.Tick -= OnHoverElapsed;
        _window.DpiChanged -= OnDpiChanged;
        _window.MouseEnter -= OnMouseEnter;
        _window.MouseLeave -= OnMouseLeave;
        _window.MouseLeftButtonUp -= OnClick;
        _window.CardRequested -= OnCard;
        _window.PageRequested -= OnPage;
        _window.SettingsRequested -= OnSettings;
        _window.CalendarRequested -= OnCalendar;
        _window.BoardRequested -= OnBoard;
        _window.CaptureRequested -= OnCapture;
        _window.RecordingRequested -= OnRecording;
        _window.FilesOver -= OnFilesOver;
        _window.FilesDropped -= OnFilesDropped;
        _window.WritingRequested -= OnWriting;
        _window.WritingFinished -= OnWritten;
        _window.EscapePressed -= OnEscape;
        _window.Deactivated -= OnDeactivated;
        _window.SiteResized -= OnSiteResized;
        _window.Media.PlayerRequested -= OnPlayer;
        _window.Media.NamesRequested -= OnNames;
        _window.Home.SiteRequested -= OnPlayer;
        _window.Time.Grown -= Grow;
        _window.Notes.Grown -= Grow;
        _window.PrivacyRequested -= OnPrivacy;
        _window.SourceRequested -= OnSource;
        _window.Tasks.Grown -= Grow;
        ExpandRequested = null;
        SettingsRequested = null;
        CalendarRequested = null;
        BoardRequested = null;
        CaptureRequested = null;
        RecordingRequested = null;
        PrivacyRequested = null;
        PlayerRequested = null;
        SongNamesRequested = null;
        CollapseRequested = null;
        _source.RemoveHook(OnMessage);
        _window.Home.Clear(); // Stops measuring the PC.
        _window.Close();
    }

    private void ApplyView(IslandSettings settings)
    {
        bool strip = settings.Shape == IslandShape.TaskStrip;
        if (_window.IsStrip != strip)
        {
            _hover.Stop();
            _window.SetAlert(null, PrivacyReason.Unverified, false);
            _window.SetStrip(strip);
            _view = !strip && _alert is not null ? IslandView.Banner : IslandView.Compact;
            _window.SetView(_view);
        }

        _hoverOpen = TimeSpan.FromMilliseconds(settings.HoverOpenMs);
        _hoverClose = TimeSpan.FromMilliseconds(settings.HoverCloseMs);
        _motion = settings.Motion == MotionMode.System;
        _window.SetOptions(_motion, settings.Capture, settings.Surface == IslandSurface.Black, settings.TakeTurns);
        FindRoom();
        SetOutline();
        RefreshPrivacy();
    }

    private void RefreshPrivacy()
    {
        Refresh();
        if (_alert is not null)
        {
            _window.SetAlert(_alert, Reason, _view == IslandView.Expanded, CanOpen(_alert));
            Grow();
        }
    }

    private void SetView(IslandView view)
    {
        _hover.Stop();
        if (view != IslandView.Expanded)
        {
            StopWriting(giveBack: true);
        }

        bool changed = _view != view;
        _view = view;
        if (view == IslandView.Compact)
        {
            FindRoom();
        }

        _window.SetView(view);
        SetOutline();
        if (view != IslandView.Expanded)
        {
            ShowPage(CardPage.Main);
        }
        else if (changed)
        {
            ShowPage(_wantsShelf && _feeds.Shelf.IsEnabled ? CardPage.Shelf
                : CardPages.Opening(_feeds.Tasks.Snapshot.Status, _feeds.Offers(Reason), _feeds.Time.HasDue));
            _wantsShelf = false;
        }

        if (changed || !_window.IsMoving)
        {
            Place(changed);
        }

        StartHover(_hoverClose, view == IslandView.Expanded && IsOnTaskbar); // The card opened away from the pointer.
    }

    /// <summary>Replaced in tests, because the answer depends on the Windows animation setting.</summary>
    internal static Func<bool> SystemAllowsMotion { get; set; } = () => SystemParameters.ClientAreaAnimation;

    internal bool IsMoving => _window.IsMoving;

    public bool IsExpanded => _view == IslandView.Expanded;

    /// <summary>Only a change of view is animated. Everything else ends any motion and applies at once.</summary>
    private void Place(bool animate = false, MotionContent content = MotionContent.All)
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
        PixelRect? before = OverlayWindow.GetBounds(Handle);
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

        double scale = dpi / 96.0;
        MoveIfNeeded(stage);
        if (animate && before is { } old && (old.Left != stage.Left || old.Top != stage.Top) && _clip is { } drawn && drawn.Dpi == dpi)
        {
            int x = old.Left - stage.Left, y = old.Top - stage.Top; // The motion starts where the shape is on the screen.
            _window.Shift(x / scale, y / scale);
            Clip(new PixelRect(drawn.Shape.Left + x, drawn.Shape.Top + y, drawn.Shape.Right + x, drawn.Shape.Bottom + y), dpi);
        }

        _window.SetBackdrop(new Size(stage.Width / scale, stage.Height / scale), surface => _feeds.Wallpaper.Behind(stage, surface));
        PixelRect target = Within(bounds, stage);
        var shape = new Rect(target.Left / scale, target.Top / scale, target.Width / scale, target.Height / scale);
        if (animate && _motion && _window.IsVisible && _clip is { } clip && clip.Dpi == dpi && SystemAllowsMotion())
        {
            bool grows = shape.Width * shape.Height > _window.ShapeBounds.Width * _window.ShapeBounds.Height;
            PixelRect reach = Union(clip.Shape, target);
            int spill = 1 + (int)Math.Ceiling(Math.Max(reach.Width, reach.Height) * Spring.Overshoot);
            Clip( // Transparent pixels take no clicks meanwhile.
                new PixelRect(
                    Math.Max(0, reach.Left - spill), Math.Max(0, reach.Top - spill),
                    (int)Math.Min(stage.Width, reach.Right + spill), (int)Math.Min(stage.Height, reach.Bottom + spill)), dpi);
            _window.StartMotion(shape, TimeSpan.FromMilliseconds(grows ? 420 : 350), () =>
            {
                Clip(target, dpi);
                PlaceSite();
            }, content);
            return;
        }

        _window.SetShape(shape);
        Clip(target, dpi);
        PlaceSite();
    }

    private PixelRect? Bounds(int dpi) => Bounds(_view, dpi);

    private PixelRect? Bounds(IslandView view, int dpi) => view switch
    {
        IslandView.Expanded => Large(_site is { } site ? _display.Site(site.Site.Width) : _display.Expanded(new Dip(_cardHeight)), dpi),
        IslandView.Banner => _low ? Small(_display.LowBanner, dpi) : Large(_display.Banner, dpi),
        _ when IsBesideClock => Small(Widest with { Width = new Dip(Math.Min(_restWidth, Widest.Width.Value)) }, dpi),
        _ => Small(_window is { IsBusy: true, IsStrip: false } ? Widest : _display.Compact, dpi),
    };

    /// <summary>The small island at its widest. As high as the blocks beside it on Island's own taskbar.</summary>
    private PanelSpec Widest => IsBesideClock ? _display.Active with { Height = new Dip(BarWindow.BlockHeight) } : _display.Active;

    /// <summary>On the taskbar when the island belongs there and has room.</summary>
    private PixelRect? Small(PanelSpec panel, int dpi) =>
        (_room is { } room ? TaskbarPolicy.OnTaskbar(room, dpi, panel) : null) ?? PlacementPolicy.CalculateBounds(_surface.Work, dpi, panel);

    /// <summary>Never on the taskbar.</summary>
    private PixelRect? Large(PanelSpec panel, int dpi) =>
        _room is { } room && TaskbarPolicy.OnTaskbar(room, dpi, _display.Compact) is { } small
            ? TaskbarPolicy.Above(_surface.Work, dpi, panel, small, room.AtEnd)
            : PlacementPolicy.CalculateBounds(_surface.Work, dpi, panel);

    /// <summary>
    /// The window has room for every view, and only its region and drawn shape change between them.
    /// Resizing it would show the old picture in the wrong place for one frame.
    /// </summary>
    private PixelRect? Stage(int dpi) => _window.IsStrip ? Bounds(IslandView.Compact, dpi) :
        Small(_display.Compact, dpi) is { } compact
        && Small(Widest, dpi) is { } active
        && Bounds(IslandView.Banner, dpi) is { } banner
        && Large(_siteWidth > 0 ? _display.Site(new Dip(_siteWidth)) : _display.Largest, dpi) is { } card
            ? Union(Union(Union(compact, active), banner), card) : null;

    private static PixelRect Union(PixelRect a, PixelRect b) => new(
        Math.Min(a.Left, b.Left), Math.Min(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));

    private static PixelRect Within(PixelRect r, PixelRect stage) =>
        new(r.Left - stage.Left, r.Top - stage.Top, r.Right - stage.Left, r.Bottom - stage.Top);

    private void Clip(PixelRect shape, int dpi)
    {
        var clip = (shape, dpi, (int)CornerRadius.ToPixels(dpi), _display.Compact.Touches);
        // Windows was once seen without the shape, for a reason nobody found. Without it the empty part would be in the way.
        if (_clip != clip || !OverlayWindow.IsClipped(Handle))
        {
            OverlayWindow.ClipToRoundedShape(Handle, shape, clip.Item3, clip.Touches);
            _clip = clip;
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
            StopWriting(giveBack: true);
            CloseSite();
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

    /// <summary>A file from the shelf is on its way out, so only the drag knows where the pointer is.</summary>
    private bool IsPointerOver => _filesOver || (_window.IsMouseOver && !_window.Shelf.IsDragging);

    /// <summary>
    /// The card opens above the taskbar, so the pointer that opened it still rests where the small island was. That
    /// place, and the way from there to the card, keep it open. So does the block with the time, which can open it too.
    /// </summary>
    private bool IsOnTaskbar => _room is not null && Small(_display.Active, _surface.Dpi) is { } small
        && PointerIsIn(small with { Right = IsBesideClock ? _surface.Bounds.Right : small.Right, Top = _surface.Work.Bottom - (int)new Dip(8).ToPixels(_surface.Dpi), Bottom = _surface.Bounds.Bottom });

    /// <summary>Held files open the small island on the shelf after the usual delay, and leaving closes it as usual.</summary>
    private void OnFilesOver(bool over)
    {
        if (_filesOver == over)
        {
            return;
        }

        _filesOver = over;
        bool accepts = over && !_window.Shelf.IsDragging;
        _window.Shelf.ShowTarget(accepts);
        if (!over)
        {
            StartHover(_hoverClose, _view == IslandView.Expanded);
        }
        else if (_view == IslandView.Compact)
        {
            StartHover(_hoverOpen, true);
        }
        else
        {
            _hover.Stop();
            if (accepts)
            {
                OnPage(CardPage.Shelf);
            }
        }
    }

    private async void OnFilesDropped(string[] files)
    {
        _hover.Stop();
        Mouse.Synchronize(); // The pointer is here, although the drag kept that from the window.
        if (_view == IslandView.Compact)
        {
            _wantsShelf = true;
            ExpandRequested?.Invoke(this, false);
            _wantsShelf = false; // Also when another card is open, or there is no room for one.
        }

        (_, int refused) = await _feeds.Shelf.AddAsync(files);
        if (!_disposed)
        {
            _window.Shelf.Explain(refused);
        }
    }

    /// <summary>
    /// The card becomes the website, as wide as that needs. Its window follows the card and leaves with it, and what it
    /// plays goes on. False while the card is closed.
    /// </summary>
    public bool OpenSite(PlayerWindow window, PlayerSite site)
    {
        if (_view != IslandView.Expanded)
        {
            return false;
        }

        _siteTakesKeyboard = _writing is { Whole: true };
        nint before = _writing?.Before ?? OverlayWindow.GetKeyboardOwner();
        StopWriting(giveBack: false);
        bool same = _site?.Window == window;
        if (!same)
        {
            ShowPage(CardPage.Main); // Leaves another website, and the controls.
            _beforeSite = before;
            window.Concealing += OnSiteGone;
            window.Deactivated += OnSiteLeft;
        }

        _hover.Stop();
        _site = (window, site);
        _siteWidth = Math.Max(_siteWidth, site.Width.Value);
        _window.ShowSite();
        Fill();
        Measure();
        Place(!same, MotionContent.Page);
        return true;
    }

    /// <summary>The windows that make up this island now.</summary>
    public IEnumerable<nint> Handles => _site is { Window.IsVisible: true } site ? [Handle, site.Window.Handle] : [Handle];

    /// <summary>Puts the website on the page once the card has its size.</summary>
    private void PlaceSite()
    {
        if (_site is not { } site || _window.IsMoving || !_window.IsVisible || OverlayWindow.GetBounds(Handle) is not { } stage)
        {
            return;
        }

        _window.UpdateLayout();
        Rect area = _window.SiteBounds;
        double scale = OverlayWindow.GetDpi(Handle) / 96.0;
        var bounds = new PixelRect(
            stage.Left + (int)Math.Round(area.Left * scale), stage.Top + (int)Math.Round(area.Top * scale),
            stage.Left + (int)Math.Round(area.Right * scale), stage.Top + (int)Math.Round(area.Bottom * scale));
        if (!bounds.IsValid)
        {
            return;
        }

        if (site.Window.IsShowing(site.Site))
        {
            site.Window.MoveTo(bounds);
            return;
        }

        site.Window.Open(site.Site, bounds, _window);
        _ = OverlayWindow.ExcludeFromCapture(site.Window.Handle, _feeds.Recording?.Status.IsActive == true);
        if (_siteTakesKeyboard)
        {
            _siteTakesKeyboard = false;
            _ = KeyboardAccess.Take(site.Window.Handle);
        }
    }

    /// <summary>Takes the website away. The card is about to show something else.</summary>
    private void CloseSite()
    {
        if (_site is { } site)
        {
            LeaveSite(site.Window);
            site.Window.Conceal();
        }
    }

    private void LeaveSite(PlayerWindow window)
    {
        _site = null;
        window.Concealing -= OnSiteGone;
        window.Deactivated -= OnSiteLeft;
        if (window.IsActive)
        {
            KeyboardAccess.Give(window.Handle, _beforeSite); // Otherwise Windows would hand it to the island.
        }
    }

    /// <summary>Closed by its own button or key, or because this display may not show it any more.</summary>
    private void OnSiteGone()
    {
        if (_site is { } site)
        {
            LeaveSite(site.Window);
            CollapseRequested?.Invoke(this);
            if (_view == IslandView.Expanded)
            {
                ShowPage(CardPages.First(_feeds.Offers(Reason)));
                Place();
            }
        }
    }

    /// <summary>The user went on to another window.</summary>
    private void OnSiteLeft(object? sender, EventArgs e) => _window.Dispatcher.BeginInvoke(() =>
    {
        if (_site is { } site && !site.Window.IsActive)
        {
            nint now = OverlayWindow.GetKeyboardOwner();
            _beforeSite = now == 0 || now == Handle ? _beforeSite : now;
            StartHover(_hoverClose, !IsPointerOver);
        }
    });

    /// <summary>Not from inside the layout that found out.</summary>
    private void OnSiteResized() => _window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, PlaceSite);

    private static bool IsPointerIn(nint window) => OverlayWindow.GetBounds(window) is { } area && PointerIsIn(area);

    /// <summary>Replaced in tests, because the pointer belongs to whoever uses the PC.</summary>
    internal static Func<PixelRect, bool> PointerIsIn { get; set; } = DesktopObserver.IsPointerIn;

    /// <summary>Replaced in tests, so they never take the keyboard from anyone.</summary>
    internal static (Func<nint, nint?> Take, Action<nint, nint> Give) KeyboardAccess { get; set; } = (OverlayWindow.TakeKeyboard, OverlayWindow.GiveKeyboard);

    /// <summary>The card has the keyboard, so it stays open.</summary>
    public bool HasKeyboard => _writing is not null;

    /// <summary>For someone who opened the card with the keyboard. Everything on it can be reached.</summary>
    public void TakeKeyboard()
    {
        if (StartWriting(whole: true))
        {
            _window.FocusFirst();
        }
    }

    /// <summary>
    /// The island is passive: it never takes the keyboard by itself, and a click on it leaves the keyboard where it is.
    /// Only a click into a text, or opening the card with the keyboard, changes that until it is over.
    /// </summary>
    private bool StartWriting(bool whole)
    {
        if (_writing is not null || _view != IslandView.Expanded || !_window.IsVisible)
        {
            return false;
        }

        _hover.Stop();
        OverlayWindow.AllowKeyboard(Handle, true);
        if (KeyboardAccess.Take(Handle) is { } before)
        {
            _writing = new Writing(before, whole);
            return true;
        }

        OverlayWindow.AllowKeyboard(Handle, false); // Windows refused.
        return false;
    }

    /// <summary>What was typed is saved in any case.</summary>
    public void StopWriting(bool giveBack)
    {
        _window.Notes.Keep();
        if (_writing is not { } writing)
        {
            return;
        }

        _writing = null;
        _window.StopWriting();
        OverlayWindow.AllowKeyboard(Handle, false);
        if (giveBack)
        {
            KeyboardAccess.Give(Handle, writing.Before);
        }
    }

    private void OnWriting() => StartWriting(whole: false);

    private void OnWritten()
    {
        if (_writing is { Whole: false })
        {
            StopWriting(giveBack: true);
            StartHover(_hoverClose, !IsPointerOver);
        }
    }

    private void OnEscape()
    {
        bool closes = _writing is null or { Whole: true } || !IsPointerOver;
        StopWriting(giveBack: true);
        if (closes)
        {
            CollapseRequested?.Invoke(this);
        }
    }

    /// <summary>The user went on to another window, which keeps the keyboard.</summary>
    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (_writing is not null)
        {
            StopWriting(giveBack: false);
            StartHover(_hoverClose, !IsPointerOver);
        }
    }

    private void OnNames() => SongNamesRequested?.Invoke();

    private void OnPlayer(PlayerSite site) => PlayerRequested?.Invoke(_surface, site);

    private void OnMouseEnter(object sender, MouseEventArgs e) => StartHover(_hoverOpen, _view == IslandView.Compact);

    private void OnMouseLeave(object sender, MouseEventArgs e) => StartHover(_hoverClose, _view == IslandView.Expanded);

    private void StartHover(TimeSpan delay, bool needed)
    {
        _hover.Stop();
        if (!_window.IsStrip && needed)
        {
            _hover.Interval = delay;
            _hover.Start();
        }
    }

    private void OnHoverElapsed(object? sender, EventArgs e)
    {
        _hover.Stop();
        if (_site is { } site && (site.Window.IsActive || IsPointerIn(site.Window.Handle)))
        {
            // A website doesn't say when the pointer leaves it. With the keyboard it stays open anyway, until that goes.
            StartHover(_hoverClose, !site.Window.IsActive);
        }
        else if (_view == IslandView.Expanded && !IsPointerOver)
        {
            if (IsOnTaskbar)
            {
                StartHover(_hoverClose, true); // No window says when the pointer leaves that place.
            }
            else if (_writing is null) // It stays open for someone who types, wherever the pointer is.
            {
                CollapseRequested?.Invoke(this);
            }
        }
        else if (_view == IslandView.Compact && IsPointerOver)
        {
            _wantsShelf = _filesOver;
            ExpandRequested?.Invoke(this, false);
            _wantsShelf = false;
        }
    }

    private void OnBoard() => BoardRequested?.Invoke(this);

    private void OnCapture(CaptureKind kind) => CaptureRequested?.Invoke(this, kind);

    private void OnRecording() => RecordingRequested?.Invoke(_surface);

    private void OnCalendar() => CalendarRequested?.Invoke();

    private void OnSettings() => SettingsRequested?.Invoke(this);

    private void OnPrivacy() => PrivacyRequested?.Invoke(this);

    /// <summary>A click asked for it, so the window it is about may come to the front.</summary>
    private void OnSource()
    {
        if (_alert is TaskAlert task)
        {
            _feeds.Tasks.Open(task.Transition.Task.Key);
        }
        else if (_alert is AppAlert app)
        {
            NoticeHub.OpenApp(app.Notice);
        }
    }

    private void OnCard(bool open)
    {
        if (open)
        {
            ExpandRequested?.Invoke(this, true);
        }
        else if (_view == IslandView.Expanded)
        {
            CollapseRequested?.Invoke(this);
        }
    }

    private void OnClick(object sender, MouseButtonEventArgs e)
    {
        // The strip has a real Tasks button. Its counters and notices are passive.
        if (!_window.IsStrip)
        {
            ExpandRequested?.Invoke(this, true);
        }
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != OverlayWindow.WmMouseActivate || _writing is not null)
        {
            return 0;
        }

        handled = true;
        return OverlayWindow.MaNoActivate;
    }
}
