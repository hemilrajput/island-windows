using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using Island.Core.Audio;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Core.Tasks;

namespace Island.Desktop;

internal enum IslandView { Compact, Banner, Expanded }

/// <summary>View only. Size, position and lifetime belong to <see cref="IslandHost"/>.</summary>
internal partial class IslandWindow : Window
{
    private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
        "Progress", typeof(double), typeof(IslandWindow),
        new PropertyMetadata(1.0, (d, e) => ((IslandWindow)d).DrawMotion((double)e.NewValue)));

    private IslandView _view = IslandView.Compact;
    private Motion? _motion;
    private MicrophoneHub? _microphone;
    private bool _controlsOpen;

    private sealed record Motion(Rect From, Rect To);

    public IslandWindow() => InitializeComponent();

    public event Action? ControlsRequested;

    public void SetTasks(TaskHub hub, TaskSnapshot snapshot, PrivacyReason reason, bool offersPersonal = false)
    {
        IslandStatus status = snapshot.Status;
        string text = status.GenericText; // Too narrow for project names, so always neutral.
        bool waiting = status.Waiting > 0;
        Summary.Text = text;
        Unread.Text = status.Unread > 0 ? status.Unread.ToString() : string.Empty;
        Attention.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;
        Dot.Visibility = waiting ? Visibility.Collapsed : Visibility.Visible;
        Dot.SetResourceReference(
            System.Windows.Shapes.Shape.FillProperty, status.Active > 0 ? "Island.Active" : "Island.Secondary");
        CardUnread.Text = status.Unread > 0 ? $"{status.Unread} unread" : string.Empty;
        if (_view == IslandView.Expanded && !_controlsOpen)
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
        Media.Update(hub, privacy);
        bool title = privacy == PrivacyLevel.Details && hub.Current is { Playing: true }
            && status is { Active: 0, Waiting: 0 };
        Note.Visibility = Show(title);
        if (title)
        {
            Dot.Visibility = Visibility.Collapsed;
            Summary.Text = hub.Current!.Title;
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
        if (use.IsActive)
        {
            AutomationProperties.SetName(SensorIcons, use.Describe(false));
            AutomationProperties.SetName(this, $"{AutomationProperties.GetName(this)} {use.Describe(false)}.");
        }

        _microphone = microphone;
        MutedButton.Visibility = Show(microphone.IsMuted);
        MicrophoneButton.Visibility = Show(microphone.IsAvailable);
        MicrophoneButton.Content = microphone.IsMuted ? "\uF781" : "\uE720";
        MicrophoneButton.SetResourceReference(ForegroundProperty, microphone.IsMuted ? "Island.Waiting" : "Island.Text");
        AutomationProperties.SetName(MicrophoneButton, microphone.IsMuted ? "Unmute microphone" : "Mute microphone");
        if (microphone.IsMuted)
        {
            AutomationProperties.SetName(this, $"{AutomationProperties.GetName(this)} Microphone muted.");
        }
    }

    /// <summary>Swaps the task list for the Controls page. Call <see cref="SetTasks"/> afterwards.</summary>
    public void ShowControls(bool open)
    {
        _controlsOpen = open;
        TasksPage.Visibility = Show(!open);
        Controls.Visibility = Show(open);
        Heading.Text = open ? "Controls" : "Tasks";
        ControlsButton.Content = open ? "\uE8FD" : "\uE9E9";
        AutomationProperties.SetName(ControlsButton, open ? "Show tasks" : "Show controls");
    }

    public void SetControls(ControlsHub hub)
    {
        ControlsButton.Visibility = Show(hub.IsEnabled);
        if (_controlsOpen)
        {
            Controls.Update(hub);
        }
    }

    private void OnControls(object sender, RoutedEventArgs e) => ControlsRequested?.Invoke();

    private void OnMicrophone(object sender, RoutedEventArgs e) => _microphone?.Toggle();

    /// <summary>Call <see cref="SetTasks"/> afterwards, because only the open card has rows.</summary>
    public void SetView(IslandView view)
    {
        _view = view;
        Compact.Visibility = Show(view == IslandView.Compact);
        Banner.Visibility = Show(view == IslandView.Banner);
        Card.Visibility = Show(view == IslandView.Expanded);
    }

    public bool IsMoving => _motion is not null;

    /// <summary>The drawn shape inside the window, in DIPs.</summary>
    public Rect ShapeBounds { get; private set; }

    /// <summary>
    /// Morphs the drawn shape from where it is now. The content is laid out once at its final size,
    /// so no frame needs a window resize or new text layout.
    /// </summary>
    public void StartMotion(Rect to, TimeSpan duration, Action completed)
    {
        var motion = _motion = new Motion(ShapeBounds, to);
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
        _motion = null;
        BeginAnimation(ProgressProperty, null);
        LayOutBody(shape);
        Draw(shape, 1);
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
                    At(motion.From.Width, motion.To.Width), At(motion.From.Height, motion.To.Height)),
                progress);
        }
    }

    private void Draw(Rect shape, double opacity)
    {
        ShapeBounds = shape;
        Shape.Margin = new Thickness(shape.X, shape.Y, 0, 0);
        Shape.Width = shape.Width;
        Shape.Height = shape.Height;
        Body.Opacity = opacity;
    }

    public void SetAlert(TaskItem? task, PrivacyLevel privacy, bool inline)
    {
        string text = task is null ? string.Empty
            : privacy == PrivacyLevel.Details ? TaskText.Detailed(task) : TaskText.Generic(task);
        BannerText.Text = inline ? string.Empty : text;
        BannerSymbol.Text = task is null ? string.Empty : privacy == PrivacyLevel.Details ? TaskText.Symbol(task) : "!";
        Inline.Text = inline ? text : string.Empty;
        Inline.Visibility = Show(inline && task is not null);
        if (task is not null)
        {
            Announce(inline ? Inline : BannerText);
        }
    }

    internal static void Announce(TextBlock text) =>
        (UIElementAutomationPeer.FromElement(text) ?? UIElementAutomationPeer.CreatePeerForElement(text))
            ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
