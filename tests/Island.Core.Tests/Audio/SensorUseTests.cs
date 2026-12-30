using Island.Core.Audio;

namespace Island.Core.Tests.Audio;

public class SensorUseTests
{
    [Theory]
    [InlineData(null, null, "", "")]
    [InlineData("calls", null, "Microphone in use", "Microphone in use by calls")]
    [InlineData(null, "calls", "Camera in use", "Camera in use by calls")]
    [InlineData("calls", "calls", "Microphone and camera in use", "Microphone and camera in use by calls")]
    [InlineData("calls", "photos", "Microphone and camera in use", "Microphone and camera in use")]
    [InlineData("", null, "Microphone in use", "Microphone in use")] // An app Windows gave no name for.
    public void Only_details_name_the_app(string? microphone, string? camera, string generic, string details)
    {
        var use = new SensorUse(microphone, camera);
        Assert.Equal(generic, use.Describe(false));
        Assert.Equal(details, use.Describe(true));
        Assert.Equal(generic.Length > 0, use.IsActive);
    }

    [Theory]
    [InlineData("C:#Program Files#Example#calls.exe", false, "calls")]
    [InlineData("Example.VideoCalls_8wekyb3d8bbwe", true, "VideoCalls")]
    [InlineData("", false, "")]
    public void App_name_never_includes_a_folder(string key, bool packaged, string expected) =>
        Assert.Equal(expected, SensorUse.AppName(key, packaged));

    [Fact]
    public void Several_apps_are_counted()
    {
        Assert.Null(SensorUse.Summarise([]));
        Assert.Equal("calls", SensorUse.Summarise(["calls", "Calls"]));
        Assert.Equal("2 apps", SensorUse.Summarise(["calls", "music"]));
    }
}
