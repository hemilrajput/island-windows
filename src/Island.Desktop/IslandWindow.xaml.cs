using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
    private CardPage _page = CardPage.Main;
    private bool _showsSite; // In place of the page.
    private Motion? _motion;
    private bool _attached, _upward, _low;
    private readonly Ticker _digits, _minute, _turn;
    private readonly IslandTurns _turns = new();
    private bool _besideClock, _unread;
    private readonly TranslateTransform _rise = new();
    private bool _takesTurns = true;
    private Summing? _summing; // What the small island draws from. Null on the strip.
    private TimeHub? _glancing; // Set while the small island shows the clock.
    private TimeHub? _counting; // Set while the small island shows the timer.
    private CardContent _content = new();
    private MicrophoneHub? _microphone;
    private bool _isTight, _hidesNames;
    private ImageSource? _cover;
    private object? _look; // A CoverLook, the picture of the frosted look, one of the black looks, or null for the plain surface.
    private bool _black;
    private ImageBrush? _frost;
    private Size _stage;
    private Func<Rgb, ImageSource?>? _backdrop;

    /// <summary>Long enough to pass over a symbol on the way to another one.</summary>
    private readonly DispatcherTimer _tabPause = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(130) };
    private GlyphButton? _tab;
    private long? _openedAt; // Until the pointer met the first symbol.

    private static readonly TimeSpan TabGrace = TimeSpan.FromMilliseconds(600);

    private static readonly TimeSpan TurnTime = TimeSpan.FromMilliseconds(260);

    // Pure black, with a faint line around it only while it is larger than the small island.
    private static readonly object BlackAtRest = new(), BlackOpen = new();

    private sealed record Summing(IslandFeeds Feeds, PrivacyReason Reason, PrivacyLevel Privacy, string? Song);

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

        _tabPause.Tick += (_, _) => OnTabRested();
        foreach (GlyphButton tab in TabButtons)
        {
            tab.MouseEnter += OnTabEntered;
            tab.MouseLeave += (_, _) => _tabPause.Stop();
        }

        Shine.Follow(Card);
        SiteArea.SizeChanged += (_, _) => SiteResized?.Invoke();
        Card.PreviewMouseDown += (_, e) =>
        {
            if (IsText(e.OriginalSource))
            {
                WritingRequested?.Invoke(); // Before the text box asks for the keyboard.
            }
        };
        Card.PreviewMouseUp += (_, _) => CheckWriting();
        Card.LostKeyboardFocus += (_, _) => CheckWriting();
        Notes.WritingRequested += () => WritingRequested?.Invoke();
        Time.WritingRequested += () => WritingRequested?.Invoke();
        Time.WritingFinished += () => WritingFinished?.Invoke();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && IsExpanded)
            {
                e.Handled = true;
                EscapePressed?.Invoke();
            }
        };
        Home.PageRequested += page => PageRequested?.Invoke(page);
        Time.CalendarRequested += () => CalendarRequested?.Invoke();
        Home.SettingsRequested += () => SettingsRequested?.Invoke();
        Clips.CaptureRequested += () => CaptureRequested?.Invoke(CaptureKind.Picture);
        Controls.CaptureRequested += kind => CaptureRequested?.Invoke(kind);
        Controls.RecordingRequested += () => RecordingRequested?.Invoke();
    }

    /// <summary>Someone clicked into a text, so the card needs the keyboard.</summary>
    public event Action? WritingRequested;

    /// <summary>The text no longer has the keyboard, but the card still does.</summary>
    public event Action? WritingFinished;

    public event Action? EscapePressed;

    /// <summary>For someone who opened the card with the keyboard.</summary>
    public void FocusFirst() => Card.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));

    /// <summary>Saves what was typed and lets go of the keyboard.</summary>
    public void StopWriting()
    {
        Notes.Keep();
        if (IsKeyboardFocusWithin)
        {
            Keyboard.ClearFocus();
        }

        FocusManager.SetFocusedElement(this, null); // Otherwise it would come back with the next click.
    }

    /// <summary>After a click on something else the text is finished. Not before the click is over, so it still counts.</summary>
    private void CheckWriting() => Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
    {
        if (Mouse.LeftButton == MouseButtonState.Released && !IsText(Keyboard.FocusedElement))
        {
            WritingFinished?.Invoke();
        }
    });

    private static bool IsText(object? source)
    {
        for (var at = source as DependencyObject; at is not null and not Window; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is TextBoxBase)
            {
                return true;
            }
        }

        return source is System.Windows.Controls.ContextMenu or MenuItem; // Of a text box.
    }

    public event Action<CaptureKind>? CaptureRequested;

    /// <summary>Someone wants to start a recording, or to stop it.</summary>
    public event Action? RecordingRequested;

    /// <summary>What Settings say about moving things and about screenshots.</summary>
    public void SetOptions(bool motion, bool capture, bool black = false, bool takesTurns = true)
    {
        _takesTurns = takesTurns;
        Media.AllowsMotion = motion;
        Motions.SetAreAllowed(this, motion);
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

    /// <summary>Nothing to report next to another clock, so a small bell is enough.</summary>
    public bool IsQuiet => _besideClock && !IsBusy && !_unread;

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
    /// <param name="upward">The card opens upward from the taskbar, so its symbols are at the bottom, where they stay while pages differ in height.</param>
    public void SetOutline(double radius, ScreenEdge touches, bool upward = false)
    {
        bool top = touches == ScreenEdge.Top, left = touches == ScreenEdge.Left, right = touches == ScreenEdge.Right;
        bool attached = top || left || right || upward;
        if (_upward != upward)
        {
            _upward = upward;
            DockPanel.SetDock(Header, upward ? Dock.Bottom : Dock.Top);
            Header.Margin = upward ? new Thickness(0, 12, 0, 0) : new Thickness(0, 0, 0, 12);
            Body.VerticalAlignment = upward ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            ShowLook();
        }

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
        BannerHerald.Corners = Shape.CornerRadius;
        Seat.CornerRadius = Shape.CornerRadius;
        Shape.BorderThickness = new Thickness(left ? 0 : 1, top ? 0 : 1, right ? 0 : 1, 1);
    }

    /// <summary>
    /// What the small island needs for its content beside another clock, in DIPs. It ends with its content there, so
    /// nothing stands apart in an empty block.
    /// </summary>
    public int MeasureRest()
    {
        if (IsQuiet)
        {
            return 40; // A bell in the middle.
        }

        double width = Compact.Margin.Left + Compact.Margin.Right + 2;
        foreach (UIElement part in Compact.Children)
        {
            part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            width += part.DesiredSize.Width;
        }

        Compact.InvalidateMeasure(); // The parts were asked outside of their row.
        return (int)Math.Ceiling(width);
    }

    /// <summary>Another thing has its turn, which may need another width.</summary>
    public event Action? TurnChanged;

    /// <summary>Signs with their numbers take the place of the words, each in its own block.</summary>
    private void ShowChips(IslandSignal signal, IslandStatus status)
    {
        bool waits = signal == IslandSignal.Waiting, works = _besideClock && (waits || signal == IslandSignal.Running), news = _besideClock && status.Unread > 0;
        WorkChip.Visibility = Show(works);
        NewsChip.Visibility = Show(news);
        UnreadBadge.Visibility = Show(!news && status.Unread > 0);
        Seat.Visibility = Show(_besideClock && _view == IslandView.Compact);
        if (works)
        {
            string tone = waits ? "Island.Waiting" : "Island.Active";
            WorkTint.SetResourceReference(Border.BackgroundProperty, tone);
            WorkSign.SetResourceReference(ForegroundProperty, tone);
            WorkSign.Content = Sign.Content;
            WorkCount.Text = Summary.Text;
            AutomationProperties.SetName(WorkCount, AutomationProperties.GetName(Summary));
        }

        if (news)
        {
            NewsCount.Text = status.Unread.ToString();
            AutomationProperties.SetName(NewsCount, $"{status.Unread} unread");
        }

        bool onlyNews = news && signal == IslandSignal.Idle;
        if (works || onlyNews)
        {
            CompactMark.Visibility = SummaryFit.Visibility = Visibility.Collapsed;
        }

        NewsChip.Margin = new Thickness(onlyNews ? 0 : 6, 0, 0, 0);
        Compact.Margin = new Thickness(works || onlyNews ? 5 : 11, 0, news || works ? 5 : _besideClock && signal == IslandSignal.Idle ? 5 : 9, 0);
    }

    /// <summary>Island's own taskbar has the time and the network right there, so they are not shown twice.</summary>
    public void SetBesideClock(bool beside)
    {
        if (_besideClock != beside)
        {
            _besideClock = beside;
            if (_summing is { } from)
            {
                SetTurns(from);
                ShowTurn(from);
                _turn.Restart();
            }
        }
    }

    /// <summary>The banner lies on the taskbar, so its parts are smaller.</summary>
    public void SetLow(bool low)
    {
        if (_low == low)
        {
            return;
        }

        _low = low;
        BannerHerald.Scale = low ? LowScale : 1;
        BannerLogo.LayoutTransform = BannerSymbol.LayoutTransform = low ? new ScaleTransform(LowScale, LowScale) : Transform.Identity;
        BannerLogo.Margin = low ? new Thickness(1, 0, 16, 0) : new Thickness(4, 0, 20, 0);
        BannerText.FontSize = low ? 13 : 14;
        BannerNote.FontSize = low ? 11.5 : 12;
        BannerNote.Margin = low ? new Thickness(0) : new Thickness(0, 1, 0, 1);
        if (low)
        {
            BannerOpen.Width = BannerOpen.Height = 28;
            BannerOpen.MinHeight = 0;
        }
        else
        {
            BannerOpen.ClearValue(WidthProperty);
            BannerOpen.ClearValue(HeightProperty);
            BannerOpen.ClearValue(MinHeightProperty);
        }
    }

    private const double LowScale = 0.68;

    /// <summary>Someone chose another page. The owner decides, because the card's size changes too.</summary>
    public event Action<CardPage>? PageRequested;

    public event Action? SettingsRequested;

    public event Action? CalendarRequested;

    /// <summary>The strip only.</summary>
    public event Action? BoardRequested;

    /// <summary>Someone wants to see the names that this display hides.</summary>
    public event Action? PrivacyRequested;

    /// <summary>Someone wants to go to what the banner is about.</summary>
    public event Action? SourceRequested;

    private void OnPrivacy(object sender, RoutedEventArgs e) => PrivacyRequested?.Invoke();

    private void OnBannerOpen(object sender, RoutedEventArgs e) => SourceRequested?.Invoke();

    /// <summary>Files are held over the island (true) or have left it.</summary>
    public event Action<bool>? FilesOver;

    public event Action<string[]>? FilesDropped;

    /// <summary>Redraws everything the feeds decide. Only the open page is filled, so nothing else stays in the window.</summary>
    public void Update(IslandFeeds feeds, PrivacyReason reason)
    {
        // The strip never opens and never presents anything private, whatever its display allows.
        PrivacyLevel privacy = reason == PrivacyReason.None && !IsStrip ? PrivacyLevel.Details : PrivacyLevel.Generic;
        _content = IsStrip ? new CardContent() : feeds.Offers(reason);
        AllowDrop = feeds.Shelf.IsEnabled && !IsStrip;
        PrivacyLevel song = IsStrip ? PrivacyLevel.Generic : feeds.SongPrivacy(reason);
        Media.Update(
            feeds.Media, song, feeds.OffersPlayers(reason), IsOpen(CardPage.Music) ? feeds.Lyrics : null, feeds.Controls, IslandFeeds.MayNameSongs(reason));
        _cover = song == PrivacyLevel.Details ? feeds.Media.Artwork : null; // Its colours would reveal what is playing.
        ShowLook();
        SetControls(feeds.Controls);
        ShowTabs();
        ShowMain(feeds, reason);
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
            SetSummary(feeds, reason, privacy, song);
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

    private bool IsOpen(CardPage page) => _view == IslandView.Expanded && _page == page && !_showsSite && _content.Has(page);

    /// <summary>Only the open card has rows, because each costs a process check.</summary>
    private void ShowMain(IslandFeeds feeds, PrivacyReason reason)
    {
        bool open = IsOpen(CardPage.Main);
        Home.Visibility = Show(_content.Home);
        if (open)
        {
            Tasks.UpdateCard(feeds.Tasks, reason, alone: !_content.Home);
        }
        else
        {
            Tasks.Leave();
        }

        if (open && _content.Home)
        {
            Home.Update(feeds, reason);
        }
        else
        {
            Home.Clear();
        }

        // A gap only between two parts that are there.
        Home.Margin = new Thickness(0, Tasks.Visibility == Visibility.Visible ? 14 : 0, 0, 0);

        bool hidden = reason is not (PrivacyReason.None or PrivacyReason.Unverified);
        _hidesNames = hidden;
        PrivacyButton.Visibility = Show(hidden);
        string action = reason is PrivacyReason.Unsaved or PrivacyReason.CountsOnly
            ? "Project names are hidden on this display. Show them" : PrivacyText.Message(reason);
        PrivacyButton.ToolTip = hidden ? action : null;
        AutomationProperties.SetName(PrivacyButton, hidden ? action : string.Empty);
    }

    /// <summary>
    /// The small island has room for one thing at a time. The width and the spoken name are about all of them, so they
    /// stay the same from one turn to the next.
    /// </summary>
    private void SetSummary(IslandFeeds feeds, PrivacyReason reason, PrivacyLevel privacy, PrivacyLevel songPrivacy)
    {
        IslandStatus status = feeds.Tasks.Snapshot.Status;
        TimeHub time = feeds.Time;
        string? song = songPrivacy == PrivacyLevel.Details && feeds.Media.Current is { Playing: true } playing ? playing.Title : null;
        _summing = new Summing(feeds, reason, privacy, song);
        IReadOnlyList<IslandSignal> all = SetTurns(_summing);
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
        _unread = status.Unread > 0;
        Unread.Text = status.Unread > 0 ? status.Unread.ToString() : string.Empty;
    }

    private IReadOnlyList<IslandSignal> SetTurns(Summing from)
    {
        TimeHub time = from.Feeds.Time;
        IReadOnlyList<IslandSignal> all = SmallIsland.Choose(
            from.Feeds.Tasks.Snapshot.Status, time.HasDue, time is { IsTimerOver: false, Timer.IsPaused: false }, from.Song is not null,
            showsTime: from.Feeds.Pc.IsEnabled && !_besideClock);
        _turns.Set(all, _takesTurns, time.Now);
        return all;
    }

    private static string DueText(TimeHub time, PrivacyLevel privacy)
    {
        Reminder? due = time.IsTimerOver ? null : time.Upcoming.First(r => r.IsDue).Reminder;
        return new DueAlert(due, time.Now).Text(privacy);
    }

    private UIElement[] TurnParts => [WorkChip, CompactMark, MiniCover, SongWave, Glance, SummaryFit];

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
        TurnChanged?.Invoke();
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
        (IslandFeeds feeds, PrivacyReason reason, PrivacyLevel privacy, string? song) = from;
        IslandStatus status = feeds.Tasks.Snapshot.Status;
        TimeHub time = feeds.Time;
        IslandSignal signal = _turns.Current;
        string text = status.GenericText; // Too narrow for project names, so always neutral.
        string? spoken = null; // Where a symbol and a number take the place of words.
        switch (signal)
        {
            case IslandSignal.Waiting:
                (text, spoken) = (status.Waiting.ToString(), $"{status.Waiting} waiting");
                ShowSign("\uE7BA", "Island.Waiting", "!");
                break;
            case IslandSignal.Due:
                text = DueText(time, privacy);
                ShowSign("\uEA8F", "Island.Waiting", "!");
                break;
            case IslandSignal.Running:
                (text, spoken) = (status.Active.ToString(), $"{status.Active} running");
                ShowSign(ToolOf(feeds.Tasks.Snapshot, reason), "Island.Active");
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
                if (_besideClock)
                {
                    ShowSign("\uEA8F", "Island.Secondary", "Nothing new");
                    break;
                }

                ShowDot();
                break;
        }

        // Shares the decoded picture. It leaves the small island together with the title.
        ShowCover(_attached && signal == IslandSignal.Music ? Media.Cover.Background : null);
        SongWave.Visibility = Show(signal == IslandSignal.Music);
        SongWave.Update(true, Media.AllowsMotion ? feeds.Media.Meter : null);
        ShowGlance(signal == IslandSignal.Idle && feeds.Pc.IsEnabled ? feeds : null);
        Summary.Text = text;
        ShortSummary.Text = signal == IslandSignal.Idle ? "Idle" : text; // Trimmed when it must be.
        AutomationProperties.SetName(Summary, spoken ?? string.Empty);
        AutomationProperties.SetName(ShortSummary, signal == IslandSignal.Countdown ? "Timer" : spoken ?? text);
        System.Windows.Documents.Typography.SetNumeralAlignment(Summary, signal == IslandSignal.Countdown ? FontNumeralAlignment.Tabular : FontNumeralAlignment.Normal);
        ShowChips(signal, status);
        _counting = signal == IslandSignal.Countdown ? time : null;
        _digits.Restart();
    }

    /// <summary>The symbol of the tool when only one kind works, and otherwise one for work in general.</summary>
    private static string ToolOf(TaskSnapshot snapshot, PrivacyReason reason)
    {
        string[] tools = PrivacyText.WordingOf(reason) == TaskWording.Neutral ? []
            : [.. snapshot.Items.Where(i => i is { State: TaskState.Running, Stale: false }).Select(StatusMark.ToolOf).Distinct()];
        return tools.Length == 1 ? tools[0] : "\uE9F5";
    }

    /// <summary>The time and the network take the place of "Idle". None of them is personal.</summary>
    private void ShowGlance(IslandFeeds? feeds)
    {
        _glancing = feeds?.Time;
        Glance.Visibility = Show(feeds is not null && !(_besideClock && feeds.Media.Current is null)); // Without the time only the waves are left.
        SummaryFit.Visibility = Show(feeds is null && !(_besideClock && _turns.Current == IslandSignal.Idle));
        if (feeds is not null)
        {
            PcStatus status = feeds.Pc.Status;
            CompactMark.Visibility = Show(_besideClock); // The time needs no mark.
            SpreadRow.SetRank(GlanceClock, _besideClock ? -1 : 0);
            SpreadRow.SetRank(GlanceNetwork, _besideClock ? -1 : 2);
            GlanceNetwork.Content = PcGlyphs.Network(status.Network);
            AutomationProperties.SetName(GlanceNetwork, status.DescribeNetwork());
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

    private void ShowDot()
    {
        Sign.Visibility = Visibility.Collapsed;
        Dot.Visibility = Visibility.Visible;
        Dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Island.Secondary");
        Dot.Fill = null;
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

    /// <summary>
    /// Call <see cref="Update"/> afterwards, because only the open page is filled. A question comes before the song. The
    /// order is chosen here, so nothing changes places under the pointer.
    /// </summary>
    public void ShowPage(CardPage page)
    {
        _page = page;
        _showsSite = false;
        SiteArea.Visibility = Visibility.Collapsed;
        Shelf.Visibility = Show(page == CardPage.Shelf);
        Clips.Visibility = Show(page == CardPage.Clipboard);
        OtherPages.Visibility = Show(page is not (CardPage.Shelf or CardPage.Clipboard));
        OtherPages.ScrollToTop();
        Media.Visibility = Show(page == CardPage.Music);
        Main.Visibility = Show(page == CardPage.Main);
        Time.Visibility = Show(page == CardPage.Time);
        Notes.Visibility = Show(page == CardPage.Notes);
        Controls.Visibility = Show(page == CardPage.Controls);
        ShowTabs();
        ShowLook();
    }

    /// <summary>A website takes the place of the page. Call <see cref="Update"/> afterwards, so nothing stays behind it.</summary>
    public void ShowSite()
    {
        _showsSite = true;
        Shelf.Visibility = Clips.Visibility = OtherPages.Visibility = Visibility.Collapsed;
        SiteArea.Visibility = Visibility.Visible;
        ShowTabs();
        ShowLook();
    }

    /// <summary>Where the website goes, inside this window.</summary>
    public Rect SiteBounds => SiteArea.TransformToAncestor(this).TransformBounds(new Rect(SiteArea.RenderSize));

    /// <summary>The room for the website changed, such as for an alert below it.</summary>
    public event Action? SiteResized;

    /// <summary>
    /// The height the open page wants at this width. A longer list stops after its first rows and scrolls.
    /// </summary>
    public double MeasureCard(double width)
    {
        var room = new Size(width - 2, double.PositiveInfinity);
        bool narrow = width < 360;
        Media.SetWide(width >= 480);
        Home.SetNarrow(narrow);
        double side = narrow ? 11 : 15;
        Card.Margin = _upward ? new Thickness(side, 15, side, 11) : new Thickness(side, 11, side, 15);
        FitTabs(room.Width - Card.Margin.Left - Card.Margin.Right, narrow ? 28 : 34);
        Shelf.SetRows(narrow ? 4 : 5);
        Body.Width = room.Width;
        UpdateLayout(); // A change deep inside reaches the card only through layout. The width is final, so the text is set once.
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

    private GlyphButton[] TabButtons => [MusicButton, MainButton, TimeButton, NotesButton, ShelfButton, ClipboardButton, ControlsButton];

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

    /// <summary>The tabs are symbols, as wide as the room allows. Their names are tooltips.</summary>
    private void FitTabs(double room, double target)
    {
        const double Strip = 6, Gap = 24, Smallest = 24; // Around a group, and for the sign between the strips.
        GlyphButton[] tabs = [.. TabButtons.Where(t => t.Visibility == Visibility.Visible)];
        // With every page on the narrowest card the microphone button makes room, so the others stay easy to hit. Its
        // shortcut and the sign on the small island do the same.
        bool microphone = _microphone?.IsAvailable == true;
        int others = _hidesNames ? 2 : 1;
        double most = Fit(microphone ? others + 1 : others);
        if (microphone && most < Smallest)
        {
            (microphone, most) = (false, Fit(others));
        }

        _isTight = !microphone;
        MicrophoneButton.Visibility = Show(microphone);
        target = Math.Min(target, most);
        double Fit(int tools) => Math.Floor((room - 2 * Strip - Gap + 8) / (tabs.Length + tools));
        MicrophoneButton.Width = SettingsButton.Width = PrivacyButton.Width = target;
        SensorSign.Margin = new Thickness(target > 28 ? (Gap - 16) / 2 : 0, 0, target > 28 ? (Gap - 16) / 2 : 0, 0);
        foreach (GlyphButton tab in tabs)
        {
            tab.MinWidth = target;
        }
    }

    /// <summary>A lone tab would be a button that does nothing.</summary>
    private void ShowTabs()
    {
        Keep(Pages, Clips, Pages.Children.Count, _content.Clipboard);
        Tabs.Visibility = Show(Enum.GetValues<CardPage>().Count(_content.Has) > 1);
        int place = 0;
        foreach (GlyphButton tab in TabButtons)
        {
            bool open = PageOf(tab) == _page && !_showsSite, offered = _content.Has(PageOf(tab));
            tab.Visibility = Show(offered);
            Keep(TabStrip, tab, place, offered);
            place += offered ? 1 : 0;
            string name = (string)tab.Content;
            tab.IsOn = open;
            tab.ToolTip = name;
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

    /// <summary>The music page takes the colours of the cover, whatever the surface is otherwise.</summary>
    private void ShowLook()
    {
        bool black = _black && !SystemParameters.HighContrast;
        Color surface = black ? Theme.Black.Surface : (GetValue(SurfaceProperty) as SolidColorBrush)?.Color ?? Theme.Dark.Surface;
        var tone = new Rgb(surface.R, surface.G, surface.B);
        CoverLook? cover = null;
        ImageSource? frost = null;
        if (!SystemParameters.HighContrast)
        {
            cover = _view == IslandView.Expanded && _page == CardPage.Music && !_showsSite ? CoverLook.For(_cover, surface) : null;
            frost = !_black && cover is null ? _backdrop?.Invoke(tone) : null;
        }

        object? look = cover is not null ? cover : black ? (_view == IslandView.Compact && !_upward ? BlackAtRest : BlackOpen) : frost;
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

    private void OnTab(object sender, RoutedEventArgs e)
    {
        _tabPause.Stop();
        PageRequested?.Invoke(PageOf(sender));
    }

    /// <summary>
    /// Resting on a symbol is enough to open its page. The card opens under the pointer, so the symbol that happens to be
    /// there does not count until the pointer comes back to it. A website and half-written words need a click.
    /// </summary>
    private void OnTabEntered(object sender, MouseEventArgs e)
    {
        _tabPause.Stop();
        if (_openedAt is { } opened && Stopwatch.GetElapsedTime(opened) < TabGrace)
        {
            _openedAt = null;
            return;
        }

        _openedAt = null;
        _tab = (GlyphButton)sender;
        _tabPause.Start();
    }

    internal void OnTabRested()
    {
        _tabPause.Stop();
        if (_tab is { } tab && IsExpanded && !_showsSite && !IsText(Keyboard.FocusedElement) && !tab.IsOn)
        {
            PageRequested?.Invoke(PageOf(tab));
        }
    }

    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void OnMicrophone(object sender, RoutedEventArgs e) => _microphone?.Toggle();

    /// <summary>Call <see cref="Update"/> afterwards, because only the open card has rows.</summary>
    public void SetView(IslandView view)
    {
        bool was = IsExpanded;
        _view = view;
        _tabPause.Stop();
        _openedAt = IsExpanded ? was ? _openedAt : Stopwatch.GetTimestamp() : null;
        if (was != IsExpanded && UIElementAutomationPeer.FromElement(this) is IslandPeer peer)
        {
            peer.Report(IsExpanded);
        }

        Compact.Visibility = Show(!IsStrip && view == IslandView.Compact);
        Seat.Visibility = Show(_besideClock && !IsStrip && view == IslandView.Compact);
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

    /// <summary>The window itself moved, and the shape should stay where it is on the screen.</summary>
    public void Shift(double x, double y)
    {
        StopMotion();
        SetShape(Rect.Offset(ShapeBounds, x, y));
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
                Rect inside = Rect.Intersect(shape, new Rect(_stage)); // The spring goes a little too far, and the window ends here.
                shape = !inside.IsEmpty ? inside : new Rect( // It comes from a place the window no longer reaches.
                    Math.Clamp(shape.X, 0, Math.Max(0, _stage.Width - shape.Width)), Math.Clamp(shape.Y, 0, Math.Max(0, _stage.Height - shape.Height)),
                    shape.Width, shape.Height);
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

    /// <param name="canOpen">The window or terminal it is about can be brought to the front.</param>
    public void SetAlert(Alert? alert, PrivacyReason reason, bool inline, bool canOpen = false)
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

        TaskWording wording = PrivacyText.WordingOf(reason);
        TaskItem? task = wording != TaskWording.Neutral ? (alert as TaskAlert)?.Transition.Task : null;
        string text = task is not null ? TaskText.Detailed(task, wording)
            : alert?.Text(wording == TaskWording.Names ? PrivacyLevel.Details : PrivacyLevel.Generic) ?? string.Empty;
        (string title, string note) = task is not null ? TaskText.Notice(task, wording) : (text, string.Empty);
        if (alert is AppAlert { Notice: var from } app && wording != TaskWording.Neutral)
        {
            // Every display that others don't share says who, and only one that shows names says what.
            (title, note) = (from.App, wording == TaskWording.Names || app.HidesText ? app.Message : "New notification");
            text = $"{title}: {note}";
        }

        ImageSource? logo = !inline && alert is AppAlert { Notice.Logo: { } bytes } && wording != TaskWording.Neutral ? Decode(bytes) : null;
        BannerLogo.Source = logo;
        BannerLogo.Visibility = Show(logo is not null);
        BannerSymbol.Visibility = Show(logo is null);
        bool done = alert is NoticeAlert { Succeeded: true };
        (string glyph, Tone tone) = task is not null ? StatusMark.For(task) : done ? ("\uE73E", Tone.Active) : ("\uEA8F", Tone.Waiting); // The same bell for every kind, so it reveals nothing.
        BannerText.Text = inline ? string.Empty : title;
        BannerText.TextWrapping = note.Length > 0 ? TextWrapping.NoWrap : TextWrapping.Wrap;
        AutomationProperties.SetName(BannerText, inline ? string.Empty : text);
        BannerNote.Text = inline ? string.Empty : note;
        BannerNote.Visibility = Show(BannerNote.Text.Length > 0);
        BannerTool.Text = task is not null && !inline ? StatusMark.ToolOf(task) : string.Empty;
        BannerTool.Visibility = Show(BannerTool.Text.Length > 0);
        BannerOpen.Visibility = Show(canOpen && !inline);
        BannerSymbol.Glyph = glyph;
        bool herald = alert is AppAlert && !inline && wording != TaskWording.Neutral;
        BannerSymbol.Tone = herald ? Tone.Active : tone; // Like the ring around it.
        BannerSymbol.Margin = herald ? (_low ? new Thickness(1, 0, 16, 0) : new Thickness(4, 0, 20, 0)) : new Thickness(0, 0, 12, 0);
        if (herald)
        {
            BannerHerald.Show(
                logo is null ? BannerSymbol : BannerLogo, logo, _black ? Theme.Black.Surface : (GetValue(SurfaceProperty) as SolidColorBrush)?.Color ?? Theme.Dark.Surface,
                (TryFindResource("Island.Active") as SolidColorBrush)?.Color ?? Theme.Dark.Active, alert!.Duration);
        }
        else
        {
            BannerHerald.Hide();
        }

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

    private static BitmapImage? Decode(byte[] picture)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelHeight = 64;
            image.StreamSource = new System.IO.MemoryStream(picture);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception error) when (error is NotSupportedException or System.IO.IOException or ArgumentException or InvalidOperationException
            or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    internal static void Announce(TextBlock text) =>
        (UIElementAutomationPeer.FromElement(text) ?? UIElementAutomationPeer.CreatePeerForElement(text))
            ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
