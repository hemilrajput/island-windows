using System.Windows;
using System.Windows.Controls;
using Island.Core.Alerts;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;
using Island.Desktop;
using Island.Windows.Windowing;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

/// <summary>The island on the taskbar. The taskbar is made up, and only the windows are real.</summary>
[Collection("Windows")]
public class TaskbarTests
{
    private static readonly AppAlert Message = new(AppNotice.Create("Mail", "id", ["Anna", "Hello"]), false, DateTimeOffset.UtcNow);

    [Fact]
    public void Island_and_banner_lie_on_the_taskbar_and_the_card_opens_above_it() => Run(() =>
    {
        using var desk = new Desk(styled: true, shape: IslandShape.Taskbar);
        (PixelRect work, PixelRect bar) = PutTaskbar(desk, free: 600);
        Assert.True(bar.Contains(Shown(desk)));
        int left = Shown(desk).Left;

        desk.Details.ShowAlert(Message, false, () => { });
        Settle(desk);
        PixelRect banner = Shown(desk);
        Assert.True(bar.Contains(banner));
        Assert.Equal(left, banner.Left);
        Assert.True(desk.Open.BannerNote.ActualHeight > 0);
        Rect text = desk.Open.BannerNote.TransformToAncestor(desk.Open.Shape).TransformBounds(new Rect(desk.Open.BannerNote.RenderSize));
        Assert.True(text.Bottom <= desk.Open.Shape.ActualHeight);
        desk.Details.HideAlert();

        Assert.True(desk.Details.TrySetExpanded(true));
        Settle(desk);
        PixelRect card = Shown(desk);
        Assert.True(work.Contains(card));
        Assert.Equal(left, card.Left);
        Assert.Equal(Dock.Bottom, DockPanel.GetDock(desk.Open.Header));
        Assert.True(desk.Details.TrySetExpanded(false));
        Assert.True(bar.Contains(Shown(desk)));
    });

    [Fact]
    public void Beside_another_clock_the_island_is_a_bell_until_something_happens() => Run(() =>
    {
        using var desk = new Desk(styled: true, shape: IslandShape.Taskbar);
        (_, PixelRect bar) = PutTaskbar(desk, free: 600);
        foreach (Island.Core.Tasks.TaskItem task in desk.Tasks.Snapshot.Items.ToArray())
        {
            desk.Tasks.Dismiss(task.Key);
        }

        desk.Pc.Apply(true);
        Settle(desk);
        Assert.Equal(Visibility.Visible, desk.Open.GlanceClock.Visibility); // The only clock.
        int dpi = desk.Details.Surface.Dpi, clock = 1600 * dpi / 96;
        desk.Windows.SetTaskbar(new TaskbarLayout([bar], [bar with { Right = 1200 * dpi / 96 }, bar with { Left = clock }]) { Own = [bar] });
        Settle(desk);
        Assert.True(desk.Open.IsQuiet);
        Assert.False(desk.Open.GlanceClock.IsVisible);
        Assert.False(desk.Open.GlanceNetwork.IsVisible);
        PixelRect bell = Shown(desk);
        Rect sign = desk.Open.CompactMark.TransformToAncestor(desk.Open.Shape).TransformBounds(new Rect(desk.Open.CompactMark.RenderSize));
        Assert.Equal((12.0, 28.0), (sign.Left, sign.Right)); // In the middle, and whole.
        Assert.Equal((new Dip(40).ToPixels(dpi), clock - new Dip(8).ToPixels(dpi)), (bell.Width, bell.Right));

        desk.Time.Apply(true);
        desk.Time.StartTimer(TimeSpan.FromMinutes(5));
        Settle(desk);
        desk.Clock.Now += TimeSpan.FromSeconds(20);
        desk.Open.NextTurn();
        Assert.Equal(Visibility.Visible, desk.Open.SummaryFit.Visibility); // No turn for the time.
        Assert.True(Shown(desk).Width > bell.Width && Shown(desk).Right == bell.Right);
        desk.Time.StopTimer();
        Settle(desk);
        Assert.Equal(bell, Shown(desk));

        desk.Details.ShowAlert(Message, false, () => { });
        Settle(desk);
        Assert.True(bar.Contains(Shown(desk)) && Shown(desk).Right == bell.Right);
        desk.Details.HideAlert();
        Assert.True(desk.Details.TrySetExpanded(true));
        Settle(desk);
        Assert.Equal(bell.Right, Shown(desk).Right);
    });

    [Fact]
    public void Numbers_beside_another_clock_have_a_sign_and_no_empty_space() => Run(() =>
    {
        using var desk = new Desk(styled: true, shape: IslandShape.Taskbar);
        (_, PixelRect bar) = PutTaskbar(desk, free: 600);
        int dpi = desk.Details.Surface.Dpi;
        desk.Windows.SetTaskbar(new TaskbarLayout([bar], [bar with { Right = 1100 * dpi / 96 }, bar with { Left = 1600 * dpi / 96 }]) { Own = [bar] });
        IslandWindow window = desk.Open;
        long before = 0;
        foreach (string project in new[] { "a", "b", "c" })
        {
            Report(desk.Tasks, project, Island.Core.Tasks.TaskState.Running);
            WritingTests.Wait(400); // Reports are shown together.
            Settle(desk);
            Assert.Equal((Visibility.Visible, Visibility.Collapsed), (window.WorkChip.Visibility, window.UnreadBadge.Visibility));
            Rect work = In(window.WorkChip), last = window.NewsChip.IsVisible ? In(window.NewsChip) : work;
            Assert.InRange(work.Left, 4, 8);
            Assert.InRange(window.Shape.ActualWidth - last.Right, 4, 8); // Ends with its content.
            Assert.True(Shown(desk).Height == new Dip(BarWindow.BlockHeight).ToPixels(dpi) && Shown(desk).Width >= before);
            before = Shown(desk).Width;
        }

        Rect In(FrameworkElement part) => part.TransformToAncestor(window.Shape).TransformBounds(new Rect(part.RenderSize));
    });

    [Fact]
    public void Block_with_the_network_opens_and_closes_the_controls() => Run(() =>
    {
        using var desk = new Desk(styled: true, shape: IslandShape.Taskbar);
        PutTaskbar(desk, free: 600);
        SurfaceId here = desk.Details.SurfaceId;
        Assert.False(desk.Windows.TogglePage(here, CardPage.Controls)); // Turned off, so the panel of Windows opens instead.
        desk.Windows.CollapseAll();
        desk.Controls.Apply(true);
        Assert.True(desk.Windows.TogglePage(here, CardPage.Controls));
        Assert.Equal((true, CardPage.Controls), (desk.Details.IsExpanded, desk.Details.Page));
        desk.Details.OpenPage(CardPage.Main);
        Assert.True(desk.Windows.TogglePage(here, CardPage.Controls)); // Another page was open, so it changes and stays.
        Assert.Equal((true, CardPage.Controls), (desk.Details.IsExpanded, desk.Details.Page));
        Assert.True(desk.Windows.TogglePage(here, CardPage.Controls));
        Assert.False(desk.Details.IsExpanded);
    });

    [Fact]
    public void Symbols_stay_where_they_are_while_pages_differ_in_height() => Run(() =>
    {
        using var desk = new Desk(styled: true, shape: IslandShape.Taskbar);
        PutTaskbar(desk, free: 600);
        desk.Time.Apply(true);
        Assert.True(desk.Details.TrySetExpanded(true));
        Settle(desk);
        PixelRect first = Shown(desk);
        double before = desk.Open.SettingsButton.PointToScreen(default).Y;
        desk.Details.OpenPage(CardPage.Time);
        Settle(desk);
        Assert.Equal(CardPage.Time, desk.Details.Page);
        Assert.NotEqual(first.Height, Shown(desk).Height);
        Assert.Equal(before, desk.Open.SettingsButton.PointToScreen(default).Y, 1.0);
    });

    [Fact]
    public void Open_card_stays_in_place_when_the_taskbar_fills_up_and_the_island_moves_off_it_afterwards() => Run(() =>
    {
        using var desk = new Desk(styled: true, shape: IslandShape.Taskbar);
        (PixelRect work, PixelRect bar) = PutTaskbar(desk, free: 600);
        Assert.True(desk.Details.TrySetExpanded(true));
        PixelRect card = Shown(desk);
        desk.Windows.SetTaskbar(new TaskbarLayout([bar], [bar]));
        Assert.Equal(card, Shown(desk));
        desk.Details.TrySetExpanded(false);
        Assert.True(work.Contains(Shown(desk)));
    });

    [Fact]
    public void Island_moves_on_and_off_the_taskbar_in_motion() => Run(() =>
    {
        Func<bool> allows = IslandHost.SystemAllowsMotion;
        IslandHost.SystemAllowsMotion = () => true;
        try
        {
            using var desk = new Desk(styled: true, shape: IslandShape.Taskbar);
            (PixelRect work, PixelRect bar) = PutTaskbar(desk, free: 600);
            Surface[] screens = [.. desk.Applied.Topology.Screens.Select(s => s with { Work = work })];
            desk.Windows.Apply(new Topology(3, screens), desk.Applied.Settings with { Motion = MotionMode.System });
            TaskbarLayout free = new([bar], [bar with { Left = 600 * screens[0].Dpi / 96 }]), full = new([bar], [bar]);
            foreach (int pause in new[] { 600, 600, 60, 60, 600 }) // Also in the middle of the last move.
            {
                desk.Windows.SetTaskbar(full); // The window no longer reaches the place the island comes from.
                WritingTests.Wait(pause);
                Assert.Contains(desk.Details, desk.Windows.Hosts);
                desk.Windows.SetTaskbar(free);
                WritingTests.Wait(pause);
            }

            Assert.True(bar.Contains(Shown(desk)));
        }
        finally
        {
            IslandHost.SystemAllowsMotion = allows;
        }
    });

    [Fact]
    public void Narrow_part_gets_the_island_but_shows_the_banner_above() => Run(() =>
    {
        using var desk = new Desk(styled: true, shape: IslandShape.Taskbar);
        (PixelRect work, PixelRect bar) = PutTaskbar(desk, free: 240);
        Assert.True(bar.Contains(Shown(desk)));
        desk.Details.ShowAlert(Message, false, () => { });
        Assert.True(work.Contains(Shown(desk)));
    });

    [Fact]
    public void Pointer_that_rests_on_the_taskbar_keeps_the_card_open() => Run(() =>
    {
        using var desk = new Desk(styled: true, shape: IslandShape.Taskbar);
        PutTaskbar(desk, free: 600);
        bool over = true;
        IslandHost.PointerIsIn = _ => over;
        bool closed = false;
        desk.Details.CollapseRequested += _ => closed = true;
        Assert.True(desk.Details.TrySetExpanded(true));
        WritingTests.Wait(900);
        Assert.False(closed);
        over = false;
        WritingTests.Wait(900);
        Assert.True(closed);
    });

    [Fact]
    public void Window_returns_above_another_one_that_came_to_the_front() => Run(() =>
    {
        Window Make() => new() { ShowActivated = false, ShowInTaskbar = false, Topmost = true, WindowStyle = WindowStyle.None, Width = 40, Height = 20, Left = 0, Top = 0 };
        Window island = Make(), other = Make();
        island.Show();
        other.Show();
        nint a = new System.Windows.Interop.WindowInteropHelper(island).Handle, b = new System.Windows.Interop.WindowInteropHelper(other).Handle;
        Assert.False(OverlayWindow.IsAbove(a, b));
        OverlayWindow.KeepAbove(a, [b]);
        Assert.True(OverlayWindow.IsAbove(a, b));
        island.Close();
        other.Close();
    });

    /// <summary>The only one that looks at the real taskbars, and only at places. Without Explorer there is none to read.</summary>
    [Fact]
    public async Task Buttons_of_the_real_taskbars_are_found()
    {
        int there = OverlayWindow.FindTaskbars().Count;
        TaskbarLayout? layout = (await TaskbarReader.ReadAsync())?.Layout;
        Assert.NotNull(layout);
        Assert.Equal(there, layout.Bars.Count);
        Assert.All(layout.Bars, bar => Assert.Contains(layout.Taken, t => t.Left < bar.Right && t.Right > bar.Left && t.Top < bar.Bottom && t.Bottom > bar.Top));
    }

    private static PixelRect Shown(Desk desk) => OverlayWindow.GetVisibleBounds(desk.Details.Handle)!.Value;

    /// <summary>The made-up display gets a taskbar of 48 DIPs whose buttons begin after the free part.</summary>
    internal static (PixelRect Work, PixelRect Bar) PutTaskbar(Desk desk, int free)
    {
        Surface screen = desk.Applied.Topology.Screens.Single(s => s.Id == desk.Details.SurfaceId);
        PixelRect all = screen.Bounds, work = all with { Bottom = all.Bottom - (48 * screen.Dpi / 96) }, bar = all with { Top = work.Bottom };
        desk.Windows.Apply(
            new Topology(2, [.. desk.Applied.Topology.Screens.Select(s => s with { Work = work })]), desk.Applied.Settings);
        desk.Windows.SetTaskbar(new TaskbarLayout([bar], [bar with { Left = free * screen.Dpi / 96 }]));
        Settle(desk);
        return (work, bar);
    }
}
