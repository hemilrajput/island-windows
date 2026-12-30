using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Media;
using Island.Core.Settings;
using Island.Desktop;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

/// <summary>Uses a made-up browser. No website is opened, and no window takes the keyboard.</summary>
[Collection("Windows")]
public class PlayerTests
{
    private static readonly PixelRect Away = new(-9000, -9000, -8520, -8360);

    [Theory]
    [InlineData(1920)]
    [InlineData(360)]
    public void Music_page_offers_the_players_with_and_without_a_song(int width) => Run(() =>
    {
        using var desk = new Desk(width, styled: true, IslandShape.Attached);
        List<(Surface On, PlayerKind Kind)> asked = [];
        desk.Windows.PlayerRequested += (surface, kind) => asked.Add((surface, kind));
        desk.Expand(true);
        Assert.False(desk.Open.MusicButton.IsVisible);

        desk.Media.OfferPlayers(true);
        Assert.Equal((CardPage.Tasks, CardPage.Tasks), (desk.Details.Page, desk.Counts.Page)); // Only a way to start a song.
        foreach ((IslandWindow window, IslandHost host) in new[] { (desk.Open, desk.Details), (desk.Closed, desk.Counts) })
        {
            Click(window.MusicButton);
            Settle(desk);
            Fits(host);
            Assert.False(window.Media.Block.IsVisible);
            Assert.True(window.Media.Invitation.IsVisible);
            foreach (GlyphButton button in window.Media.PlayerButtons.Children)
            {
                Click(button);
            }
        }

        Assert.Equal([PlayerKind.YouTubeMusic, PlayerKind.Spotify, PlayerKind.YouTubeMusic, PlayerKind.Spotify], asked.Select(a => a.Kind));
        Assert.Equal([desk.Details.Surface, desk.Counts.Surface], asked.Select(a => a.On).Distinct());

        desk.Play(null);
        Settle(desk);
        Fits(desk.Details);
        Fits(desk.Counts);
        Assert.True(desk.Open.Media.Block.IsVisible && desk.Open.Media.Players.IsVisible);
        Assert.False(desk.Open.Media.Invitation.IsVisible);

        desk.Media.OfferPlayers(false);
        Assert.False(desk.Open.Media.Players.IsVisible);
        desk.Media.Publish(null, null);
        Assert.NotEqual(CardPage.Music, desk.Details.Page);
    });

    [Theory]
    [InlineData(PrivacyReason.None, true)]
    [InlineData(PrivacyReason.Unsaved, true)]
    [InlineData(PrivacyReason.CountsOnly, true)]
    [InlineData(PrivacyReason.Mirrored, false)]
    [InlineData(PrivacyReason.Unverified, true)] // Such as a display that does not say what it is.
    public void Players_are_not_offered_on_mirrored_displays(PrivacyReason reason, bool offered) => Run(() =>
    {
        using var desk = new Desk();
        desk.Media.OfferPlayers(true);
        IslandFeeds feeds = IslandFeeds.Create(desk.Tasks, desk.Media);
        Assert.Equal((offered, false), (feeds.Offers(reason).Music, feeds.Offers(reason).Playing));
        desk.Play(null);
        Assert.Equal((true, true), (feeds.Offers(reason).Music, feeds.Offers(reason).Playing));
    });

    [Fact]
    public void Closing_the_window_leaves_the_music_on_until_it_is_quiet_for_a_while() => Run(() =>
    {
        List<Browser> made = [];
        PlayerWindow window = Make(made);
        PlayerSite music = PlayerSite.Of(PlayerKind.YouTubeMusic);
        window.Open(music, Away);
        Browser browser = Assert.Single(made);
        Assert.Equal([music], browser.Opened);
        Assert.Equal((Visibility.Hidden, "Opening YouTube Music…"), (browser.View.Visibility, window.Message.Text));
        browser.Show();
        Assert.Equal((Visibility.Visible, Visibility.Collapsed), (browser.View.Visibility, window.MessagePanel.Visibility));

        browser.Play(true);
        window.Close(); // As Alt+F4 does.
        Assert.False(window.IsVisible);
        Assert.True(window.IsLoadedInMemory && browser.Resting);
        Assert.False(window.IsWaitingToRelease);

        window.Open(music, Away);
        Assert.Equal([music], browser.Opened); // Still the same page and song.
        Assert.False(browser.Resting);
        window.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        browser.Play(false);
        Assert.True(window.IsWaitingToRelease);
        browser.Play(true);
        Assert.False(window.IsWaitingToRelease);

        browser.Play(false);
        window.Open(music, Away);
        Assert.False(window.IsWaitingToRelease); // Someone is looking at it.
        window.Conceal();
        Assert.True(window.IsWaitingToRelease);
        window.Release();
        Assert.True(browser.Disposed);
        Assert.False(window.IsLoadedInMemory || window.IsWaitingToRelease);

        window.Open(music, Away);
        Assert.Equal(2, made.Count);
        window.End();
        Assert.True(made[1].Disposed);
    });

    [Fact]
    public void Only_one_player_is_open_and_the_window_says_when_it_is_elsewhere() => Run(() =>
    {
        List<Browser> made = [];
        PlayerWindow window = Make(made);
        List<PlayerKind> asked = [];
        window.SiteRequested += asked.Add;
        window.Open(PlayerSite.Of(PlayerKind.YouTubeMusic), Away);
        Button[] tabs = [.. window.Sites.Children.OfType<Button>()];
        Assert.Equal(["Selected", string.Empty], tabs.Select(AutomationProperties.GetItemStatus));
        tabs[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal([PlayerKind.Spotify], asked);

        window.Open(PlayerSite.Of(PlayerKind.Spotify), Away);
        Browser browser = Assert.Single(made); // The other player went, so two never play at once.
        Assert.Equal(PlayerSite.All, browser.Opened);
        Assert.Equal([string.Empty, "Selected"], tabs.Select(AutomationProperties.GetItemStatus));

        browser.Go("https://accounts.spotify.com/en/login");
        Assert.Equal("accounts.spotify.com", window.HostText.Text);
        browser.Go("https://open.spotify.com/collection");
        Assert.Equal(string.Empty, window.HostText.Text);
        window.BackButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.ReloadButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal("back reload", browser.Asked);
        window.End();
    });

    [Fact]
    public void Broken_player_says_so_and_can_be_tried_again() => Run(() =>
    {
        List<Browser> made = [];
        bool broken = true;
        var window = new PlayerWindow(() =>
        {
            made.Add(new Browser { Broken = broken });
            return made[^1];
        }) { TakesFocus = false };
        window.Open(PlayerSite.Of(PlayerKind.Spotify), Away);
        Assert.StartsWith("Spotify could not open.", window.Message.Text);
        Assert.True(window.RetryButton.IsVisible && made[0].Disposed);

        broken = false;
        window.RetryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.False(window.RetryButton.IsVisible);
        Assert.Equal([PlayerSite.Of(PlayerKind.Spotify)], made[1].Opened);
        made[1].Show();
        made[1].Break();
        Assert.Equal("The player stopped.", window.Message.Text);
        Assert.True(window.RetryButton.IsVisible && window.MessagePanel.IsVisible && made[1].Disposed);
        window.End();
    });

    private static PlayerWindow Make(List<Browser> made) => new(() =>
    {
        made.Add(new Browser());
        return made[^1];
    }) { TakesFocus = false };

    private sealed class Browser : IPlayerBrowser
    {
        public UIElement View { get; } = new Border();

        public bool IsPlaying { get; private set; }

        public bool Broken { get; init; }

        public List<PlayerSite> Opened { get; } = [];

        public bool Resting { get; private set; }

        public bool Disposed { get; private set; }

        public string Asked { get; private set; } = string.Empty;

        public event Action? PlayingChanged;

        public event Action<Uri>? Moved;

        public event Action? Shown;

        public event Action? Failed;

        public Task OpenAsync(PlayerSite site)
        {
            Opened.Add(site);
            return Broken ? Task.FromException(new InvalidOperationException()) : Task.CompletedTask;
        }

        public void Back() => Asked = $"{Asked} back".Trim();

        public void Reload() => Asked = $"{Asked} reload".Trim();

        public void Rest(bool resting) => Resting = resting;

        public void Dispose() => Disposed = true;

        public void Show() => Shown?.Invoke();

        public void Break() => Failed?.Invoke();

        public void Go(string address) => Moved?.Invoke(new Uri(address));

        public void Play(bool playing)
        {
            IsPlaying = playing;
            PlayingChanged?.Invoke();
        }
    }
}
