using System.Globalization;
using Island.Core.Capture;
using Island.Core.Geometry;
using Island.Core.Presentation;

namespace Island.Core.Tests.Capture;

public class CaptureTests
{
    [Theory] // Expected values from the CSS colour definitions, not from this code.
    [InlineData(255, 0, 0, "#FF0000", "rgb(255, 0, 0)", "hsl(0, 100%, 50%)")]
    [InlineData(0, 128, 0, "#008000", "rgb(0, 128, 0)", "hsl(120, 100%, 25%)")]
    [InlineData(102, 51, 153, "#663399", "rgb(102, 51, 153)", "hsl(270, 50%, 40%)")]
    [InlineData(255, 0, 1, "#FF0001", "rgb(255, 0, 1)", "hsl(0, 100%, 50%)")] // Just under 360 degrees, which rounds to 0.
    [InlineData(255, 255, 255, "#FFFFFF", "rgb(255, 255, 255)", "hsl(0, 0%, 100%)")]
    [InlineData(0, 0, 0, "#000000", "rgb(0, 0, 0)", "hsl(0, 0%, 0%)")]
    public void Colors_are_written_as_style_sheets_write_them(byte r, byte g, byte b, string hex, string rgb, string hsl)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            var color = new Rgb(r, g, b);
            Assert.Equal((hex, rgb, hsl), (ColorText.Hex(color), ColorText.Rgb(color), ColorText.Hsl(color)));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Names_sort_by_time_and_count_up_in_any_culture()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA"); // Another calendar and time separator.
            var time = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(2));
            Assert.Equal("Island 2026-01-02 03.04.05.png", CaptureName.For(time, 1, "png"));
            Assert.Equal("Island 2026-01-02 03.04.05 (2).png", CaptureName.For(time, 2, "png"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData(10, 20, 30, 50)]
    [InlineData(30, 50, 10, 20)]
    [InlineData(10, 50, 30, 20)]
    public void Dragging_in_any_direction_marks_the_same_area(int x1, int y1, int x2, int y2)
    {
        var pick = new ScreenPick(100, 80);
        pick.MoveTo(x1, y1);
        pick.Start();
        pick.MoveTo(x2, y2);
        Assert.Equal(new PixelRect(10, 20, 31, 51), pick.Marked);
        Assert.Equal(pick.Marked, pick.Result);
    }

    [Fact]
    public void Click_means_the_whole_screen_and_the_pointer_cannot_leave_it()
    {
        var pick = new ScreenPick(100, 80);
        pick.MoveTo(50, 40);
        pick.Start();
        pick.MoveBy(3, -3);
        Assert.Null(pick.Marked);
        Assert.Equal(new PixelRect(0, 0, 100, 80), pick.Result);
        pick.MoveBy(1000, 1000);
        Assert.Equal((99, 79), (pick.X, pick.Y));
        Assert.Equal(new PixelRect(50, 40, 100, 80), pick.Marked);
        pick.MoveTo(-5, -5);
        Assert.Equal(new PixelRect(0, 0, 51, 41), pick.Marked);
    }

    [Fact]
    public void Undo_drops_the_area_first_and_then_ends()
    {
        var pick = new ScreenPick(100, 80);
        pick.Start();
        pick.MoveBy(20, 20);
        Assert.True(pick.Undo());
        Assert.Null(pick.Marked);
        Assert.False(pick.Undo());
    }

    [Fact]
    public void Crop_copies_the_right_pixels()
    {
        ScreenPicture picture = Numbered(5, 4);
        ScreenPicture part = picture.Crop(new PixelRect(1, 2, 4, 4));
        Assert.Equal((3, 2), (part.Width, part.Height));
        Assert.Equal(picture[1, 2], part[0, 0]);
        Assert.Equal(picture[3, 3], part[2, 1]);
        Assert.Equal(new Rgb(3, 3, 7), part[2, 1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => picture.Crop(new PixelRect(1, 2, 6, 4)));
        Assert.Throws<ArgumentOutOfRangeException>(() => picture[5, 0]);
        Assert.Throws<ArgumentException>(() => new ScreenPicture(2, 2, new byte[15]));
    }

    private static ScreenPicture Numbered(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2]) = (7, (byte)(i / width), (byte)(i % width)); // Blue, row, column.
        }

        return new ScreenPicture(width, height, pixels);
    }
}
