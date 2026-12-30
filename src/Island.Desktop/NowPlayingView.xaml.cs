using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Island.Core.Controls;
using Island.Core.Media;
using Island.Core.Settings;

namespace Island.Desktop;

/// <summary>Song and controls. On a restricted display only the controls exist.</summary>
internal partial class NowPlayingView : UserControl
{
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Ticker _lines;
    private MediaHub? _hub;
    private ControlsHub? _controls;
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
            PlayerButtons.Children.Add(ButtonFor(site, 36, new Thickness(8, 0, 0, 0)));
            SongPlayers.Children.Add(ButtonFor(site, 26, new Thickness(0, 0, 8, 0)));
        }

        _tick.Tick += (_, _) => ShowPosition();
        IsVisibleChanged += (_, _) =>
        {
            RunTimer();
            ShowVolume();
        };
        Unloaded += (_, _) =>
        {
            _tick.Stop();
            _controls?.SetVolumeViewer(this, false);
        };
    }

    /// <summary>Our own symbols, not the marks of the companies. Each has its shape and its colour, and its name as a tooltip.</summary>
    private GlyphButton ButtonFor(PlayerSite site, double size, Thickness margin)
    {
        (string glyph, Color color) = site.Kind == PlayerKind.Spotify ? ("\uE93E", Color.FromRgb(0x15, 0x80, 0x3D)) : ("\uF5B0", Color.FromRgb(0xD3, 0x2F, 0x2F));
        var button = new GlyphButton
        {
            Glyph = glyph, Content = $"Open {site.Name}", ToolTip = $"Open {site.Name}", Background = Theme.Frozen(color), Margin = margin,
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.SetResourceReference(StyleProperty, "Island.PlayerButton");
        (button.Width, button.Height) = (size, size);
        button.Click += (_, _) => PlayerRequested?.Invoke(site);
        return button;
    }

    public event Action<PlayerSite>? PlayerRequested;

    /// <summary>Someone wants to see songs on displays that hide names.</summary>
    public event Action? NamesRequested;

    internal bool IsTicking => _tick.IsEnabled;

    /// <summary>Offers to name songs where that choice is open.</summary>
    public void Update(
        MediaHub hub, PrivacyLevel privacy, bool players = false, LyricsHub? lyrics = null, ControlsHub? controls = null, bool offersNames = false)
    {
        (_hub, _controls) = (hub, controls);
        NowPlaying? media = hub.Current;
        Block.Visibility = Show(media is not null);
        Invitation.Visibility = Show(media is null && players);
        SongPlayers.Visibility = Show(players);
        bool details = _details = media is not null && privacy == PrivacyLevel.Details;
        TitleText.Text = details ? media!.Title : string.Empty; // Arrange fills in the rest.
        ArtistText.Text = details ? media!.Artist : string.Empty;
        TitleText.ToolTip = details ? media!.Title : null; // A long one is cut.
        ArtistText.Visibility = Show(ArtistText.Text.Length > 0);
        Cover.Visibility = Show(details);
        NamesRow.Visibility = Show(media is not null && !details && offersNames);
        Arrange();
        ImageSource? art = details ? hub.Artwork : null;
        if (!ReferenceEquals((Cover.Background as ImageBrush)?.ImageSource, art))
        {
            Cover.Background = art is null ? null : new ImageBrush(art) { Stretch = Stretch.UniformToFill };
        }

        NoCover.Visibility = Show(art is null);
        _hasPosition = details && media!.Duration > TimeSpan.Zero;
        Seek.Visibility = Elapsed.Visibility = Total.Visibility = Show(_hasPosition);
        WaveLine.SetIsWavy(Seek, media?.Playing == true);
        Wave.Update(details && media!.Playing, AllowsMotion ? hub.Meter : null);
        Previous.IsEnabled = media?.CanPrevious == true;
        Next.IsEnabled = media?.CanNext == true;
        Toggle.IsEnabled = media?.CanToggle == true;
        Toggle.Content = media?.Playing == true ? "\uF8AE" : "\uF5B0";
        AutomationProperties.SetName(Toggle, media?.Playing == true ? "Pause" : "Play");
        Seek.IsEnabled = media?.CanSeek == true;
        _sheet = _hasPosition ? lyrics?.For(media!) : null; // Without a position nobody knows which line it is.
        LyricsPart.Visibility = Show(_sheet is not null);
        ShowPosition();
        ShowVolume();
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

    /// <summary>A wide card has the buttons beside the words, and room for a wave.</summary>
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
        if (!details)
        {
            TitleText.Text = _wide ? "Media playing" : "Music";
        }

        Neutral.Visibility = Show(!details && _wide);
        Cover.Width = Cover.Height = stacked ? 72 : 92;
        Wave.Visibility = Show(details && _wide);
        Extras.Visibility = Show(Wave.Visibility == Visibility.Visible || SongPlayers.Visibility == Visibility.Visible);
        Extras.Margin = new Thickness(0, details ? 8 : 3, 0, 0);
        TitleText.FontSize = !details ? 16 : stacked ? 17 : 19;
        Grid.SetColumnSpan(Words, stacked ? 2 : 1);
        Grid.SetRow(Transport, stacked ? 1 : 0);
        Grid.SetColumn(Transport, stacked ? 0 : 2);
        Grid.SetColumnSpan(Transport, stacked ? 3 : 1);
        Transport.Margin = new Thickness(stacked ? 0 : 8, stacked ? 12 : 0, 0, 0);
        VolumeSlider.Width = stacked ? 96 : 130;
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

    /// <summary>The volume of the PC. Read only while this page can be seen.</summary>
    public void ShowVolume()
    {
        _controls?.SetVolumeViewer(this, _details && IsVisible);
        VolumeState? volume = _details ? _controls?.Volume : null;
        VolumePart.Visibility = Show(volume is not null);
        Foot.Visibility = Show(_hasPosition || volume is not null);
        if (volume is null)
        {
            return;
        }

        _updating = true;
        VolumeSlider.Value = volume.Percent;
        _updating = false;
        VolumeButton.Content = volume.Muted ? "\uE74F" : volume.Percent == 0 ? "\uE992" : volume.Percent < 50 ? "\uE994" : "\uE995";
        VolumeButton.ToolTip = volume.Muted ? "Unmute" : "Mute";
        AutomationProperties.SetName(VolumeButton, volume.Muted ? "Unmute sound" : "Mute sound");
    }

    private void OnVolume(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_updating)
        {
            _controls?.SetVolume((int)Math.Round(e.NewValue));
        }
    }

    private void OnVolumeButton(object sender, RoutedEventArgs e) => _controls?.ToggleVolume();

    private void OnNames(object sender, RoutedEventArgs e) => NamesRequested?.Invoke();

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
        Total.Text = media is null ? string.Empty : Left(media.Duration - position);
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
            Total.Text = Left(TimeSpan.FromSeconds(Seek.Maximum - e.NewValue));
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

    private static string Left(TimeSpan time) => $"-{NowPlaying.Clock(time)}";

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
