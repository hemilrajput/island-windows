using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Island.Core.Alerts;
using Island.Core.Audio;
using Island.Core.Geometry;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Core.Tasks;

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
    private MicrophoneHub? _microphone;
    private ImageSource? _cover;
    private object? _look; // A CoverLook, the picture of the frosted look, or null for the plain surface.
    private ImageBrush? _frost;
    private Size _stage;
    private Func<Rgb, ImageSource?>? _backdrop;

    private sealed record Motion(Rect From, Rect To, UIElement Content, double Opacity);

    public IslandWindow()
    {
        InitializeComponent();
        SetResourceReference(SurfaceProperty, "Island.Surface");
    }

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
            foreach (GlyphButton button in new[] { TasksButton, MusicButton, ControlsButton })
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

    public void SetTasks(TaskHub hub, TaskSnapshot snapshot, PrivacyReason reason, bool offersPersonal = false)
    {
        IslandStatus status = snapshot.Status;
        if (IsStrip)
        {
            ActiveLabel.Text = $"Active {status.Active}";
            ReviewLabel.Text = $"Review {snapshot.ReviewCount}";
            ActiveNumber.Text = ActiveShort.Text = status.Active.ToString();
            ReviewNumber.Text = ReviewShort.Text = snapshot.ReviewCount.ToString();
            StripUnread.Text = status.Unread.ToString();
            AutomationProperties.SetName(ActiveCell, ActiveLabel.Text);
            AutomationProperties.SetName(ReviewCell, ReviewLabel.Text);
            AutomationProperties.SetName(OpenBoard, $"Tasks, {status.Unread} unread");
            AutomationProperties.SetName(this, $"Island. {ActiveLabel.Text}. {ReviewLabel.Text}. {status.Unread} unread.");
            Tasks.Clear();
            return;
        }

        string text = status.GenericText; // Too narrow for project names, so always neutral.
        bool waiting = status.Waiting > 0, active = status.Active > 0;
        Summary.Text = waiting ? $"{status.Waiting} waiting" : active ? $"{status.Active} running" : text;
        ShortSummary.Text = waiting ? status.Waiting.ToString() : active ? status.Active.ToString() : "Idle";
        AutomationProperties.SetName(ShortSummary, Summary.Text);
        Unread.Text = status.Unread > 0 ? status.Unread.ToString() : string.Empty;
        UnreadBadge.Visibility = Show(status.Unread > 0);
        Attention.Visibility = Show(waiting);
        Dot.Visibility = Show(!waiting);
        Dot.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, active ? "Island.Active" : "Island.Secondary");
        if (active)
        {
            Dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Island.Active");
        }
        else
        {
            Dot.Fill = null;
        }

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

        AutomationProperties.SetName(this, $"Island. {text}. {status.Unread} unread.");
    }

    /// <summary>Call after <see cref="SetTasks"/>. A song title fills the small island only when no task needs it.</summary>
    public void SetMedia(MediaHub hub, IslandStatus status, PrivacyLevel privacy)
    {
        bool details = privacy == PrivacyLevel.Details;
        Media.Update(hub, privacy);
        MusicButton.Visibility = Show(hub.Current is not null);
        ShowTabs();
        _cover = details ? hub.Artwork : null; // Its colours would reveal what is playing.
        ShowLook();
        bool title = details && hub.Current is { Playing: true } && status is { Active: 0, Waiting: 0 };
        // Share the existing decoded image. Never keep a private cover on the compact surface after a move.
        MiniCover.Background = _attached && title ? Media.Cover.Background : null;
        MiniCover.Visibility = Show(MiniCover.Background is not null);
        CompactMark.Visibility = Show(MiniCover.Background is null);
        Note.Visibility = Show(title);
        if (title)
        {
            Dot.Visibility = Visibility.Collapsed;
            Summary.Text = ShortSummary.Text = hub.Current!.Title; // The short one is trimmed when it must be.
            AutomationProperties.SetName(ShortSummary, Summary.Text);
            AutomationProperties.SetName(this, $"Island. Playing {hub.Current.Title}. {status.Unread} unread.");
        }
    }

    /// <summary>Call last. Muted and in use are not personal, so every display shows them. The app's name is.</summary>
    public void SetMicrophone(MicrophoneHub microphone, SensorUse use, PrivacyLevel privacy)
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

        _microphone = microphone;
        MutedButton.Visibility = Show(microphone.IsMuted);
        MicrophoneButton.Visibility = Show(microphone.IsAvailable);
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

    /// <summary>Call <see cref="SetTasks"/> and <see cref="SetControls"/> afterwards, because only the open page is filled.</summary>
    public void ShowPage(CardPage page)
    {
        _page = page;
        TasksPage.Visibility = Show(page == CardPage.Tasks);
        OtherPages.Visibility = Show(page != CardPage.Tasks);
        Media.Visibility = Show(page == CardPage.Music);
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
        Media.SetWideNotch(_attached && width >= 420);
        TasksButton.MinWidth = MusicButton.MinWidth = ControlsButton.MinWidth = narrow ? 30 : 34;
        MicrophoneButton.Width = SettingsButton.Width = BoardButton.Width = narrow ? 30 : 34;
        Body.Width = room.Width;
        UpdateLayout(); // A change deep inside reaches the card only through layout. The width is final, so the text is set once.
        TasksScroll.MaxHeight = Tasks.MeasureTop(narrow ? PanelSpec.VisibleRows - 1 : PanelSpec.VisibleRows, room.Width - Card.Margin.Left - Card.Margin.Right);
        Card.Measure(room);
        Body.InvalidateMeasure(); // The next layout uses the real height again.
        return Card.DesiredSize.Height + 2;
    }

    public void SetControls(ControlsHub hub)
    {
        ControlsButton.Visibility = Show(hub.IsEnabled);
        ShowTabs();
        if (_view == IslandView.Expanded && _page == CardPage.Controls)
        {
            Controls.Update(hub);
        }
    }

    /// <summary>A lone tab would be a button that does nothing, so a heading takes its place.</summary>
    private void ShowTabs()
    {
        bool several = MusicButton.Visibility == Visibility.Visible || ControlsButton.Visibility == Visibility.Visible;
        Tabs.Visibility = Show(several);
        Heading.Visibility = Show(!several);
        foreach (GlyphButton tab in (GlyphButton[])[TasksButton, MusicButton, ControlsButton])
        {
            bool open = PageOf(tab) == _page;
            string name = (string)tab.Content;
            tab.IsOn = open;
            tab.ToolTip = open && !_attached ? null : name;
            AutomationProperties.SetName(tab, open ? name : $"Show {name.ToLowerInvariant()}");
            AutomationProperties.SetItemStatus(tab, open ? "Selected" : string.Empty);
        }
    }

    private CardPage PageOf(object tab) =>
        tab == MusicButton ? CardPage.Music : tab == ControlsButton ? CardPage.Controls : CardPage.Tasks;

    /// <summary>Where the frosted look gets its picture from. The size is the window's, in DIPs.</summary>
    public void SetBackdrop(Size stage, Func<Rgb, ImageSource?> backdrop)
    {
        (_stage, _backdrop) = (stage, backdrop);
        ShowLook();
    }

    public void RefreshBackdrop() => ShowLook();

    /// <summary>Only floating Music takes the cover colours. An attached notch keeps its own surface.</summary>
    private void ShowLook()
    {
        Color surface = (GetValue(SurfaceProperty) as SolidColorBrush)?.Color ?? Theme.Dark.Surface;
        var tone = new Rgb(surface.R, surface.G, surface.B);
        CoverLook? cover = null;
        ImageSource? frost = null;
        if (!SystemParameters.HighContrast)
        {
            cover = !_attached && _view == IslandView.Expanded && _page == CardPage.Music ? CoverLook.For(_cover, surface) : null;
            frost = cover is null ? _backdrop?.Invoke(tone) : null;
        }

        object? look = cover is not null ? cover : frost;
        if (_look == look)
        {
            return;
        }

        _look = look;
        _frost = null;
        bool dark = tone.Luminance < 0.5;
        Body.Resources = cover?.Resources ?? (frost is null ? [] : Glass.Colours(dark)); // Suits the colours behind.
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

    private void PlaceFrost()
    {
        if (_frost is not null && _stage.Width > 0)
        {
            _frost.Viewport = new Rect(-ShapeBounds.X, -ShapeBounds.Y, _stage.Width, _stage.Height);
        }
    }

    internal bool IsTinted => _look is CoverLook;

    internal bool IsFrosted => _frost is not null;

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
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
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
            Draw(
                new Rect(
                    At(motion.From.X, motion.To.X), At(motion.From.Y, motion.To.Y),
                    At(motion.From.Width, motion.To.Width), At(motion.From.Height, motion.To.Height)));
            Fade(At(motion.Opacity, 1));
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
