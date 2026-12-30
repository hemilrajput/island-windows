using System.Text;
using Island.Core.Media;
using Island.Core.Settings;

namespace Island.Core.Tests.Media;

public class BlockerReleaseTests
{
    private const string Good = """
        {"tag_name":"2026.1228.1533","assets":[
          {"name":"uBOLite_2026.1228.1533.chromium.zip","size":1,"digest":"sha256:00","browser_download_url":"https://github.com/x"},
          {"name":"uBOLite_2026.1228.1533.edge.zip","size":9404484,
           "digest":"sha256:969748b7199b13b7a43cc693fccf38b585e4335fa04cd02c13b48fdeadafdba9",
           "browser_download_url":"https://github.com/uBlockOrigin/uBOL-home/releases/download/2026.1228.1533/uBOLite_2026.1228.1533.edge.zip"}]}
        """;

    [Fact]
    public void Release_is_read_with_its_fingerprint()
    {
        BlockerRelease release = Read(Good)!;
        Assert.Equal(("2026.1228.1533", 9404484), (release.Version, release.Bytes));
        Assert.StartsWith("969748B7", release.Sha256);
        Assert.Equal("github.com", release.Package.Host);
    }

    [Theory]
    [InlineData("\"2026.1228.1533\",\"assets\"", "\"..\\\\2026\",\"assets\"")] // The version names a folder.
    [InlineData("https://github.com/uBlockOrigin/", "https://github.com/someone/")]
    [InlineData("https://github.com/uBlockOrigin/", "http://github.com/uBlockOrigin/")]
    [InlineData("sha256:96", "sha256:")]
    [InlineData("sha256:96", "md5:96")]
    [InlineData("9404484", "940448400")]
    [InlineData("9404484", "0")]
    [InlineData("9404484", "\"many\"")]
    [InlineData("edge.zip\",\"size", "other.zip\",\"size")]
    [InlineData("\"assets\"", "\"others\"")]
    [InlineData("{\"tag_name\"", "[{\"tag_name\"")]
    public void Anything_unexpected_is_refused(string from, string to)
    {
        Assert.Contains(from, Good);
        Assert.Null(Read(Good.Replace(from, to)));
    }

    [Theory]
    [InlineData("2026.1228.1533", true)]
    [InlineData("2026.1.0", true)]
    [InlineData("2026.1228", false)]
    [InlineData("2026.1228.1533\n", false)]
    [InlineData("2026.1228.1533/..", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Version_is_three_numbers(string? text, bool expected) => Assert.Equal(expected, BlockerRelease.IsVersion(text));

    [Fact]
    public void Blocker_is_off_until_asked_for_and_rests_on_spotify()
    {
        Assert.False(IslandSettings.Default.BlockAds);
        Assert.DoesNotContain("blockAds", Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        Assert.True(SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { BlockAds = true })).Settings!.BlockAds);
        Assert.True(PlayerSite.Of(PlayerKind.YouTubeMusic).MayBlockAds);
        Assert.False(PlayerSite.Of(PlayerKind.Spotify).MayBlockAds);
        Assert.False(PlayerSite.TryOwn("open.spotify.com")!.MayBlockAds);
        Assert.True(PlayerSite.TryOwn("example.com")!.MayBlockAds);
    }

    private static BlockerRelease? Read(string json) => BlockerRelease.Read(Encoding.UTF8.GetBytes(json));
}
