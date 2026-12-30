using Island.Core.Displays;
using Island.Core.Geometry;
using static Island.Core.Tests.Displays.FakeDisplayFeed;

namespace Island.Core.Tests.Displays;

public class DesktopPolicyTests
{
    private static readonly Surface[] Screens = [Laptop, Left];

    [Fact]
    public void Borderless_window_occupies_only_its_display()
    {
        Assert.Equal([Left.Id], Occupied(Window(Left.Bounds)));
        PixelRect b = Left.Bounds;
        Assert.Equal([Left.Id], Occupied(Window(new(b.Left + 2, b.Top + 2, b.Right - 2, b.Bottom - 2))));
        Assert.Empty(Occupied(Window(new(b.Left + 3, b.Top, b.Right, b.Bottom))));
    }

    [Fact]
    public void Maximized_windows_are_not_fullscreen_even_without_a_taskbar()
    {
        Assert.Empty(Occupied(Window(Left.Work)));
        Assert.Empty(Occupied(new DesktopWindow(Left.Bounds, OrdinaryMaximized: true)));
    }

    [Fact]
    public void Spanning_window_occupies_both() =>
        Assert.Equal(2, Occupied(Window(new(-2560, 0, 1920, 1440))).Count);

    [Fact]
    public void Z_order_decides_between_overlapping_windows()
    {
        DesktopWindow game = Window(Left.Bounds), editor = Window(Left.Work), note = Window(new(-500, 100, -100, 400));
        Assert.Empty(Occupied(editor, game));
        Assert.Equal([Left.Id], Occupied(note, game, editor));
    }

    [Fact]
    public void Task_window_prefers_foreground_then_pointer_then_primary_then_position()
    {
        Surface[] all = [Portrait, Laptop, Left];
        Assert.Equal(Portrait, ScreenChooser.ForegroundFirst(all, Portrait.Id, Left.Id));
        Assert.Equal(Left, ScreenChooser.ForegroundFirst(all, null, Left.Id));
        Assert.Equal(Laptop, ScreenChooser.ForegroundFirst(all, null, null));
        Assert.Equal(Left, ScreenChooser.ForegroundFirst([Portrait, Left], Laptop.Id, null));
        Assert.Null(ScreenChooser.ForegroundFirst([], null, null));
    }

    [Fact]
    public void Diagram_handles_negative_origins_and_keeps_aspect_ratio()
    {
        IReadOnlyList<DiagramRect> diagram = Arrangement.Fit([Laptop, Left], 448, 200);
        Assert.Equal(0, diagram[1].X, 6);
        Assert.Equal(256, diagram[1].Width, 6);
        Assert.Equal(144, diagram[1].Height, 6);
        Assert.Equal(256, diagram[0].X, 6);
        Assert.Equal(28, diagram[0].Y, 6);
        Assert.Empty(Arrangement.Fit([], 100, 100));
    }

    private static DesktopWindow Window(PixelRect frame) => new(frame, false);

    private static IReadOnlySet<SurfaceId> Occupied(params DesktopWindow[] windows) =>
        FullscreenPolicy.FindOccupied(windows, Screens);
}
