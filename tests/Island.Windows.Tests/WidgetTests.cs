using System.Windows;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Media;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Desktop;
using Island.Windows.Windowing;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

[Collection("Windows")]
public class WidgetTests
{
    [Fact]
    public void Every_display_gets_one_and_only_the_private_one_names_things() => Run(() =>
    {
        using var desk = new Desk();
        (Topology topology, IslandSettings settings) = Set(desk, WidgetCorner.BottomLeft);
        CardPageTests.Report(desk.Tasks, "secret", TaskState.Waiting);
        desk.Sites.Apply(["https://secret.example/"]);
        WidgetWindow[] widgets = [.. desk.Windows.Widgets.Windows];
        Assert.Equal(2, widgets.Length);
        Assert.All(widgets, w => Assert.True(w.IsVisible && !w.IsActive && !w.Topmost && w.View.IsVisible));
        Assert.Contains("secret", Words(widgets[0]));
        Assert.DoesNotContain("secret", Words(widgets[1]));
        Assert.All(widgets, w => Assert.Equal(w.Bounds, OverlayWindow.GetBounds(w.Handle)));

        desk.Windows.SetRedacted(true); // Windows may be about to mirror.
        Assert.DoesNotContain("secret", Words(widgets[0]));
        desk.Windows.SetRedacted(false);
        Assert.Contains("secret", Words(widgets[0]));

        desk.Windows.Apply(topology with { Screens = [topology.Screens[1]] }, settings);
        Assert.Same(widgets[1], Assert.Single(desk.Windows.Widgets.Windows));
        desk.Windows.Apply(topology, settings with { DesktopWidget = WidgetCorner.None });
        Assert.Empty(desk.Windows.Widgets.Windows);
        desk.Windows.Apply(topology, settings with { Home = false });
        Assert.Empty(desk.Windows.Widgets.Windows);
    });

    [Fact]
    public void Lock_and_hide_all_take_it_away_with_everything_it_said() => Run(() =>
    {
        using var desk = new Desk();
        (Topology topology, IslandSettings settings) = Set(desk, WidgetCorner.TopRight);
        CardPageTests.Report(desk.Tasks, "secret", TaskState.Waiting);
        WidgetWindow widget = desk.Windows.Widgets.Windows.First();
        desk.Windows.SetLocked(true);
        Assert.False(widget.IsVisible);
        Assert.DoesNotContain("secret", Words(widget));
        Assert.False(desk.Pc.IsSampling);
        CardPageTests.Report(desk.Tasks, "secret two", TaskState.Waiting);
        Assert.DoesNotContain("secret", Words(widget));

        desk.Windows.SetLocked(false);
        Assert.True(widget.IsVisible && desk.Pc.IsSampling);
        desk.Windows.Apply(topology, settings with { PresentationHidden = true });
        Assert.False(widget.IsVisible || desk.Pc.IsSampling);
        Assert.Empty(desk.Windows.Widgets.Shown);
    });

    [Fact]
    public void Covered_widgets_measure_nothing_and_run_no_clock() => Run(() =>
    {
        using var desk = new Desk();
        Set(desk, WidgetCorner.TopLeft);
        WidgetWindow[] widgets = [.. desk.Windows.Widgets.Windows];
        Assert.True(desk.Pc.IsSampling && widgets.All(w => w.View.HasTimer));
        var everything = new DesktopWindow(new PixelRect(-10_000, -10_000, 10_000, 10_000), true);
        desk.Windows.Widgets.SetOthers([everything]);
        Assert.False(desk.Pc.IsSampling || widgets.Any(w => w.View.HasTimer));
        desk.Report("one"); // A change underneath does not wake it.
        Assert.False(desk.Pc.IsSampling || widgets.Any(w => w.View.HasTimer));
        desk.Windows.Widgets.SetOthers([]);
        Assert.True(desk.Pc.IsSampling && widgets.All(w => w.View.HasTimer));
    });

    [Fact]
    public void It_sits_right_above_the_desktop_and_below_every_other_window() => Run(() =>
    {
        nint desktop = OverlayWindow.FindDesktop();
        if (desktop == 0)
        {
            return; // No shell is running, so there is no desktop to sit on.
        }

        using var desk = new Desk();
        Set(desk, WidgetCorner.TopLeft);
        Assert.All(desk.Windows.Widgets.Windows, w => Assert.True(OverlayWindow.IsRightAbove(w.Handle, desktop)));
        Assert.All(desk.Windows.Hosts, h => Assert.False(OverlayWindow.IsRightAbove(h.Handle, desktop)));
        desk.Windows.Widgets.SetOthers([]); // Nothing moves when everything is in place.
        Assert.All(desk.Windows.Widgets.Windows, w => Assert.True(OverlayWindow.IsRightAbove(w.Handle, desktop)));
    });

    [Fact]
    public void Buttons_open_the_card_of_the_same_display() => Run(() =>
    {
        using var desk = new Desk(styled: true);
        desk.FillPersonal();
        Set(desk, WidgetCorner.BottomRight);
        List<(Surface On, PlayerSite Site)> asked = [];
        desk.Windows.PlayerRequested += (surface, site) => asked.Add((surface, site));
        desk.Sites.Apply(["https://one.example/"]);
        HomeView view = desk.Windows.Widgets.Windows.First().View;
        Assert.False(view.DropZone.IsVisible);
        view.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("/Island.Desktop;component/Styles.xaml", UriKind.Relative) });
        view.UpdateLayout();
        HomeTests.FreeRing(view);
        Click(view.TasksTile);
        Assert.Equal((desk.Details.SurfaceId, CardPage.Main), (desk.Windows.Expanded, desk.Details.Page));
        Click(view.DayCentre);
        Assert.Equal(CardPage.Time, desk.Details.Page);
        Click((System.Windows.Controls.Button)view.SitesRow.Children[0]);
        Assert.Equal([(desk.Details.Surface, desk.Sites.Sites[0])], asked);
    });

    private static (Topology Topology, IslandSettings Settings) Set(Desk desk, WidgetCorner corner)
    {
        desk.Pc.Apply(true);
        (Topology topology, IslandSettings settings) = desk.Applied;
        settings = settings with { DesktopWidget = corner };
        desk.Windows.Apply(topology, settings);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        return (topology, settings);
    }
}
