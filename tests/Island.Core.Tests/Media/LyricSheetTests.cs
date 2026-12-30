using Island.Core.Media;
using Island.Core.Settings;

namespace Island.Core.Tests.Media;

public class LyricSheetTests
{
    [Fact]
    public void Reads_lines_with_their_times_in_order()
    {
        LyricSheet sheet = LyricSheet.Parse("[ti:Made up]\r\n[00:12.50]first \r\n[01:02]third\n[00:20.123] <00:20.12>sec<00:21.00>ond\n[00:30.00]\nno time\n[00:40,5][02:00.00]again")!;
        Assert.Equal(
            [(12.5, "first"), (20.123, "second"), (30, ""), (40.5, "again"), (62, "third"), (120, "again")],
            sheet.Lines.Select(l => (l.At.TotalSeconds, l.Text)));
        Assert.Equal([-1, 0, 0, 1, 5], new[] { 0, 12.5, 20, 25, 500 }.Select(s => sheet.IndexAt(TimeSpan.FromSeconds(s))));
        Assert.Equal(TimeSpan.FromSeconds(12.5), sheet.UntilNext(TimeSpan.Zero));
        Assert.Equal(TimeSpan.FromSeconds(5), sheet.UntilNext(TimeSpan.FromSeconds(25)));
        Assert.Null(sheet.UntilNext(TimeSpan.FromSeconds(120)));
    }

    [Fact]
    public void Offset_moves_every_line_and_never_before_the_start()
    {
        LyricSheet sheet = LyricSheet.Parse("[offset:+1500]\n[00:01.00]a\n[00:10.00]b")!;
        Assert.Equal([0, 8.5], sheet.Lines.Select(l => l.At.TotalSeconds));
        Assert.Equal(10.25, LyricSheet.Parse("[offset:-250]\n[00:10.00]b")!.Lines[0].At.TotalSeconds);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("just words\nwithout times")]
    [InlineData("[ar:Someone]\n[length: 03:20]")]
    [InlineData("[99999:00.00]too long")]
    public void Text_without_times_gives_nothing(string? text) => Assert.Null(LyricSheet.Parse(text));

    [Fact]
    public void Hostile_text_stays_small_and_clean()
    {
        LyricSheet sheet = LyricSheet.Parse($"[00:01.00]{new string('x', 5000)}\u202Eevil\u0007\n" + string.Concat(Enumerable.Repeat("[00:02.00][00:03.00]y\n", 5000)))!;
        Assert.True(sheet.Lines.Count <= LyricSheet.MaximumLines);
        Assert.True(sheet.Lines[0].Text.Length <= NowPlaying.MaximumText);
        Assert.DoesNotContain(sheet.Lines, l => l.Text.Any(c => char.IsControl(c) || c == '\u202E'));
    }

    [Theory]
    [InlineData("Song (Official Video)", "Singer - Topic", 200, "?track_name=Song&artist_name=Singer&duration=200")]
    [InlineData("Song [Official Audio] (Live)", "A & B", 200, "?track_name=Song%20%28Live%29&artist_name=A%20%26%20B&duration=200")]
    [InlineData("Song (Remix)", "Singer", 0, "?track_name=Song%20%28Remix%29&artist_name=Singer")]
    [InlineData("Song", "", 200, null)]
    [InlineData("(Official Video)", "Singer", 200, null)]
    [InlineData("Buy this", "Shop", 20, null)] // An advertisement.
    public void Asks_only_for_the_name_the_artist_and_the_length(string title, string artist, int seconds, string? expected)
    {
        var song = new NowPlaying(title, artist, true, true, true, true, true, TimeSpan.Zero, TimeSpan.FromSeconds(seconds), DateTimeOffset.UnixEpoch);
        Assert.Equal(expected, LyricsQuery.For(song)?.ToQueryString());
    }

    [Fact]
    public void Lyrics_are_off_by_default_and_written_only_when_used()
    {
        Assert.False(IslandSettings.Default.Lyrics);
        Assert.DoesNotContain("lyrics", System.Text.Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        Assert.True(SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { Lyrics = true })).Settings!.Lyrics);
    }
}
