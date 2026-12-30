using Island.Windows.Displays;

namespace Island.Windows.Tests;

public class WallpaperTests
{
    /// <summary>Read only. A PC with a plain colour, or a build server, has no pictures.</summary>
    [Fact]
    public async Task Pictures_belong_to_connected_displays()
    {
        WallpaperLayout? layout = await Task.Run(DesktopWallpaper.Read);
        if (layout is not null)
        {
            Assert.All(layout.Pictures, p => Assert.True(p.Screen.IsValid && p.Path.Length > 0));
            Assert.InRange(layout.BackgroundRgb, 0, 0xFFFFFF);
        }
    }
}
