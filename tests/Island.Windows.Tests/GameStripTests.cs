using System.Runtime.InteropServices;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Pc;
using Island.Core.Settings;
using Island.Desktop;
using Island.Windows.Windowing;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

[Collection("Windows")]
public partial class GameStripTests
{
    [Fact]
    public void It_shows_and_measures_only_over_a_full_screen_app() => Run(() =>
    {
        using var desk = new Desk();
        (Topology topology, IslandSettings settings) = Set(desk);
        Assert.Empty(desk.Windows.Strips.Windows);
        Assert.False(desk.Pc.IsSampling);

        desk.Windows.SetOccupied(new HashSet<SurfaceId> { desk.Counts.SurfaceId });
        GameStripWindow strip = Assert.Single(desk.Windows.Strips.Windows);
        PixelRect screen = topology.Screens.Single(s => s.Id == desk.Counts.SurfaceId).Bounds, at = OverlayWindow.GetBounds(strip.Handle)!.Value;
        Assert.True(strip.IsVisible && !strip.IsActive && desk.Pc.IsSampling);
        Assert.True(at.Left >= screen.Left && at.Top >= screen.Top && at.Right < screen.Right && at.Bottom < screen.Bottom);
        Assert.False(desk.Counts.IsShown); // The island itself makes room, as before.

        desk.Windows.SetOccupied(new HashSet<SurfaceId>());
        Assert.Empty(desk.Windows.Strips.Windows);
        Assert.False(strip.IsVisible || desk.Pc.IsSampling);

        desk.Windows.SetOccupied(topology.Screens.Select(s => s.Id).ToHashSet());
        Assert.Equal(2, desk.Windows.Strips.Windows.Count);
        desk.Windows.Apply(topology with { Screens = [topology.Screens[1]] }, settings);
        Assert.Single(desk.Windows.Strips.Windows);
        desk.Windows.Apply(topology, settings with { GameStrip = WidgetCorner.None });
        Assert.Empty(desk.Windows.Strips.Windows);
    });

    [Fact]
    public void Lock_hide_all_and_an_unsettled_display_take_it_away() => Run(() =>
    {
        using var desk = new Desk();
        (Topology topology, IslandSettings settings) = Set(desk);
        desk.Windows.SetOccupied(new HashSet<SurfaceId> { desk.Details.SurfaceId });
        Assert.Single(desk.Windows.Strips.Windows);

        desk.Windows.SetLocked(true);
        Assert.False(desk.Windows.Strips.Windows.Count > 0 || desk.Pc.IsSampling);
        desk.Windows.SetLocked(false);
        Assert.Single(desk.Windows.Strips.Windows);
        desk.Windows.SetRedacted(true); // Windows may be about to mirror.
        Assert.Empty(desk.Windows.Strips.Windows);
        desk.Windows.SetRedacted(false);
        Assert.Single(desk.Windows.Strips.Windows);
        desk.Windows.Apply(topology, settings with { PresentationHidden = true });
        Assert.Empty(desk.Windows.Strips.Windows);
    });

    [Fact]
    public void It_never_shows_on_a_mirrored_display() => Run(() =>
    {
        using var desk = new Desk();
        (Topology topology, IslandSettings settings) = Set(desk);
        Surface mirrored = topology.Screens[0] with { IsClone = true };
        desk.Windows.Apply(topology with { Screens = [mirrored] }, settings);
        desk.Windows.SetOccupied(new HashSet<SurfaceId> { mirrored.Id });
        Assert.Empty(desk.Windows.Strips.Windows);
    });

    [Fact]
    public void Shortcut_hides_it_until_it_is_pressed_again_or_a_corner_is_chosen() => Run(() =>
    {
        using var desk = new Desk();
        (Topology topology, IslandSettings settings) = Set(desk);
        desk.Windows.SetOccupied(new HashSet<SurfaceId> { desk.Details.SurfaceId });
        desk.Windows.Strips.Toggle();
        Assert.False(desk.Windows.Strips.Windows.Count > 0 || desk.Pc.IsSampling);
        desk.Windows.SetOccupied(new HashSet<SurfaceId> { desk.Counts.SurfaceId });
        Assert.Empty(desk.Windows.Strips.Windows);
        desk.Windows.Strips.Toggle();
        Assert.Single(desk.Windows.Strips.Windows);
        desk.Windows.Strips.Toggle();
        desk.Windows.Apply(topology, settings with { GameStrip = WidgetCorner.BottomRight });
        Assert.Single(desk.Windows.Strips.Windows);
    });

    [Fact]
    public void Clicks_go_through_it_and_it_never_takes_the_keyboard() => Run(() =>
    {
        using var desk = new Desk();
        Set(desk);
        desk.Windows.SetOccupied(new HashSet<SurfaceId> { desk.Details.SurfaceId });
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        GameStripWindow strip = desk.Windows.Strips.Windows.Single();
        PixelRect at = OverlayWindow.GetBounds(strip.Handle)!.Value;
        nint under = WindowFromPoint((uint)(at.Left + (int)(at.Width / 2)) | ((long)(at.Top + (int)(at.Height / 2)) << 32));
        Assert.NotEqual(strip.Handle, under);
        desk.Windows.Strips.KeepOnTop();
        Assert.True(OverlayWindow.ExcludeFromCapture(strip.Handle, true));
        Assert.NotEqual(strip.Handle, GetForegroundWindow());
    });

    [Fact]
    public void Numbers_change_in_place() => Run(() =>
    {
        var strip = new GameStripWindow();
        var screen = new PixelRect(0, 0, 1920, 1080);
        Assert.Equal("CPU – GPU – RAM – ↓ – ↑ –", strip.Words);
        Assert.True(strip.Place(screen, 96, WidgetCorner.TopRight));
        PixelRect empty = OverlayWindow.GetBounds(strip.Handle)!.Value;
        strip.Show(new PcLoad(100, 100, 100, null, 50, new NetworkRate(888_000_000, 888_000_000)));
        Assert.Equal("CPU 100% GPU 100% RAM 100% ↓ 888 MB/s ↑ 888 MB/s", strip.Words);
        Assert.True(strip.Place(screen, 96, WidgetCorner.TopRight));
        Assert.Equal(empty, OverlayWindow.GetBounds(strip.Handle));
        strip.Show(new PcLoad(5, 41, null, 71, 50));
        Assert.Equal("CPU 5% GPU – RAM 41% Temp 71°C ↓ – ↑ –", strip.Words);
        Assert.False(strip.Place(new PixelRect(0, 0, 200, 200), 96, WidgetCorner.TopRight));
        strip.Close();
    });

    private static (Topology Topology, IslandSettings Settings) Set(Desk desk)
    {
        desk.Pc.Apply(false, strip: true); // Works without the Home page.
        (Topology topology, IslandSettings settings) = desk.Applied;
        settings = settings with { GameStrip = WidgetCorner.TopLeft };
        desk.Windows.Apply(topology, settings);
        return (topology, settings);
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial nint WindowFromPoint(long point);
}
