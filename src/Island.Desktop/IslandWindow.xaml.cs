using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Island.Core.Alerts;
using Island.Core.Audio;
using Island.Core.Capture;
using Island.Core.Geometry;
using Island.Core.Pc;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Core.Time;

namespace Island.Desktop;

internal enum IslandView { Compact, Banner, Expanded }

/// <summary>What fades in while the shape moves: everything, only the page, or nothing new.</summary>
internal enum MotionContent { All, Page, Growth }

/// <summary>View only. Size, position and lifetime belong to <see cref="IslandHost"/>.</summary>
internal partial class IslandWindow : Window
{
    private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(IslandWindow),
        new PropertyMetadata(1.0, (d, e) => ((IslandWindow)d).DrawMotion((double)e.NewValue)));

    /// <summary>Lets a theme switch redraw the cover's colours, which depend on the surface behind them.</summary>
    private static readonly DependencyProperty SurfaceProperty = DependencyProperty.Register(
        "Surface", typeof(Brush), typeof(IslandWindow),
        new PropertyMetadata(null, (d, _) => ((IslandWindow)d).ShowLook()));

    private IslandView _view = IslandView.Compact;
    private CardPage _page = CardPage.Tasks;
    private Motion? _motion;
    private bool _attached;
    private readonly Ticker _digits, _minute, _turn;
    private readonly IslandTurns _turns = new();
    private readonly TranslateTransform _rise = new();
    private bool _takesTurns = true;
    private Summing? _summing; // What the small island draws from. Null on the strip.
    private TimeHub? _glancing; // Set while the small island shows the clock.
    private TimeHub? _counting; // Set while the small island shows the timer.
    private CardContent _content = new();
    private MicrophoneHub? _microphone;
    private bool _isTight;
    private ImageSource? _cover;
    private object? _look; // A CoverLook, the picture of the frosted look, one of the black looks, or null for the plain surface.
    private bool _black;
    private ImageBrush? _frost;
    private Size _stage;
    private Func<Rgb, ImageSource?>? _backdrop;

    private static readonly TimeSpan TurnTime = TimeSpan.FromMilliseconds(260);

    // Pure black, with a faint line around it only while it is larger than the small island.
    private static readonly object BlackAtRest = new(), BlackOpen = new();

    private sealed record Summing(IslandFeeds Feeds, PrivacyLevel Privacy, string? Song);

    private sealed record Motion(Rect From, Rect To, UIElement Content, double Opacity);

    public IslandWindow()
    {
        InitializeComponent();
        SetResourceReference(SurfaceProperty, "Island.Surface");
        _digits = new Ticker(Compact, () => _counting?.Timer?.NextChangeAt(_counting.Now), ShowDigits);
        _minute = new Ticker(Compact, () => _glancing is null ? null : TimeText.UntilNextMinute(_glancing.Now), ShowClock);
        _turn = new Ticker(Compact, () => _summing is { } from ? _turns.Remaining(from.Feeds.Time.Now) : null, NextTurn);
        foreach (UIElement part in TurnParts)
        {
            part.RenderTransform = _rise;
        }

        Home.PageRequested += page => PageRequested?.Invoke(page);
        Home.SettingsRequested += () => SettingsRequested?.Invoke();
        Clips.CaptureRequested += () => CaptureRequested?.Invoke(CaptureKind.Picture);
        Controls.CaptureRequested += kind => CaptureRequested?.Invoke(kind);
        Controls.RecordingRequested += () => RecordingRequested?.Invoke();
    }

    public event Action<CaptureKind>? CaptureRequested;

    /// <summary>Someone wants to start a recording, or to stop it.</summary>
    public event Action? RecordingRequested;

    /// <summary>What Settings say about moving things and about screenshots.</summary>
    public void SetOptions(bool motion, bool capture, bool black = false, bool takesTurns = true)
    {
        _takesTurns = takesTurns;
        Media.AllowsMotion = motion;
        Clips.SetCapture(capture);
        Controls.SetCapture(capture);
        if (_black != black)
        {
            _black = black;
            ShowLook();
        }
    }

    /// <summary>Something is going on that the small island shows, so it takes a little more room.</summary>
    public bool IsBusy { get; private set; }

    /// <summary>Assistive technology asks to open (true) or close the card.</summary>
    public event Action<bool>? CardRequested;

    public bool IsStrip { get; private set; }

    public void SetStrip(bool enabled)
    {
        IsStrip = enabled;
        if (enabled)
        {
            Summary.Text = ShortSummary.Text = string.Empty;
            AutomationProperties.SetName(ShortSummary, string.Empty);
            ShowCover(null);
            _counting = _glancing = null;
            _summing = null;
            _digits.Restart();
            _minute.Restart();
            _turn.Restart();
        }

        Strip.Visibility = Show(enabled);
        Compact.Visibility = Show(!enabled && _view == IslandView.Compact);
    }

    private void OnOpenBoard(object sender, RoutedEventArgs e) => BoardRequested?.Invoke();

    public bool IsExpanded => _view == IslandView.Expanded;

    public void AskForCard(bool open) => Dispatcher.BeginInvoke(() => CardRequested?.Invoke(open));

    protected override AutomationPeer OnCreateAutomationPeer() => new IslandPeer(this);

    /// <summary>Square and without a border where it grows out of the edge of the screen.</summary>
    public void SetOutline(double radius, ScreenEdge touches)
    {
        bool top = touches == ScreenEdge.Top, left = touches == ScreenEdge.Left, right = touches == ScreenEdge.Right;
        bool attached = top || left || right;
        if (_attached != attached)
        {
            _attached = attached;
            Header.HorizontalAlignment = attached ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            string tools = attached ? "Island.NotchTools" : "Island.Strip";
            Tabs.SetResourceReference(StyleProperty, tools);
            Tools.SetResourceReference(StyleProperty, tools);
            foreach (GlyphButton button in TabButtons)
            {
                button.SetResourceReference(StyleProperty, attached ? "Island.NotchTab" : "Island.Tab");
            }
        }

        Shape.CornerRadius = new CornerRadius(
            top || left ? 0 : radius, top || right ? 0 : radius, right ? 0 : radius, left ? 0 : radius);
        Shape.BorderThickness = new Thickness(left ? 0 : 1, top ? 0 : 1, right ? 0 : 1, 1);
    }

    /// <summary>Someone chose another page. The owner decides, because the card's size changes too.</summary>
    public event Action<CardPage>? PageRequested;

    public event Action? SettingsRequested;

    public event Action? BoardRequested;

    private void OnBoardButton(object sender, RoutedEventArgs e) => BoardRequested?.Invoke();

    /// <summary>Files are held over the island (true) or have left it.</summary>
    public event Action<bool>? FilesOver;

    public event Action<string[]>? FilesDropped;

    /// <summary>Redraws everything the feeds decide. Only the open page is filled, so nothing else stays in the window.</summary>
    public void Update(IslandFeeds feeds, PrivacyReason reason, bool offersPersonal = false)
    {
        // The strip never opens and never presents anything private, whatever its display allows.
        PrivacyLevel privacy = reason == PrivacyReason.None && !IsStrip ? PrivacyLevel.Details : PrivacyLevel.Generic;
        _content = IsStrip ? new CardContent() : feeds.Offers(reason);
        AllowDrop = feeds.Shelf.IsEnabled && !IsStrip;
        SetTasks(feeds.Tasks, feeds.Tasks.Snapshot, reason, offersPersonal);
        PrivacyLevel song = IsStrip ? PrivacyLevel.Generic : feeds.SongPrivacy(reason);
        Media.Update(
            feeds.Media, song, feeds.OffersPlayers(reason), IsOpen(CardPage.Music) ? feeds.Lyrics : null, feeds.Controls, IslandFeeds.MayNameSongs(reason));
        _cover = song == PrivacyLevel.Details ? feeds.Media.Artwork : null; // Its colours would reveal what is playing.
        ShowLook();
        SetControls(feeds.Controls);
        ShowTabs();
        if (IsOpen(CardPage.Home))
        {
            Home.Update(feeds, reason);
        }
        else
        {
            Home.Clear();
        }

        if (IsOpen(CardPage.Time))
        {
            Time.Update(feeds.Time, feeds.Calendar, privacy);
        }
        else
        {
            Time.Clear();
        }

        if (IsOpen(CardPage.Notes) && privacy == PrivacyLevel.Details)
        {
            Notes.Update(feeds.Notes!);
        }
        else
        {
            Notes.Clear();
        }

        if (IsOpen(CardPage.Shelf))
        {
            Shelf.Update(feeds.Shelf, privacy);
        }
        else
        {
            Shelf.Clear();
        }

        if (IsOpen(CardPage.Clipboard) && privacy == PrivacyLevel.Details)
        {
            Clips.Update(feeds.Clips);
        }
        else
        {
            Clips.Clear();
        }

        if (!IsStrip)
        {
            SetSummary(feeds, privacy, song);
        }

        SetMicrophone(feeds.Microphone, feeds.Sensors.Current, privacy);
        if (IsStrip)
        {
            SetCounts(feeds.Tasks.Snapshot); // Names the window last, because the strip has no other signs.
        }

        RecordingStatus recording = feeds.Recording?.Status ?? RecordingStatus.None;
        SetRecording(recording);
        if (recording.IsActive)
        {
            IsBusy = true;
            AutomationProperties.SetName(this, $"{AutomationProperties.GetName(this)} Recording the screen."); // Without the digits.
        }
    }

    /// <summary>Not personal, so every display shows it, whatever its style.</summary>
    public void SetRecording(RecordingStatus status)
    {
        RecordingSign.Visibility = StripRecording.Visibility = RecordingBox.Visibility = Show(status.IsActive);
        RecordingSign.IsEnabled = StripRecording.IsEnabled = StopButton.IsEnabled = status.CanStop;
        RecordingDigits.Text = status.Digits;
        RecordingText.Text = status.Text;
        Controls.SetRecording(status.IsActive);
    }

    private void OnRecording(object sender, RoutedEventArgs e) => RecordingRequested?.Invoke();

    private void SetCounts(TaskSnapshot snapshot)
    {
        IslandStatus status = snapshot.Status;
        ActiveLabel.Text = $"Active {status.Active}";
        ReviewLabel.Text = $"Review {snapshot.ReviewCount}";
        ActiveNumber.Text = ActiveShort.Text = status.Active.ToString();
        ReviewNumber.Text = ReviewShort.Text = snapshot.ReviewCount.ToString();
        StripUnread.Text = status.Unread.ToString();
        AutomationProperties.SetName(ActiveCell, ActiveLabel.Text);
        AutomationProperties.SetName(ReviewCell, ReviewLabel.Text);
        AutomationProperties.SetName(OpenBoard, $"Tasks, {status.Unread} unread");
        AutomationProperties.SetName(this, $"Island. {ActiveLabel.Text}. {ReviewLabel.Text}. {status.Unread} unread.");
    }

    public bool Offers(CardPage page) => _content.Has(page);

    private bool IsOpen(CardPage page) => _view == IslandView.Expanded && _page == page && _content.Has(page);

    public void SetTasks(TaskHub hub, TaskSnapshot snapshot, PrivacyReason reason, bool offersPersonal = false)
    {
        IslandStatus status = snapshot.Status;
        bool details = reason == PrivacyReason.None;
        Chips.Update(status, details ? snapshot.Items.Count : 0);
        Chips.Visibility = Show(!details || snapshot.Items.Count > 0); // An empty list has its own words.
        if (_view == IslandView.Expanded && _page == CardPage.Tasks)
        {
            Tasks.Update(hub, snapshot, reason, offersPersonal);
        }
        else
        {
            Tasks.Clear(); // Rows cost a process check each, so build them only when they can be seen.
        }
    }

    /// <summary>
    /// The small island has room for one thing at a time. The width and the spoken name are about all of them, so they
    /// stay the same from one turn to the next.
    /// </summary>
    private void SetSummary(IslandFeeds feeds, PrivacyLevel privacy, PrivacyLevel songPrivacy)
    {
        IslandStatus status = feeds.Tasks.Snapshot.Status;
        TimeHub time = feeds.Time;
        string? song = songPrivacy == PrivacyLevel.Details && feeds.Media.Current is { Playing: true } playing ? playing.Title : null;
        IReadOnlyList<IslandSignal> all = SmallIsland.Choose(
            status, time.HasDue, time is { IsTimerOver: false, Timer.IsPaused: false }, song is not null, feeds.Pc.IsEnabled);
        _turns.Set(all, _takesTurns, time.Now);
        _summing = new Summing(feeds, privacy, song);
        ShowTurn(_summing);
        _turn.Restart();
        IsBusy = all[0] != IslandSignal.Idle || (feeds.Pc.IsEnabled && feeds.Media.Current?.Playing == true);
        string spoken = all[0] switch
        {
            IslandSignal.Due => $"{DueText(time, privacy)}. {status.GenericText}",
            IslandSignal.Countdown => $"Timer running. {status.GenericText}", // Without the digits, or it would change every second.
            IslandSignal.Music => $"Playing {song}",
            _ => status.GenericText,
        };
        AutomationProperties.SetName(this, $"Island. {spoken}. {status.Unread} unread.");
        Unread.Text = status.Unread > 0 ? status.Unread.ToString() : string.Empty;
        UnreadBadge.Visibility = Show(status.Unread > 0);
    }

    private static string DueText(TimeHub time, PrivacyLevel privacy)
    {
        Reminder? due = time.IsTimerOver ? null : time.Upcoming.First(r => r.IsDue).Reminder;
        return new DueAlert(due, time.Now).Text(privacy);
    }

    private UIElement[] TurnParts => [CompactMark, MiniCover, SongWave, Glance, SummaryFit];

    /// <summary>The turn is over, or the small island can be seen again.</summary>
    internal void NextTurn()
    {
        if (_summing is not { } from)
        {
            return;
        }

        IslandSignal before = _turns.Current;
        _turns.Advance(from.Feeds.Time.Now);
        if (_turns.Current == before)
        {
            return;
        }

        ShowTurn(from);
        if (Media.AllowsMotion && IslandHost.SystemAllowsMotion())
        {
            // Both end by themselves and leave the plain values behind.
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var appear = new DoubleAnimation(0, 1, TurnTime) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
            foreach (UIElement part in TurnParts)
            {
                part.BeginAnimation(OpacityProperty, appear);
            }

            _rise.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(7, 0, TurnTime) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }
    }

    private void ShowTurn(Summing from)
    {
        (IslandFeeds feeds, PrivacyLevel privacy, string? song) = from;
        IslandStatus status = feeds.Tasks.Snapshot.Status;
        TimeHub time = feeds.Time;
        IslandSignal signal = _turns.Current;
        string text = status.GenericText; // Too narrow for project names, so always neutral.
        string? shorter = null;
        switch (signal)
        {
            case IslandSignal.Waiting:
                (text, shorter) = ($"{status.Waiting} waiting", status.Waiting.ToString());
                ShowSign("\uE7BA", "Island.Waiting", "!");
                break;
            case IslandSignal.Due:
                text = DueText(time, privacy);
                ShowSign("\uEA8F", "Island.Waiting", "!");
                break;
            case IslandSignal.Running:
                (text, shorter) = ($"{status.Active} running", status.Active.ToString());
                ShowDot(true);
                break;
            case IslandSignal.Countdown:
                text = time.Timer!.TextAt(time.Now);
                ShowSign("\uE916", "Island.Active");
                break;
            case IslandSignal.Music:
                text = song!;
                ShowSign("\uE8D6", "Island.Active");
                break;
            default:
                shorter = "Idle";
                ShowDot(false);
                break;
        }

        // Shares the decoded picture. It leaves the small island together with the title.
        ShowCover(_attached && signal == IslandSignal.Music ? Media.Cover.Background : null);
        SongWave.Visibility = Show(signal == IslandSignal.Music);
        SongWave.Update(true, Media.AllowsMotion ? feeds.Media.Meter : null);
        ShowGlance(signal == IslandSignal.Idle && feeds.Pc.IsEnabled ? feeds : null);
        Summary.Text = text;
        ShortSummary.Text = shorter ?? text; // Trimmed when it must be.
        AutomationProperties.SetName(ShortSummary, signal == IslandSignal.Countdown ? "Timer" : text);
        System.Windows.Documents.Typography.SetNumeralAlignment(Summary, signal == IslandSignal.Countdown ? FontNumeralAlignment.Tabular : FontNumeralAlignment.Normal);
        _counting = signal == IslandSignal.Countdown ? time : null;
        _digits.Restart();
    }

    /// <summary>The time, battery and network take the place of "Idle". None of them is personal.</summary>
    private void ShowGlance(IslandFeeds? feeds)
    {
        _glancing = feeds?.Time;
        Glance.Visibility = Show(feeds is not null);
        SummaryFit.Visibility = Show(feeds is null);
        if (feeds is not null)
        {
            PcStatus status = feeds.Pc.Status;
            Dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Island.Good");
            Dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Island.Good");
            GlanceBatteryGlyph.Content = PcGlyphs.Battery(status);
            GlanceBatteryGlyph.SetResourceReference(ForegroundProperty, PcGlyphs.BatteryBrush(status));
            GlanceBatteryText.Text = status.Battery is { } percent ? $"{percent}%" : string.Empty;
            AutomationProperties.SetName(GlanceBatteryGlyph, status.DescribeBattery());
            GlanceNetwork.Content = PcGlyphs.Network(status.Network);
            AutomationProperties.SetName(GlanceNetwork, status.DescribeNetwork());
            SpreadRow.SetRank(GlanceBattery, status.Battery is null ? -1 : 1);
            SpreadRow.SetRank(GlanceWave, feeds.Media.Current is null ? -1 : 3);
            GlanceWave.Update(feeds.Media.Current?.Playing == true, Media.AllowsMotion ? feeds.Media.Meter : null);
            ShowClock();
        }

        _minute.Restart();
    }

    private void ShowClock()
    {
        if (_glancing is { } time)
        {
            GlanceClock.Text = TimeText.ShortClock(time.Now, time.Zone);
        }
    }

    private void ShowCover(Brush? cover)
    {
        MiniCover.Background = cover;
        MiniCover.Visibility = Show(cover is not null);
        CompactMark.Visibility = Show(cover is null);
    }

    internal bool IsCounting => _digits.IsRunning;

    private void ShowDigits()
    {
        if (_counting is { Timer: { } timer })
        {
            Summary.Text = ShortSummary.Text = timer.TextAt(_counting.Now);
        }
    }

    private void ShowSign(string glyph, string brush, string name = "")
    {
        Dot.Visibility = Visibility.Collapsed;
        Sign.Visibility = Visibility.Visible;
        Sign.Content = glyph;
        Sign.SetResourceReference(ForegroundProperty, brush);
        AutomationProperties.SetName(Sign, name);
    }

    private void ShowDot(bool full)
    {
        Sign.Visibility = Visibility.Collapsed;
        Dot.Visibility = Visibility.Visible;
        Dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, full ? "Island.Active" : "Island.Secondary");
        if (full)
        {
            Dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Island.Active");
        }
        else
        {
            Dot.Fill = null;
        }
    }

    /// <summary>Adds to the window's name, so it comes last. Muted and in use are not personal, so every display shows them. The app's name is.</summary>
    private void SetMicrophone(MicrophoneHub microphone, SensorUse use, PrivacyLevel privacy)
    {
        // A muted microphone can still be open in a call. One sign for it is enough.
        SensorIcons.Text = (use.Microphone is not null && !microphone.IsMuted ? "\uE720" : string.Empty)
            + (use.Camera is not null ? "\uE722" : string.Empty);
        SensorIcons.Visibility = Show(SensorIcons.Text.Length > 0);
        SensorNote.Text = use.Describe(privacy == PrivacyLevel.Details);
        SensorSign.Text = use.Microphone is not null ? "\uE720" : use.Camera is not null ? "\uE722" : string.Empty;
        SensorSign.ToolTip = use.IsActive ? SensorNote.Text : null;
        AutomationProperties.SetName(SensorSign, SensorNote.Text);
        if (use.IsActive)
        {
            AutomationProperties.SetName(SensorIcons, use.Describe(false));
            AutomationProperties.SetName(this, $"{AutomationProperties.GetName(this)} {use.Describe(false)}.");
        }

        IsBusy |= microphone.IsMuted || SensorIcons.Text.Length > 0;
        _microphone = microphone;
        MutedButton.Visibility = Show(microphone.IsMuted);
        MicrophoneButton.Visibility = Show(microphone.IsAvailable && !_isTight);
        MicrophoneButton.Content = microphone.IsMuted ? "\uF781" : "\uE720";
        MicrophoneButton.SetResourceReference(ForegroundProperty, microphone.IsMuted ? "Island.Waiting" : "Island.Secondary");
        string action = microphone.IsMuted ? "Unmute microphone" : "Mute microphone";
        AutomationProperties.SetName(MicrophoneButton, action);
        MicrophoneButton.ToolTip = action;
        if (microphone.IsMuted)
        {
            AutomationProperties.SetName(this, $"{AutomationProperties.GetName(this)} Microphone muted.");
        }
    }

    public CardPage Page => _page;

    /// <summary>Call <see cref="Update"/> afterwards, because only the open page is filled.</summary>
    public void ShowPage(CardPage page)
    {
        _page = page;
        TasksPage.Visibility = Show(page == CardPage.Tasks);
        Shelf.Visibility = Show(page == CardPage.Shelf);
        Clips.Visibility = Show(page == CardPage.Clipboard);
        OtherPages.Visibility = Show(page is CardPage.Home or CardPage.Music or CardPage.Time or CardPage.Notes or CardPage.Controls);
        OtherPages.ScrollToTop();
        Home.Visibility = Show(page == CardPage.Home);
        Media.Visibility = Show(page == CardPage.Music);
        Time.Visibility = Show(page == CardPage.Time);
        Notes.Visibility = Show(page == CardPage.Notes);
        Controls.Visibility = Show(page == CardPage.Controls);
        ShowTabs();
        ShowLook();
    }

    /// <summary>
    /// The height the open page wants at this width. A longer list stops after its first rows and scrolls.
    /// </summary>
    public double MeasureCard(double width)
    {
        var room = new Size(width - 2, double.PositiveInfinity);
        bool narrow = width < 360;
        Media.SetWide(width >= 420);
        Home.SetNarrow(narrow);
        Card.Margin = narrow ? new Thickness(11, 11, 11, 15) : new Thickness(15, 11, 15, 15);
        FitTabs(room.Width - Card.Margin.Left - Card.Margin.Right, narrow ? 28 : 34);
        Shelf.SetRows(narrow ? 4 : 5);
        Body.Width = room.Width;
        UpdateLayout(); // A change deep inside reaches the card only through layout. The width is final, so the text is set once.
        TasksScroll.MaxHeight = Tasks.MeasureTop(narrow ? PanelSpec.VisibleRows - 1 : PanelSpec.VisibleRows, room.Width - Card.Margin.Left - Card.Margin.Right);
        Card.Measure(room);
        Body.InvalidateMeasure(); // The next layout uses the real height again.
        return Card.DesiredSize.Height + 2;
    }

    /// <summary>Levels change often, so they do not redraw everything else.</summary>
    public void SetControls(ControlsHub hub)
    {
        if (IsOpen(CardPage.Controls))
        {
            Controls.Update(hub);
        }
    }

    private GlyphButton[] TabButtons => [MusicButton, HomeButton, TasksButton, TimeButton, NotesButton, ShelfButton, ClipboardButton, ControlsButton];

    /// <summary>
    /// Takes out what a display does not offer. Windows tells assistive technology about hidden parts too, so hiding
    /// is not enough.
    /// </summary>
    private static void Keep(Panel parent, UIElement child, int place, bool wanted)
    {
        bool there = parent.Children.Contains(child);
        if (wanted && !there)
        {
            parent.Children.Insert(place, child);
        }
        else if (!wanted && there)
        {
            parent.Children.Remove(child);
        }
    }

    /// <summary>
    /// The open tab carries its name only when the longest of the names fits beside everything else, so the header
    /// looks the same on every page.
    /// </summary>
    private void FitTabs(double room, double target)
    {
        const double Around = 48, Strip = 6, Gap = 24, Smallest = 24; // Around a name, around a group, and for the sign between the strips.
        GlyphButton[] tabs = [.. TabButtons.Where(t => t.Visibility == Visibility.Visible)];
        // With every page on the narrowest card the microphone button makes room, so the others stay easy to hit. Its
        // shortcut and the sign on the small island do the same.
        bool microphone = _microphone?.IsAvailable == true;
        double most = Fit(microphone ? 2 : 1);
        if (microphone && most < Smallest)
        {
            (microphone, most) = (false, Fit(1));
        }

        _isTight = !microphone;

        MicrophoneButton.Visibility = Show(microphone);
        target = Math.Min(target, most);
        double Fit(int tools) => Math.Floor((room - 2 * Strip - Gap + 8) / (tabs.Length + tools));
        MicrophoneButton.Width = SettingsButton.Width = BoardButton.Width = target;
        SensorSign.Margin = new Thickness(target > 28 ? (Gap - 16) / 2 : 0, 0, target > 28 ? (Gap - 16) / 2 : 0, 0);
        // The tabs and the signs come first. The tray and the shortcut open the same window.
        BoardButton.Visibility = Show(target * (tabs.Length + 3) + 2 * Strip + Gap <= room);
        double longest = 0;
        foreach (GlyphButton tab in tabs)
        {
            tab.MinWidth = target;
            var name = new TextBlock { Text = (string)tab.Content, FontFamily = tab.FontFamily, FontSize = tab.FontSize, FontWeight = tab.FontWeight };
            name.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            longest = Math.Max(longest, name.DesiredSize.Width);
        }

        bool named = !_attached && target * (tabs.Length - 1) + Around + longest + Strip + Gap + 3 * target + Strip <= room;
        foreach (GlyphButton tab in tabs)
        {
            tab.ShowsName = named;
        }
    }

    /// <summary>A lone tab would be a button that does nothing, so a heading takes its place.</summary>
    private void ShowTabs()
    {
        Keep(Pages, Clips, Pages.Children.Count, _content.Clipboard);
        bool several = Enum.GetValues<CardPage>().Count(_content.Has) > 1;
        Tabs.Visibility = Show(several);
        Heading.Visibility = Show(!several);
        int place = 0;
        foreach (GlyphButton tab in TabButtons)
        {
            bool open = PageOf(tab) == _page, offered = _content.Has(PageOf(tab));
            tab.Visibility = Show(offered);
            Keep(TabStrip, tab, place, offered);
            place += offered ? 1 : 0;
            string name = (string)tab.Content;
            tab.IsOn = open;
            tab.ToolTip = open && !_attached ? null : name;
            AutomationProperties.SetName(tab, open ? name : $"Show {name.ToLowerInvariant()}");
            AutomationProperties.SetItemStatus(tab, open ? "Selected" : string.Empty);
        }
    }

    private CardPage PageOf(object tab) => (CardPage)Array.IndexOf(TabButtons, tab);

    /// <summary>Where the frosted look gets its picture from. The size is the window's, in DIPs.</summary>
    public void SetBackdrop(Size stage, Func<Rgb, ImageSource?> backdrop)
    {
        (_stage, _backdrop) = (stage, backdrop);
        ShowLook();
    }

    public void RefreshBackdrop() => ShowLook();

    /// <summary>The Music page takes the colours of the cover, whatever the surface is otherwise.</summary>
    private void ShowLook()
    {
        bool black = _black && !SystemParameters.HighContrast;
        Color surface = black ? Theme.Black.Surface : (GetValue(SurfaceProperty) as SolidColorBrush)?.Color ?? Theme.Dark.Surface;
        var tone = new Rgb(surface.R, surface.G, surface.B);
        CoverLook? cover = null;
        ImageSource? frost = null;
        if (!SystemParameters.HighContrast)
        {
            cover = _view == IslandView.Expanded && _page == CardPage.Music ? CoverLook.For(_cover, surface) : null;
            frost = !_black && cover is null ? _backdrop?.Invoke(tone) : null;
        }

        object? look = cover is not null ? cover : black ? (_view == IslandView.Compact ? BlackAtRest : BlackOpen) : frost;
        if (_look == look)
        {
            return;
        }

        bool wasBlack = _look == BlackAtRest || _look == BlackOpen;
        _look = look;
        _frost = null;
        if (black && cover is null)
        {
            if (!wasBlack)
            {
                Body.Resources = BlackColours();
                Shape.Background = Brushes.Black;
            }

            Shape.BorderBrush = Theme.Frozen(look == BlackOpen ? Theme.Black.Border : Colors.Black);
            return;
        }

        bool dark = tone.Luminance < 0.5;
        Body.Resources = cover is null ? frost is null ? [] : Glass.Colours(dark) // Suits the colours behind.
            : black ? new ResourceDictionary { MergedDictionaries = { BlackColours(), cover.Resources } } // The theme below may be light.
            : cover.Resources;
        if (cover is not null)
        {
            Shape.Background = cover.Background;
            Shape.BorderBrush = cover.Border;
        }
        else if (frost is not null)
        {
            // Fixed to the screen, so the glass moves over the wallpaper and does not carry it along.
            Shape.Background = _frost = new ImageBrush(frost) { Stretch = Stretch.Fill, ViewportUnits = BrushMappingMode.Absolute };
            Shape.BorderBrush = Glass.Rim(dark);
            PlaceFrost();
        }
        else
        {
            Shape.SetResourceReference(Border.BackgroundProperty, "Island.Surface");
            Shape.SetResourceReference(Border.BorderBrushProperty, "Island.Border");
        }
    }

    private static ResourceDictionary BlackColours()
    {
        var colours = new ResourceDictionary();
        Theme.Publish(colours, Theme.Black);
        return colours;
    }

    private void PlaceFrost()
    {
        if (_frost is not null && _stage.Width > 0)
        {
            _frost.Viewport = new Rect(-ShapeBounds.X, -ShapeBounds.Y, _stage.Width, _stage.Height);
        }
    }

    internal bool IsTinted => _look is CoverLook;

    internal bool IsFrosted => _frost is not null;

    internal bool IsBlack => _look == BlackAtRest || _look == BlackOpen;

    protected override void OnDragEnter(DragEventArgs e) => OnFiles(e, true);

    protected override void OnDragOver(DragEventArgs e) => Judge(e);

    protected override void OnDragLeave(DragEventArgs e) => OnFiles(e, false);

    protected override void OnDrop(DragEventArgs e)
    {
        bool accepted = Judge(e);
        FilesOver?.Invoke(false);
        if (accepted && ReadFiles(e.Data) is { Length: > 0 } files)
        {
            FilesDropped?.Invoke(files);
        }
    }

    private void OnFiles(DragEventArgs e, bool over)
    {
        if (Judge(e) || Shelf.IsDragging || !over)
        {
            FilesOver?.Invoke(over);
        }
    }

    /// <summary>
    /// Tells the other app what happens on release. Only a reference is kept, so the answer is never "move", and
    /// files from the shelf itself are not taken back.
    /// </summary>
    private bool Judge(DragEventArgs e)
    {
        bool files = AllowDrop && !Shelf.IsDragging && e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = !files ? DragDropEffects.None
            : e.AllowedEffects.HasFlag(DragDropEffects.Copy) ? DragDropEffects.Copy
            : e.AllowedEffects & DragDropEffects.Link;
        e.Handled = true;
        return e.Effects != DragDropEffects.None;
    }

    private static string[]? ReadFiles(IDataObject data)
    {
        try
        {
            return data.GetData(DataFormats.FileDrop) as string[];
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return null; // The other app did not deliver.
        }
    }

    private void OnTab(object sender, RoutedEventArgs e) => PageRequested?.Invoke(PageOf(sender));

    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void OnMicrophone(object sender, RoutedEventArgs e) => _microphone?.Toggle();

    /// <summary>Call <see cref="SetTasks"/> afterwards, because only the open card has rows.</summary>
    public void SetView(IslandView view)
    {
        bool was = IsExpanded;
        _view = view;
        if (was != IsExpanded && UIElementAutomationPeer.FromElement(this) is IslandPeer peer)
        {
            peer.Report(IsExpanded);
        }

        Compact.Visibility = Show(!IsStrip && view == IslandView.Compact);
        Banner.Visibility = Show(view == IslandView.Banner);
        Card.Visibility = Show(view == IslandView.Expanded);
        ShowLook();
    }

    public bool IsMoving => _motion is not null;

    /// <summary>The drawn shape inside the window, in DIPs.</summary>
    public Rect ShapeBounds { get; private set; }

    /// <summary>Where the shape is going, or where it is.</summary>
    internal Rect Destination => _motion?.To ?? ShapeBounds;

    /// <summary>
    /// Morphs the drawn shape from where it is now. The content is laid out once at its final size,
    /// so no frame needs a window resize or new text layout. A change of page leaves the header alone, and
    /// growth lets a running fade go on.
    /// </summary>
    public void StartMotion(Rect to, TimeSpan duration, Action completed, MotionContent content = MotionContent.All)
    {
        UIElement fading = content switch { MotionContent.All => Body, MotionContent.Page => Pages, _ => _motion?.Content ?? Pages };
        double opacity = content == MotionContent.Growth ? fading.Opacity : 0;
        Fade(1);
        var motion = _motion = new Motion(ShapeBounds, to, fading, opacity);
        LayOutBody(to);
        var animation = new DoubleAnimation(0, 1, duration)
        {
            EasingFunction = new SpringEase(),
        };
        animation.Completed += (_, _) =>
        {
            if (_motion == motion)
            {
                StopMotion();
                completed();
            }
        };
        BeginAnimation(ProgressProperty, animation);
        DrawMotion(0);
    }

    /// <summary>Finishes at the target and leaves no clock running.</summary>
    public void StopMotion()
    {
        if (_motion is { } motion)
        {
            SetShape(motion.To);
        }
    }

    public void SetShape(Rect shape)
    {
        Fade(1);
        _motion = null;
        BeginAnimation(ProgressProperty, null);
        LayOutBody(shape);
        Draw(shape);
    }

    private void LayOutBody(Rect shape)
    {
        Body.Width = Math.Max(0, shape.Width - 2); // Inside the one DIP border.
        Body.Height = Math.Max(0, shape.Height - 2);
    }

    private void DrawMotion(double progress)
    {
        if (_motion is { } motion)
        {
            double At(double from, double to) => from + (to - from) * progress;
            var shape = new Rect(
                At(motion.From.X, motion.To.X), At(motion.From.Y, motion.To.Y),
                At(motion.From.Width, motion.To.Width), At(motion.From.Height, motion.To.Height));
            if (_stage.Width > 0)
            {
                shape.Intersect(new Rect(_stage)); // The spring goes a little too far, and the window ends here.
            }

            Draw(shape);
            Fade(Math.Min(1, At(motion.Opacity, 1)));
        }
    }

    private void Fade(double opacity) => (_motion?.Content ?? Body).Opacity = opacity;

    private void Draw(Rect shape)
    {
        ShapeBounds = shape;
        Shape.Margin = new Thickness(shape.X, shape.Y, 0, 0);
        Shape.Width = shape.Width;
        Shape.Height = shape.Height;
        PlaceFrost();
    }

    public void SetAlert(Alert? alert, PrivacyLevel privacy, bool inline)
    {
        StripAlert.Text = IsStrip ? alert?.Text(PrivacyLevel.Generic) ?? string.Empty : string.Empty;
        StripAlert.Visibility = Show(IsStrip && alert is not null);
        StripCounts.Visibility = Show(StripAlert.Visibility != Visibility.Visible);
        if (IsStrip)
        {
            if (alert is not null)
            {
                Announce(StripAlert);
            }

            return;
        }

        string text = alert?.Text(privacy) ?? string.Empty;
        TaskItem? task = privacy == PrivacyLevel.Details ? (alert as TaskAlert)?.Transition.Task : null;
        bool done = alert is NoticeAlert { Succeeded: true };
        (string glyph, Tone tone) = task is not null ? StatusMark.For(task) : done ? ("\uE73E", Tone.Active) : ("\uEA8F", Tone.Waiting); // The same bell for every kind, so it reveals nothing.
        BannerText.Text = inline ? string.Empty : text;
        BannerSymbol.Glyph = glyph;
        BannerSymbol.Tone = tone;
        AutomationProperties.SetName(
            BannerSymbol, alert is null ? string.Empty : task is not null ? TaskText.Symbol(task) : done ? "✓" : "!");
        Inline.Text = inline ? text : string.Empty;
        Inline.Visibility = Show(inline && alert is not null);
        InlineBox.Visibility = Inline.Visibility;
        if (alert is not null)
        {
            Announce(inline ? Inline : BannerText);
        }
    }

    internal static void Announce(TextBlock text) =>
        (UIElementAutomationPeer.FromElement(text) ?? UIElementAutomationPeer.CreatePeerForElement(text))
            ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
