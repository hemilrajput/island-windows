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
    private readonly Ticker _lines;
    private MediaHub? _hub;
    private LyricSheet? _sheet;
    private bool _updating;
    private bool _dragging;
    private bool _wide, _details, _hasPosition;

    public NowPlayingView()
    {
        InitializeComponent();
        _lines = new Ticker(LyricsPart, () => _hub?.Current is { Playing: true } song ? _sheet?.UntilNext(song.PositionAt(_hub.Now)) : null, ShowLine);
        foreach (PlayerSite site in PlayerSite.All)
        {
            var button = new GlyphButton
            {
                Glyph = "\uE8D6", Label = site.Name, Content = $"Open {site.Name}", Margin = new Thickness(4, 0, 4, 8),
            };
            button.SetResourceReference(StyleProperty, "Island.InfoTile");
            button.Click += (_, _) => PlayerRequested?.Invoke(site.Kind);
            PlayerButtons.Children.Add(button);
        }

        _tick.Tick += (_, _) => ShowPosition();
        IsVisibleChanged += (_, _) => RunTimer();
        Unloaded += (_, _) => _tick.Stop();
    }

    public event Action<PlayerKind>? PlayerRequested;

    internal bool IsTicking => _tick.IsEnabled;

    public void Update(MediaHub hub, PrivacyLevel privacy, bool players = false, LyricsHub? lyrics = null)
    {
        _hub = hub;
        NowPlaying? media = hub.Current;
        Block.Visibility = Show(media is not null || !players);
        Players.Visibility = Show(players);
        Players.Margin = new Thickness(0, media is null ? 0 : 14, 0, 0);
        Invitation.Visibility = Show(media is null);
        bool details = _details = media is not null && privacy == PrivacyLevel.Details;
        TitleText.Text = details ? media!.Title : string.Empty; // Arrange fills in the rest.
        ArtistText.Text = details ? media!.Artist : string.Empty;
        ArtistText.Visibility = Show(ArtistText.Text.Length > 0);
        Cover.Visibility = Show(details);
        Arrange();
        ImageSource? art = details ? hub.Artwork : null;
        if (!ReferenceEquals((Cover.Background as ImageBrush)?.ImageSource, art))
        {
            Cover.Background = art is null ? null : new ImageBrush(art) { Stretch = Stretch.UniformToFill };
        }

        NoCover.Visibility = Show(art is null);
        _hasPosition = details && media!.Duration > TimeSpan.Zero;
        Seek.Visibility = Elapsed.Visibility = Total.Visibility = Show(_hasPosition);
        Wave.Update(details && media!.Playing, AllowsMotion ? hub.Meter : null);
        Previous.IsEnabled = media?.CanPrevious == true;
        Next.IsEnabled = media?.CanNext == true;
        Toggle.IsEnabled = media?.CanToggle == true;
        Toggle.Content = media?.Playing == true ? "\uE769" : "\uE768";
        AutomationProperties.SetName(Toggle, media?.Playing == true ? "Pause" : "Play");
        Seek.IsEnabled = media?.CanSeek == true;
        _sheet = _hasPosition ? lyrics?.For(media!) : null; // Without a position nobody knows which line it is.
        LyricsPart.Visibility = Show(_sheet is not null);
        ShowPosition();
        RunTimer();
        ShowLine();
        _lines.Restart();
    }

    internal bool FollowsLines => _lines.IsRunning;

    private void ShowLine()
    {
        if (_sheet is not { } sheet || _hub?.Current is not { } song)
        {
            LineBefore.Text = LineNow.Text = LineAfter.Text = string.Empty;
            return;
        }

        int now = sheet.IndexAt(song.PositionAt(_hub.Now));
        LineBefore.Text = Line(now - 1);
        LineNow.Text = now < 0 ? "♪" : Line(now);
        LineAfter.Text = Line(now + 1);

        string Line(int index) => index < 0 || index >= sheet.Lines.Count ? string.Empty
            : sheet.Lines[index].Text is { Length: > 0 } text ? text : "♪";
    }

    /// <summary>Whether the wave may follow the sound.</summary>
    public bool AllowsMotion { get; set; } = true;

    /// <summary>A wide card has the wave between the cover and everything else.</summary>
    public void SetWide(bool wide)
    {
        if (_wide != wide)
        {
            _wide = wide;
            Arrange();
        }
    }

    private void Arrange()
    {
        bool details = _details, stacked = details && !_wide;
        PlayerButtons.Columns = _wide ? 2 : 1; // Side by side, a narrow card cuts their names.
        if (!details)
        {
            TitleText.Text = _wide ? "Media playing" : "Music";
        }

        Neutral.Visibility = Show(!details && _wide);

        Cover.Width = Cover.Height = stacked ? 96 : 100;
        Cover.Margin = new Thickness(0, 0, stacked ? 16 : 0, 0);
        Grid.SetRowSpan(Cover, stacked ? 2 : 3);
        Wave.Visibility = Show(details && _wide);
        Words.Margin = new Thickness(details && _wide ? 16 : 0, 0, 0, 0);
        Words.VerticalAlignment = details ? VerticalAlignment.Top : VerticalAlignment.Center;
        TitleText.FontSize = details ? 17 : 16;

        // Beside the cover: the buttons right under the words, and the song's position across the whole card.
        // On a wide card everything shares the last column, with the times on both sides of the buttons.
        int transport = stacked ? 1 : details ? 2 : 0;
        Grid.SetRow(Transport, transport);
        Grid.SetColumn(Transport, details ? 2 : 3);
        Transport.HorizontalAlignment = stacked ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        Transport.VerticalAlignment = stacked ? VerticalAlignment.Bottom : VerticalAlignment.Center;
        Transport.Margin = new Thickness(stacked ? -10 : details ? 16 : 8, 0, 0, 0);
        Grid.SetRow(Seek, stacked ? 2 : 1);
        Grid.SetColumn(Seek, stacked ? 0 : 2);
        Grid.SetColumnSpan(Seek, stacked ? 4 : 1);
        Seek.Margin = stacked ? new Thickness(42, 12, 42, 0) : new Thickness(16, 2, 0, 0);
        foreach (TextBlock time in (TextBlock[])[Elapsed, Total])
        {
            Grid.SetRow(time, 2);
            Grid.SetColumn(time, stacked ? 0 : 2);
            Grid.SetColumnSpan(time, stacked ? 4 : 1);
            time.Margin = stacked ? new Thickness(0, 12, 0, 0) : new Thickness(16, 0, 0, 0);
        }

        Block.Height = details ? double.NaN : 64;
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
        IsVisible && _hasPosition && _hub?.Current?.Playing == true;

    private void ShowPosition()
    {
        if (_dragging)
        {
            return;
        }

        NowPlaying? media = _hasPosition ? _hub?.Current : null;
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
