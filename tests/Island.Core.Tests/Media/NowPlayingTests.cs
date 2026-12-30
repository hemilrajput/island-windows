using Island.Core.Media;

namespace Island.Core.Tests.Media;

public class NowPlayingTests
{
    private static readonly DateTimeOffset T = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(true, 5, 15)]
    [InlineData(false, 5, 10)] // Paused.
    [InlineData(true, 500, 60)] // Never past the end.
    [InlineData(true, -5, 10)] // The clock moved back.
    public void Position_moves_only_while_playing(bool playing, int seconds, int expected)
    {
        var media = new NowPlaying(
            "t", "a", playing, true, true, true, true, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(60), T);
        Assert.Equal(expected, media.PositionAt(T.AddSeconds(seconds)).TotalSeconds);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("  Song\r\nTwo ", "Song  Two")]
    [InlineData("a\u202Eb\u200B", "ab")]
    [InlineData("Tamil தமிழ் 🎵", "Tamil தமிழ் 🎵")]
    public void Text_is_one_plain_line(string? text, string expected) => Assert.Equal(expected, NowPlaying.Clean(text));

    [Fact]
    public void Long_text_is_cut_without_splitting_a_character()
    {
        string clean = NowPlaying.Clean("x" + string.Concat(Enumerable.Repeat("🎵", 300)));
        Assert.Equal(199, clean.Length);
        Assert.False(char.IsHighSurrogate(clean[^1]));
    }

    [Fact]
    public void Clock_shows_hours_only_when_needed()
    {
        Assert.Equal("3:05", NowPlaying.Clock(TimeSpan.FromSeconds(185)));
        Assert.Equal("1:00:01", NowPlaying.Clock(TimeSpan.FromSeconds(3601)));
    }
}
