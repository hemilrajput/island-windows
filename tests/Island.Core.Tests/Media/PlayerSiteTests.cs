using Island.Core.Geometry;
using Island.Core.Media;
using Island.Core.Settings;

namespace Island.Core.Tests.Media;

public class PlayerSiteTests
{
    [Theory]
    [InlineData("https://music.youtube.com/watch?v=abc", true)]
    [InlineData("https://accounts.google.com/signin", true)]
    [InlineData("https://sign-in.example.org/", true)] // A company's own sign-in page.
    [InlineData("http://music.youtube.com/", false)]
    [InlineData("https://music.youtube.com:8443/", false)]
    [InlineData("https://open.spotify.com@example.org/", false)]
    [InlineData("file:///C:/secret.txt", false)]
    [InlineData("spotify:track:1", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("data:text/html,hello", false)]
    public void Only_encrypted_websites_open_in_the_window(string address, bool allowed) =>
        Assert.Equal(allowed, PlayerSite.MayOpen(new Uri(address)));

    [Fact]
    public void No_address_never_opens() => Assert.False(PlayerSite.MayOpen(null));

    [Theory]
    [InlineData(PlayerKind.Spotify, "https://open.spotify.com/track/1", null)]
    [InlineData(PlayerKind.Spotify, "https://accounts.spotify.com/en/login", "accounts.spotify.com")]
    [InlineData(PlayerKind.YouTubeMusic, "https://accounts.google.com/signin", "accounts.google.com")]
    [InlineData(PlayerKind.YouTubeMusic, "https://open.spotify.com/", "open.spotify.com")]
    [InlineData(PlayerKind.Spotify, "https://open.spotify.com.example.org/", "open.spotify.com.example.org")]
    [InlineData(PlayerKind.Spotify, "https://open.sp\u043Etify.com/", "open.xn--sptify-xqf.com")] // A Cyrillic letter.
    public void Window_says_where_it_is_away_from_the_player(PlayerKind kind, string address, string? expected)
    {
        PlayerSite site = PlayerSite.Of(kind);
        Assert.Equal(expected, site.Elsewhere(new Uri(address)));
        Assert.Equal(expected is null, site.Owns(new Uri(address)));
    }

    [Fact]
    public void Every_player_has_a_site_that_may_open() =>
        Assert.All(Enum.GetValues<PlayerKind>(), kind => Assert.True(PlayerSite.MayOpen(PlayerSite.Of(kind).Home)));

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    public void Window_opens_under_the_island_inside_the_work_area(int dpi)
    {
        var work = new PixelRect(-1920, 0, 0, 1040);
        foreach (PanelAnchor anchor in Enum.GetValues<PanelAnchor>())
        {
            foreach (bool attached in (bool[])[false, true])
            {
                PanelSpec compact = PanelSpec.Compact with { Anchor = anchor, Attached = attached };
                var display = new EffectiveDisplay(true, compact, PrivacyReason.None, FullscreenMode.Hide);
                PixelRect island = PlacementPolicy.CalculateBounds(work, dpi, compact)!.Value;
                foreach (PlayerSite site in PlayerSite.All.Append(PlayerSite.TryOwn("example.com")!))
                {
                    PixelRect window = display.Beside(work, dpi, site.Width, site.Height)!.Value;
                    Assert.True(window.Left >= work.Left && window.Right <= work.Right && window.Top >= work.Top && window.Bottom <= work.Bottom);
                    Assert.True(
                        window.Top >= island.Bottom || window.Left >= island.Right || window.Right <= island.Left,
                        $"{site.Name} covers the island at {anchor}, {dpi}.");
                    Assert.True(window.Width <= site.Width.ToPixels(dpi) && window.Height <= site.Height.ToPixels(dpi));
                }
            }
        }
    }

    [Fact]
    public void Low_display_gets_a_shorter_window_and_a_tiny_one_none()
    {
        var display = new EffectiveDisplay(true, PanelSpec.Compact, PrivacyReason.None, FullscreenMode.Hide);
        Assert.Equal(new PixelRect(400, 52, 880, 592), display.Beside(new PixelRect(0, 0, 1280, 600), 96, new Dip(480), new Dip(640)));
        Assert.Null(display.Beside(new PixelRect(0, 0, 80, 40), 96, new Dip(480), new Dip(640)));
    }

    [Theory]
    [InlineData("example.com", "example.com", "https://example.com/")]
    [InlineData("  www.Example.com/Notes/?key=secret#top ", "example.com/Notes", "https://www.example.com/Notes/?key=secret#top")]
    [InlineData("https://example.com:443", "example.com", "https://example.com/")]
    [InlineData("ex\u0430mple.com", "xn--exmple-4nf.com", "https://xn--exmple-4nf.com/")] // A Cyrillic letter.
    public void Typed_address_becomes_a_site_with_a_plain_name(string typed, string name, string address)
    {
        PlayerSite site = PlayerSite.TryOwn(typed)!;
        Assert.Equal((null, name, address), (site.Kind, site.Name, site.Home.AbsoluteUri));
        Assert.Null(site.Elsewhere(new Uri(site.Home, "/another")));
        Assert.Null(site.Elsewhere(new Uri("https://www." + site.Home.IdnHost.Replace("www.", "") + "/")));
        Assert.Equal("login.example.org", site.Elsewhere(new Uri("https://login.example.org/")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("notes")]
    [InlineData("two words.com")]
    [InlineData("http://example.com")]
    [InlineData("file:///c:/windows")]
    [InlineData("javascript:alert(1)")]
    [InlineData("https://user:pass@example.com")]
    [InlineData("example.com:8443")]
    [InlineData("192.168.0.1")]
    [InlineData("https://[::1]/")]
    [InlineData("example.com\nx")]
    public void Address_that_would_not_be_safe_is_refused(string? typed) => Assert.Null(PlayerSite.TryOwn(typed));

    [Theory]
    [InlineData("mail.example.com", "mail")]
    [InlineData("www.example.co.uk/a", "example")]
    [InlineData("app.example.com", "example")]
    [InlineData("app.com", "app")]
    [InlineData("my.com", "my")]
    public void Small_button_has_one_word(string typed, string expected) => Assert.Equal(expected, PlayerSite.TryOwn(typed)!.Short);

    [Fact]
    public void Long_addresses_have_a_limit_and_a_short_name()
    {
        Assert.Equal(60, PlayerSite.TryOwn($"example.com/{new string('a', 500)}")!.Name.Length);
        Assert.Null(PlayerSite.TryOwn($"example.com/{new string('a', 2_000)}"));
    }

    [Fact]
    public void Own_sites_survive_the_file_and_bad_ones_are_refused()
    {
        Assert.DoesNotContain("sites", System.Text.Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        string[] sites = ["https://example.com/", "https://example.org/a?b#c"];
        Assert.Equal(sites, SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { Sites = sites })).Settings!.Sites);
        foreach (string bad in (string[])["\"a.com\"", "[1]", "[\"http://a.com\"]", "[\"a.com\",\"https://a.com/\"]", "[\"a.com\",\"b.com\",\"c.com\",\"d.com\",\"e.com\",\"f.com\",\"g.com\"]"])
        {
            Assert.Equal(SettingsReadStatus.Invalid, SettingsJson.Read(System.Text.Encoding.UTF8.GetBytes($$"""{"schemaVersion":1,"sites":{{bad}}}""")).Status);
        }
    }

    [Fact]
    public void Player_is_off_by_default_and_written_only_when_used()
    {
        Assert.False(IslandSettings.Default.MusicPlayer);
        Assert.DoesNotContain("musicPlayer", System.Text.Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        Assert.True(SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { MusicPlayer = true })).Settings!.MusicPlayer);
        Assert.DoesNotContain("songsEverywhere", System.Text.Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        Assert.True(SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { SongsEverywhere = true })).Settings!.SongsEverywhere);
    }
}
