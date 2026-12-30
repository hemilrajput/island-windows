using System.Net;
using System.Net.Http;
using Island.Core.Geometry;
using Island.Core.Media;
using Island.Core.Settings;
using Island.Desktop;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

/// <summary>A made-up service answers. Nothing leaves the PC.</summary>
[Collection("Windows")]
public class LyricsTests
{
    [Theory]
    [InlineData(1920)]
    [InlineData(360)]
    public void Lines_follow_the_song_only_where_its_name_may_show(int width) => Run(() =>
    {
        var service = new Service();
        using var lyrics = new LyricsHub(TimeProvider.System, service);
        using var desk = new Desk(width, styled: true, IslandShape.Attached, lyrics);
        lyrics.Changed += desk.Windows.Refresh;
        lyrics.Apply(true);
        desk.Media.OfferPlayers(true);
        desk.Play(null); // At 0:30 of 3:20.
        Assert.Empty(service.Asked); // Nobody is looking.
        Assert.True(desk.Counts.TrySetExpanded(true));
        Click(desk.Closed.MusicButton);
        Assert.Empty(service.Asked); // This display must not name the song.

        Assert.True(desk.Details.TrySetExpanded(true));
        Click(desk.Open.MusicButton);
        RecordingTests.WaitFor(() => lyrics.Work.IsCompleted && desk.Open.Media.LyricsPart.IsVisible);
        Settle(desk);
        Fits(desk.Details);
        Fits(desk.Counts);
        Assert.Equal("https://lrclib.net/api/get?track_name=secret-song&artist_name=secret-artist&duration=200", Assert.Single(service.Asked));
        Assert.Equal(("one", "♪", "three"), Lines(desk.Open));
        Assert.True(desk.Open.Media.FollowsLines);
        Assert.False(desk.Closed.Media.LyricsPart.IsVisible);
        Assert.Equal(("", "", ""), Lines(desk.Closed));

        Seek(desk, 100, playing: false);
        Assert.Equal(("three", "four", ""), Lines(desk.Open));
        Assert.False(desk.Open.Media.FollowsLines); // Paused, so nothing will change.
        Seek(desk, 1, playing: true);
        Assert.Equal(("", "♪", "one"), Lines(desk.Open)); // Before the first line.
        Assert.Single(service.Asked); // Known by now.

        Click(desk.Open.TasksButton);
        Assert.Equal(("", "", ""), Lines(desk.Open)); // Nothing personal stays in a page that is not open.
        Click(desk.Open.MusicButton);
        lyrics.Apply(false);
        Assert.False(desk.Open.Media.LyricsPart.IsVisible);
    });

    [Fact]
    public void Service_is_asked_once_and_again_only_after_a_failure() => Run(() =>
    {
        var service = new Service { Status = HttpStatusCode.NotFound };
        var clock = new ManualClock();
        using var lyrics = new LyricsHub(clock, service);
        int changes = 0;
        lyrics.Changed += () => changes++;
        NowPlaying song = Song("one");
        Assert.Null(lyrics.For(song)); // Off.
        lyrics.Apply(true);
        Ask(song);
        Ask(song);
        Assert.Single(service.Asked); // Not found is an answer.

        service.Status = HttpStatusCode.ServiceUnavailable;
        Ask(Song("two"));
        Ask(Song("two"));
        Assert.Equal(2, service.Asked.Count);
        service.Status = HttpStatusCode.OK;
        clock.Now += TimeSpan.FromMinutes(2);
        Ask(Song("two"));
        Assert.Equal((3, 2), (service.Asked.Count, changes)); // Switched on, and found.
        Assert.Equal(4, lyrics.For(Song("two"))!.Lines.Count);

        service.Body = "not json";
        Ask(Song("three"));
        service.Status = HttpStatusCode.Redirect;
        Ask(Song("four"));
        Assert.Null(lyrics.For(Song("four")));
        Assert.Equal(5, service.Asked.Count);

        void Ask(NowPlaying what)
        {
            _ = lyrics.For(what);
            RecordingTests.WaitFor(() => lyrics.Work.IsCompleted);
        }
    });

    private static (string, string, string) Lines(IslandWindow window) =>
        (window.Media.LineBefore.Text, window.Media.LineNow.Text, window.Media.LineAfter.Text);

    private static void Seek(Desk desk, int second, bool playing) =>
        desk.Media.Publish(desk.Media.Current! with { Position = TimeSpan.FromSeconds(second), Playing = playing, At = desk.Media.Now }, null);

    private static NowPlaying Song(string title) =>
        new(title, "artist", true, true, true, true, true, TimeSpan.Zero, TimeSpan.FromSeconds(200), DateTimeOffset.UnixEpoch);

    private sealed class Service : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public string Body { get; set; } = """{"id":1,"syncedLyrics":"[00:10.00]one\n[00:25.00]\n[00:60.00]three\n[01:30.00]four"}""";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Empty(request.Headers); // Nothing that says who asks.
            Asked.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Body) });
        }
    }
}
