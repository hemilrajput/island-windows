using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Island.Core.Media;
using Island.Core.Settings;

namespace Island.Desktop;

/// <summary>Song and controls. On a restricted display only the controls exist.</summary>
internal partial class NowPlayingView : UserControl
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private MediaHub? _hub;
    private bool _updating;
    private bool _dragging;
    private bool _wideNotch;

    public NowPlayingView()
    {
        InitializeComponent();
        _tick.Tick += (_, _) => ShowPosition();
        IsVisibleChanged += (_, _) => RunTimer();
        Unloaded += (_, _) => _tick.Stop();
    }

    internal bool IsTicking => _tick.IsEnabled;

    public void Update(MediaHub hub, PrivacyLevel privacy)
    {
        _hub = hub;
        NowPlaying? media = hub.Current;
        bool details = media is not null && privacy == PrivacyLevel.Details;
        TitleText.Text = details ? media!.Title : "Media playing";
        ArtistText.Text = details ? media!.Artist : string.Empty;
        ArtistText.Visibility = Show(ArtistText.Text.Length > 0);
        Cover.Visibility = Show(details);
        Neutral.Visibility = Show(!details);
        ArrangeFor(details);
        ImageSource? art = details ? hub.Artwork : null;
        if (!ReferenceEquals((Cover.Background as ImageBrush)?.ImageSource, art))
        {
            Cover.Background = art is null ? null : new ImageBrush(art) { Stretch = Stretch.UniformToFill };
        }

        NoCover.Visibility = Show(art is null);
        Timeline.Visibility = Show(details && media!.Duration > TimeSpan.Zero);
        Previous.IsEnabled = media?.CanPrevious == true;
        Next.IsEnabled = media?.CanNext == true;
        Toggle.IsEnabled = media?.CanToggle == true;
        Toggle.Content = media?.Playing == true ? "\uE769" : "\uE768";
        AutomationProperties.SetName(Toggle, media?.Playing == true ? "Pause" : "Play");
        Seek.IsEnabled = media?.CanSeek == true;
        ShowPosition();
        RunTimer();
    }

    /// <summary>Use a single row when the title and all three buttons can share the space.</summary>
    public void SetWideNotch(bool wide)
    {
        if (_wideNotch != wide)
        {
            _wideNotch = wide;
            ArrangeFor(Cover.Visibility == Visibility.Visible);
        }
    }

    private void ArrangeFor(bool details)
    {
        bool stacked = details && !_wideNotch;
        Grid.SetColumn(Transport, stacked ? 1 : 2);
        Transport.VerticalAlignment = stacked ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        Transport.Margin = new Thickness(stacked ? -10 : 8, 0, 0, 0);
        Words.VerticalAlignment = stacked ? VerticalAlignment.Top : VerticalAlignment.Center;
        TitleText.FontSize = details ? 18 : 16;
        Cover.Width = Cover.Height = stacked ? 96 : 76;
        Block.Height = details ? Cover.Height : 64;
        Block.Padding = new Thickness(details ? 0 : 12, 0, details ? 0 : 12, 0);
        Block.BorderThickness = new Thickness(details ? 0 : 1);
        if (details)
        {
            Block.Style = null;
        }
        else
        {
            Block.SetResourceReference(StyleProperty, "Island.Block");
        }
    }

    /// <summary>Nothing ticks unless a moving position can be seen.</summary>
    private void RunTimer() => _tick.IsEnabled =
        IsVisible && Timeline.Visibility == Visibility.Visible && _hub?.Current?.Playing == true;

    private void ShowPosition()
    {
        if (_dragging)
        {
            return;
        }

        NowPlaying? media = Timeline.Visibility == Visibility.Visible ? _hub?.Current : null;
        TimeSpan position = media?.PositionAt(_hub!.Now) ?? TimeSpan.Zero;
        _updating = true;
        Seek.Maximum = Math.Max(1, media?.Duration.TotalSeconds ?? 1);
        Seek.Value = position.TotalSeconds;
        _updating = false;
        Elapsed.Text = media is null ? string.Empty : NowPlaying.Clock(position);
        Total.Text = media is null ? string.Empty : NowPlaying.Clock(media.Duration);
    }

    private void OnPrevious(object sender, RoutedEventArgs e) => _hub?.Send(MediaCommand.Previous);

    private void OnToggle(object sender, RoutedEventArgs e) => _hub?.Send(MediaCommand.Toggle);

    private void OnNext(object sender, RoutedEventArgs e) => _hub?.Send(MediaCommand.Next);

    private void OnSeek(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating)
        {
            return;
        }

        if (_dragging)
        {
            Elapsed.Text = NowPlaying.Clock(TimeSpan.FromSeconds(e.NewValue));
        }
        else
        {
            _hub?.Send(MediaCommand.Seek, TimeSpan.FromSeconds(e.NewValue));
        }
    }

    private void OnDragStarted(object sender, DragStartedEventArgs e) => _dragging = true;

    private void OnDragCompleted(object sender, DragCompletedEventArgs e)
    {
        _dragging = false;
        _hub?.Send(MediaCommand.Seek, TimeSpan.FromSeconds(Seek.Value)); // One request, not one per pixel.
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
