using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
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
        List<(Surface On, PlayerKind? Kind)> asked = [];
        desk.Windows.PlayerRequested += (surface, site) => asked.Add((surface, site.Kind));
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
        Assert.Equal(offered, feeds.Offers(reason).Music);
        desk.Play(null);
        Assert.True(feeds.Offers(reason).Music);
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
        List<PlayerKind?> asked = [];
        window.SiteRequested += site => asked.Add(site.Kind);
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

    [Theory]
    [InlineData(1920)]
    [InlineData(296)]
    public void Own_sites_are_on_the_overview_of_a_display_with_details_only(int width) => Run(() =>
    {
        using var desk = new Desk(width, styled: true, IslandShape.Attached);
        desk.Pc.Apply(true);
        List<PlayerSite> asked = [];
        desk.Windows.PlayerRequested += (surface, site) =>
        {
            Assert.Equal(desk.Details.Surface, surface);
            asked.Add(site);
        };
        desk.Expand(true);
        Assert.False(desk.Open.Home.SitesRow.IsVisible);
        desk.Sites.Apply(["https://one.example/", "https://two.example/a-long-path/that/goes/on", "https://three.example/", "https://four.example/", "https://five.example/", "https://six.example/"]);
        Settle(desk);
        Fits(desk.Details);
        Button[] buttons = [.. desk.Open.Home.SitesRow.Children.OfType<Button>()];
        Assert.Equal("Open two.example/a-long-path/that/goes/on", AutomationProperties.GetName(buttons[1]));
        Assert.All(buttons, b => Assert.True(b.ActualWidth >= 32 && b.ActualHeight >= 32, $"{b.ActualWidth} x {b.ActualHeight}"));
        Array.ForEach(buttons, Click);
        Assert.Equal(desk.Sites.Sites, asked);
        Assert.False(desk.Closed.Home.SitesRow.IsVisible);
        Assert.Empty(desk.Closed.Home.SitesRow.Children);

        desk.Windows.Refresh();
        Assert.Same(buttons[0], desk.Open.Home.SitesRow.Children[0]); // Keeps the keyboard's place.
        Click(desk.Open.TasksButton);
        Assert.Empty(desk.Open.Home.SitesRow.Children);
    });

    [Fact]
    public void Site_that_was_removed_ends_and_the_others_stay() => Run(() =>
    {
        PlayerSite one = PlayerSite.TryOwn("one.example")!, two = PlayerSite.TryOwn("two.example")!;
        List<Browser> made = [];
        PlayerWindow window = Make(made);
        window.Offer([one, two]);
        Assert.Equal(("Island websites", "Close"), (window.Title, AutomationProperties.GetName(window.CloseButton)));
        window.Open(two, Away);
        window.Offer([two]);
        Assert.False(made[0].Disposed);
        Assert.Equal("Selected", AutomationProperties.GetItemStatus(Assert.Single(window.Sites.Children.OfType<Button>())));
        window.Offer([one]);
        Assert.True(made[0].Disposed);
        Assert.False(window.IsVisible || window.IsWaitingToRelease);
        window.End();
    });

    [Fact]
    public void Door_opens_only_where_there_is_room_and_closes_when_the_display_changes() => Run(() =>
    {
        List<Browser> made = [];
        PlayerWindow? window = null;
        PixelRect? room = null;
        var door = new WebDoor(() => window = Make(made), (_, _) => room);
        var area = new PixelRect(0, 0, 1000, 800);
        var screen = new Surface(new SurfaceId(Guid.NewGuid()), null, area, area, 96, true, false, false, new DisplayIdentity("f", "m"));
        PlayerSite music = PlayerSite.Of(PlayerKind.YouTubeMusic);
        door.Open(screen, music);
        Assert.Null(window);

        room = Away;
        door.Open(screen, music);
        door.Check(new Topology(1, [screen]));
        Assert.True(window!.IsVisible);
        door.Check(new Topology(2, [screen with { IsClone = true }]));
        Assert.False(window.IsVisible);
        Assert.True(window.IsLoadedInMemory);
        door.End();
        Assert.True(made[0].Disposed);
    });

    [Fact]
    public void Ad_blocker_reaches_an_open_player_only() => Run(() =>
    {
        List<Browser> made = [];
        PlayerWindow window = Make(made);
        window.Refit();
        Assert.Empty(made);
        window.Open(PlayerSite.Of(PlayerKind.YouTubeMusic), Away);
        window.Refit();
        Assert.Equal("refit", made[0].Asked);
        window.End();
    });

    [Fact]
    public void Settings_switch_the_ad_blocker_and_the_turns() => Run(() =>
    {
        string folder = Directory.CreateTempSubdirectory("IslandTests-").FullName;
        try
        {
            using var service = new SettingsService(new SettingsStore(folder), Dispatcher.CurrentDispatcher);
            var window = new SettingsWindow(service);
            window.Update(new Topology(1, []), null);
            Assert.Equal((false, true), (window.BlockAdsBox.IsChecked, window.TurnsBox.IsChecked));
            window.BlockAdsBox.IsChecked = true;
            window.TurnsBox.IsChecked = false;
            Assert.Equal((true, false), (service.Current.BlockAds, service.Current.TakeTurns));
            window.ShowBlocker("Getting it");
            Assert.Equal((Visibility.Visible, "Getting it"), (window.BlockerNote.Visibility, window.BlockerNote.Text));
            window.ShowBlocker(string.Empty);
            Assert.Equal(Visibility.Collapsed, window.BlockerNote.Visibility);
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public void Settings_add_and_remove_own_sites() => Run(() =>
    {
        string folder = Directory.CreateTempSubdirectory("IslandTests-").FullName;
        try
        {
            using var service = new SettingsService(new SettingsStore(folder), Dispatcher.CurrentDispatcher);
            var window = new SettingsWindow(service);
            service.Changed += () => window.Update(new Topology(1, []), null);
            Add("not a site");
            Assert.StartsWith("Enter an address", window.SiteNote.Text);
            Add("example.com");
            Assert.Equal(string.Empty, window.SiteBox.Text);
            Add("https://example.com/");
            Assert.Equal("That website is already there.", window.SiteNote.Text);
            foreach (string site in (string[])["a.example", "b.example", "c.example", "d.example", "e.example"])
            {
                Add(site);
            }

            Assert.Equal((6, false), (service.Current.Sites.Count, window.AddSite.IsEnabled));
            window.SiteList.Children[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("https://a.example/", service.Current.Sites[0]);
            Assert.True(window.AddSite.IsEnabled);
            window.Close();

            void Add(string text)
            {
                window.SiteBox.Text = text;
                window.AddSite.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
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

        public Task RefitAsync()
        {
            Asked = $"{Asked} refit".Trim();
            return Task.CompletedTask;
        }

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
