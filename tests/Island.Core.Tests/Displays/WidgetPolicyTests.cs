using System.Text;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;

namespace Island.Core.Tests.Displays;

public class WidgetPolicyTests
{
    private static readonly PixelRect Work = new(-1920, 40, 0, 1080);

    [Theory]
    [InlineData(WidgetCorner.TopLeft, 96, -1896, 64)]
    [InlineData(WidgetCorner.TopRight, 96, -424, 64)]
    [InlineData(WidgetCorner.BottomLeft, 96, -1896, 756)]
    [InlineData(WidgetCorner.BottomRight, 96, -424, 756)]
    [InlineData(WidgetCorner.BottomRight, 144, -636, 594)]
    public void Widget_keeps_its_margin_in_every_corner(WidgetCorner corner, int dpi, int left, int top)
    {
        PixelRect place = WidgetPolicy.Place(Work, dpi, corner, new Dip(300))!.Value;
        Assert.Equal((left, top), (place.Left, place.Top));
        Assert.Equal((400 * dpi / 96, 300 * dpi / 96), (place.Width, place.Height));
    }

    [Fact]
    public void Display_without_room_gets_none()
    {
        Assert.Null(WidgetPolicy.Place(Work, 96, WidgetCorner.None, new Dip(300)));
        Assert.Null(WidgetPolicy.Place(new PixelRect(0, 0, 447, 1000), 96, WidgetCorner.TopLeft, new Dip(300)));
        Assert.Null(WidgetPolicy.Place(new PixelRect(0, 0, 1000, 347), 96, WidgetCorner.TopLeft, new Dip(300)));
        Assert.NotNull(WidgetPolicy.Place(new PixelRect(0, 0, 448, 348), 96, WidgetCorner.TopLeft, new Dip(300)));
    }

    [Fact]
    public void Only_a_window_over_all_of_it_covers_it()
    {
        var widget = new PixelRect(100, 100, 500, 400);
        Assert.False(WidgetPolicy.IsCovered(widget, []));
        Assert.False(WidgetPolicy.IsCovered(widget, [new(new PixelRect(0, 0, 499, 500), false), new(new PixelRect(300, 0, 900, 900), false)]));
        Assert.True(WidgetPolicy.IsCovered(widget, [new(new PixelRect(900, 0, 990, 90), false), new(widget, false)]));
    }

    [Fact]
    public void Setting_is_off_by_default_and_written_only_when_used()
    {
        Assert.DoesNotContain("desktopWidget", Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        byte[] file = SettingsJson.Write(IslandSettings.Default with { DesktopWidget = WidgetCorner.BottomRight });
        Assert.Contains("\"bottomRight\"", Encoding.UTF8.GetString(file));
        Assert.Equal(WidgetCorner.BottomRight, SettingsJson.Read(file).Settings!.DesktopWidget);
        Assert.Equal(SettingsReadStatus.Invalid, SettingsJson.Read("""{"schemaVersion":1,"desktopWidget":"middle"}"""u8.ToArray()).Status);
    }
}
