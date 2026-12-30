using System.Runtime.InteropServices;
using System.Windows.Interop;
using Island.Core.Geometry;
using Island.Windows.Windowing;

namespace Island.Windows.Tests;

public partial class ShapeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Clicks_pass_through_round_corners_only(bool squareTop)
    {
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(() => Check(squareTop)));
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    private static void Check(bool squareTop)
    {
        using var window = new HwndSource(new HwndSourceParameters("shape", 200, 100) { WindowStyle = 0 }); // Never shown.
        OverlayWindow.ClipToRoundedShape(window.Handle, new PixelRect(20, 0, 180, 80), 18, squareTop);
        nint region = CreateRectRgn(0, 0, 0, 0);
        try
        {
            Assert.NotEqual(0, GetWindowRgn(window.Handle, region));
            Assert.Equal(squareTop, PtInRegion(region, 21, 1));
            Assert.Equal(squareTop, PtInRegion(region, 178, 1));
            Assert.All(new[] { (21, 78), (178, 78), (19, 40), (181, 40) }, p => Assert.False(PtInRegion(region, p.Item1, p.Item2)));
            Assert.All(new[] { (100, 1), (100, 78), (21, 40), (178, 40) }, p => Assert.True(PtInRegion(region, p.Item1, p.Item2)));
        }
        finally
        {
            _ = DeleteObject(region);
        }
    }

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateRectRgn(int left, int top, int right, int bottom);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowRgn(nint window, nint region);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PtInRegion(nint region, int x, int y);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint handle);
}
