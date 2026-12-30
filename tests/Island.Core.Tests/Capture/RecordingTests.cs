using Island.Core.Capture;
using Island.Core.Displays;

namespace Island.Core.Tests.Capture;

public class RecordingTests
{
    [Theory]
    [InlineData(0, "Recording 0:00")]
    [InlineData(75, "Recording 1:15")]
    [InlineData(3599, "Recording 59:59")]
    [InlineData(3661, "Recording 1:01:01")]
    public void Elapsed_time_reads_like_a_clock(int seconds, string text) => Assert.Equal(
        text, new RecordingStatus(RecordingState.Recording, new SurfaceId(Guid.NewGuid()), TimeSpan.FromSeconds(seconds)).Text);

    [Fact]
    public void Every_state_but_idle_says_something()
    {
        Assert.False(RecordingStatus.None.IsActive);
        Assert.Empty(RecordingStatus.None.Text);
        Assert.All(
            new[] { RecordingState.Starting, RecordingState.Recording, RecordingState.Saving },
            s => Assert.True(new RecordingStatus(s, null, default) is { IsActive: true, Text.Length: > 0 }));
    }

    [Fact]
    public void Video_has_even_sides_and_a_bitrate_that_fits_the_display()
    {
        Assert.Equal((1366, 766), RecordingRules.Size(1367, 767));
        Assert.Equal(8_294_400u, RecordingRules.Bitrate(1920, 1080));
        Assert.Equal(2_000_000u, RecordingRules.Bitrate(320, 240));
        Assert.Equal(40_000_000u, RecordingRules.Bitrate(7680, 4320));
    }
}
