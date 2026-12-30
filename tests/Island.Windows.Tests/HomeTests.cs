using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Island.Core.Clips;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Pc;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Desktop;
using Island.Windows.Audio;
using Island.Windows.Pc;
using Island.Windows.Shell;
using Island.Windows.Windowing;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

[Collection("Windows")]
public class HomeTests
{
    [Fact]
    public void Lock_stands_for_hidden_names_and_asks_for_that_display() => Run(() =>
    {
        using Desk desk = WithPc();
        List<Surface> asked = [];
        desk.Windows.PrivacyRequested += asked.Add;
        desk.Report("one");
        desk.Expand(true);
        Assert.False(desk.Open.PrivacyButton.IsVisible);
        Assert.False(desk.Open.Home.TasksTile.IsVisible); // The rows above say it.
        desk.Windows.SetRedacted(true);
        Assert.False(desk.Open.PrivacyButton.IsVisible); // Only for a moment, and nobody can change it.
        desk.Windows.SetRedacted(false);

        // Not saved yet: what happens can be read, but not in which project.
        (Topology topology, IslandSettings settings) = desk.Applied;
        settings = SettingsEditor.UpdateProfile(settings, settings.Profiles[0].Id, p => p with { Overrides = p.Overrides with { Privacy = PrivacyLevel.Generic } });
        desk.Windows.Apply(DisplayPolicy.MatchProfiles(topology, settings), settings);
        TaskRow row = desk.Open.Tasks.List.Items.Cast<TaskRow>().Single();
        Assert.Equal(("", "Build · Build failed"), (row.Project, row.Text));
        Assert.True(desk.Open.PrivacyButton.IsVisible);
        Assert.EndsWith("Show them", AutomationProperties.GetName(desk.Open.PrivacyButton));
        Click(desk.Open.PrivacyButton);
        Assert.Equal(desk.Details.SurfaceId, Assert.Single(asked).Id);
    });

    [Theory]
    [InlineData(1920)]
    [InlineData(360)]
    public void Overview_fits_with_and_without_the_other_features(int width) => Run(() =>
    {
        using var desk = new Desk(width, styled: true, IslandShape.Attached);
        desk.Pc.Apply(true);
        desk.Expand(true);
        Settle(desk);
        Fits(desk.Details);
        Fits(desk.Counts);
        Assert.False(desk.Open.Home.NextTile.IsVisible || desk.Open.Home.DropZone.IsVisible);

        desk.FillPersonal();
        Settle(desk);
        Fits(desk.Details);
        Assert.True(desk.Open.Home.NextTile.IsVisible && desk.Open.Home.DropZone.IsVisible);
        Assert.Equal("1 item", desk.Open.Home.DropZone.State);
        Assert.Equal("2 reminders", desk.Closed.Home.NextTile.State);
        Click(desk.Open.Home.DropZone);
        Assert.Equal(CardPage.Shelf, desk.Details.Page);
    });

    [Fact]
    public void Tiles_are_square_and_every_row_is_full() => Run(() =>
    {
        Assert.Equal([1, 1, 1, 1], SquareGrid.Spans(4, 4));
        Assert.Equal([2, 1, 1], SquareGrid.Spans(3, 4));
        Assert.Equal([2, 2], SquareGrid.Spans(2, 4));
        Assert.Equal([4], SquareGrid.Spans(1, 4));
        Assert.Equal([1, 1, 2], SquareGrid.Spans(3, 2));
        Assert.Empty(SquareGrid.Spans(0, 4));

        using var desk = new Desk(styled: true, shape: IslandShape.Attached);
        desk.Pc.Apply(true);
        desk.FillPersonal();
        desk.Expand(true);
        Click(desk.Open.MainButton);
        Settle(desk);
        FrameworkElement[] tiles = [.. desk.Open.Home.Tiles.Children.Cast<FrameworkElement>().Where(t => t.IsVisible), .. desk.Open.Home.Stats.Children.Cast<FrameworkElement>()];
        Assert.Equal(7, tiles.Length);
        Assert.All(tiles.Skip(1), t => Assert.Equal(t.ActualWidth, t.ActualHeight, 1.0)); // The first of three takes two places.
        Assert.Equal(tiles[1].ActualHeight, tiles[0].ActualHeight, 1.0);
    });

    [Fact]
    public void Focus_timer_runs_for_25_minutes_and_then_leads_to_its_page() => Run(() =>
    {
        using Desk desk = WithPc();
        desk.Time.Apply(true);
        desk.Windows.Refresh();
        desk.Expand(true);
        Click(desk.Open.Home.TimerTile);
        Assert.Equal((CardPage.Main, "25:00"), (desk.Details.Page, desk.Open.Home.TimerTile.State));
        desk.Clock.Now += TimeSpan.FromSeconds(5);
        Until(() => desk.Open.Home.TimerTile.State == "24:55"); // By itself.
        Click(desk.Open.Home.TimerTile);
        Assert.Equal(CardPage.Time, desk.Details.Page);
        Assert.False(desk.Open.Home.HasTimer);
    });

    [Fact]
    public void Pc_is_measured_only_while_someone_looks() => Run(() =>
    {
        using Desk desk = WithPc();
        desk.Shelf.Apply(true);
        desk.Windows.Refresh();
        Assert.False(desk.Pc.IsSampling);
        desk.Expand(true);
        Assert.True(desk.Pc.IsSampling);
        Until(() => desk.Open.Home.ProcessorText.Text == "24%");
        Assert.Equal(("41%", "12%", "Disk 63%"), (desk.Open.Home.MemoryText.Text, desk.Open.Home.GraphicsText.Text, AutomationProperties.GetName(desk.Open.Home.LastText)));
        Assert.Equal(1, desk.Samplers); // Shared by both displays.

        Click(desk.Open.ShelfButton);
        Assert.True(desk.Pc.IsSampling); // The other display still shows it.
        Click(desk.Closed.ShelfButton);
        Assert.False(desk.Pc.IsSampling);
        Until(() => desk.Samplers == 0);

        Click(desk.Open.MainButton);
        Assert.Equal("–", desk.Open.Home.ProcessorText.Text); // Never an old number.
        desk.Expand(false);
        Until(() => desk.Samplers == 0);
        desk.Expand(true);
        desk.Pc.Apply(false);
        Assert.False(desk.Pc.IsSampling);
        Assert.Equal((CardPage.Main, false), (desk.Details.Page, desk.Open.Home.IsVisible));
        Until(() => desk.Samplers == 0);
    });

    [Fact]
    public void Quiet_island_shows_the_time_battery_and_network_whole_or_not_at_all() => Run(() =>
    {
        using Desk desk = WithPc(styled: true);
        IslandWindow window = desk.Open;
        Assert.Equal(["Battery", "Clock", "Network"], Shown(168));
        Assert.Equal(["Clock"], Shown(100));
        Assert.Equal("Island. No active tasks. 0 unread.", AutomationProperties.GetName(window));
        Assert.Equal("Battery 88%", AutomationProperties.GetName(window.GlanceBatteryGlyph));
        string before = window.GlanceClock.Text;
        desk.Clock.Now += TimeSpan.FromMinutes(1);
        desk.Time.Refresh();
        desk.Windows.Refresh();
        Assert.NotEqual(before, window.GlanceClock.Text);

        desk.Play(null);
        Assert.False(window.Glance.IsVisible); // The song takes its place where it may be shown.
        Assert.True(window.SongWave.IsVisible);
        window = desk.Closed;
        Assert.Equal(["Battery", "Clock", "Network", "Wave"], Shown(210)); // Elsewhere only that something plays.
        desk.Media.Publish(null, null);

        desk.Computer.Become(new PcStatus(null, false, NetworkLink.Wired));
        Until(() => desk.Pc.Status.Battery is null);
        Assert.Equal(["Clock", "Network"], Shown(168));
        CardPageTests.Report(desk.Tasks, "one", TaskState.Waiting);
        Assert.False(window.Glance.IsVisible);
        Assert.Equal(("1", "1 waiting"), (window.Summary.Text, AutomationProperties.GetName(window.Summary)));

        string[] Shown(double width)
        {
            window.SetShape(new Rect(0, 0, width, 36));
            window.UpdateLayout();
            FrameworkElement[] parts = [window.GlanceBattery, window.GlanceClock, window.GlanceNetwork, window.GlanceWave];
            Assert.All(parts.Where(p => p.IsVisible), p => Assert.True(p.TransformToAncestor(window.Shape).Transform(new Point(p.ActualWidth, 0)).X <= width));
            return [.. parts.Where(p => p.IsVisible).Select(p => p.Name["Glance".Length..])];
        }
    });

    [Fact]
    public void Task_song_and_time_take_turns_on_the_small_island() => Run(() =>
    {
        using Desk desk = WithPc(styled: true);
        desk.Play(null);
        CardPageTests.Report(desk.Tasks, "one", TaskState.Running);
        IslandWindow window = desk.Open;
        Until(() => Seen(window) != "secret-song"); // Work that goes on is published in small batches.
        PixelRect bounds = OverlayWindow.GetVisibleBounds(desk.Details.Handle)!.Value;
        string name = AutomationProperties.GetName(window);
        Assert.Equal("1 running", Seen(window)); // New, so it comes at once.
        Assert.Equal("secret-song", After(window, 8));
        Assert.True(window.SongWave.IsVisible);
        Assert.Equal("time", After(window, 8));
        Assert.False(window.SongWave.IsVisible);
        Assert.Equal("1 running", After(window, 4));
        Assert.Equal((name, bounds), (AutomationProperties.GetName(window), OverlayWindow.GetVisibleBounds(desk.Details.Handle)!.Value));

        // Where the song may not be named it has no turn.
        Assert.Equal(["1 running", "time"], Enumerable.Range(0, 8).Select(_ => After(desk.Closed, 3)).Distinct().Order());

        CardPageTests.Report(desk.Tasks, "two", TaskState.Waiting);
        Assert.Equal("1 waiting", Seen(window));
        Assert.Equal("1 waiting", After(window, 60)); // Until someone answers.

        string After(IslandWindow island, double seconds)
        {
            desk.Clock.Now += TimeSpan.FromSeconds(seconds);
            island.NextTurn();
            return Seen(island);
        }

        static string Seen(IslandWindow island) =>
            island.Glance.IsVisible ? "time" : AutomationProperties.GetName(island.Summary) is { Length: > 0 } said ? said : island.Summary.Text;
    });

    [Fact]
    public void Small_island_is_wider_while_something_goes_on() => Run(() =>
    {
        using Desk desk = WithPc();
        PixelRect rest = Bounds(desk.Details), other = Bounds(desk.Counts);
        desk.Time.Apply(true);
        desk.Time.StartTimer(TimeSpan.FromMinutes(25));
        Wider(desk.Details, rest);
        Wider(desk.Counts, other); // A timer is not personal.
        desk.Time.StopTimer();
        Assert.Equal((rest, other), (Bounds(desk.Details), Bounds(desk.Counts)));

        desk.Play(null);
        Wider(desk.Details, rest);
        Wider(desk.Counts, other); // Only that something plays.
        Assert.False(Window(desk.Counts).SongWave.IsVisible);
        desk.Expand(true);
        desk.Media.Publish(null, null); // It ends while the card is open.
        desk.Expand(false);
        Assert.Equal((rest, other), (Bounds(desk.Details), Bounds(desk.Counts)));

        static PixelRect Bounds(IslandHost host) => OverlayWindow.GetVisibleBounds(host.Handle)!.Value;

        static void Wider(IslandHost host, PixelRect rest)
        {
            PixelRect now = Bounds(host);
            Assert.Equal(48, (now.Width - rest.Width) * 96.0 / OverlayWindow.GetDpi(host.Handle), 1.0);
            Assert.Equal((rest.Top, rest.Bottom), (now.Top, now.Bottom));
            Assert.InRange(rest.Left - now.Left - (now.Right - rest.Right), -1, 1); // To both sides.
        }
    });

    [Fact]
    public void Wave_moves_only_while_sound_can_be_seen() => Run(() =>
    {
        Func<bool> usual = IslandHost.SystemAllowsMotion;
        try
        {
            IslandHost.SystemAllowsMotion = () => true;
            int open = 0, reads = 0;
            Func<ISoundMeter> meter = () =>
            {
                open++;
                return new Meter(() => reads++, () => open--);
            };
            var wave = new Waveform { Width = 100, Height = 40, Brush = Brushes.White };
            var window = new Window { ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Width = 120, Height = 60, Left = 0, Top = 0, Content = wave };
            wave.Update(true, meter);
            Assert.False(wave.IsMoving); // Not on the screen yet.
            window.Show();
            Assert.True(wave.IsMoving);
            Until(() => reads > 3);
            wave.Update(false, meter);
            Assert.Equal((false, 0), (wave.IsMoving, open));
            wave.Update(true, meter);
            wave.Visibility = Visibility.Collapsed;
            Assert.Equal((false, 0), (wave.IsMoving, open));
            IslandHost.SystemAllowsMotion = () => false;
            wave.Visibility = Visibility.Visible;
            Assert.Equal((false, 0), (wave.IsMoving, open));
            window.Close();
        }
        finally
        {
            IslandHost.SystemAllowsMotion = usual;
        }
    });

    [Fact]
    public void Copied_colours_look_like_their_colour() => Run(() =>
    {
        using var desk = new Desk(styled: true);
        desk.Clips.Apply(true);
        desk.Copy(new ClipboardContent(Text: "plain words"));
        desk.Copy(new ClipboardContent(Text: "#0078D4"));
        desk.Open.AskForCard(true);
        Until(() => desk.Open.IsExpanded);
        Click(desk.Open.ClipboardButton);
        ClipRow[] cards = [.. desk.Open.Clips.List.Items.Cast<ClipRow>()];
        Assert.Equal(Color.FromRgb(0x00, 0x78, 0xD4), Assert.IsType<SolidColorBrush>(cards[0].Swatch).Color);
        Assert.Null(cards[1].Swatch);

        int asked = 0;
        desk.Windows.CaptureRequested += (_, _) => asked++;
        Assert.False(desk.Open.Clips.CaptureButton.IsVisible); // Screenshots are off.
        desk.Open.Clips.SetCapture(true);
        Click(desk.Open.Clips.CaptureButton);
        Assert.Equal(1, asked);
        Assert.False(desk.Open.IsExpanded); // The card is out of the picture.
    });

    /// <summary>Reads this PC. Only checks that the numbers can be true.</summary>
    [Fact]
    public void This_pc_answers_with_believable_numbers()
    {
        using var watcher = new PcWatcher();
        PcStatus status = watcher.Read();
        Assert.True(status.Battery is null or (>= 0 and <= 100));
        using var sampler = new PcSampler();
        Thread.Sleep(200);
        PcLoad load = sampler.Read();
        Assert.InRange(load.Processor, 0, 100);
        Assert.InRange(load.Memory, 1, 100);
        Assert.True(load.Graphics is null or (>= 0 and <= 100));
        Assert.True(load.Celsius is null or (> 15 and < 120));
        Assert.True(load.Disk is null or (>= 0 and <= 100));
        Assert.True(load.Network is null or { Down: >= 0, Up: >= 0 });
    }

    private static Desk WithPc(bool styled = false)
    {
        var desk = new Desk(styled: styled);
        desk.Pc.Apply(true);
        Until(() => desk.Pc.Status.Battery == 88);
        return desk;
    }

    private static void Until(Func<bool> done)
    {
        long until = Environment.TickCount64 + 5000;
        while (!done())
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(5);
            Assert.True(Environment.TickCount64 < until, "It never happened.");
        }
    }

    private sealed class Meter(Action read, Action closed) : ISoundMeter
    {
        public float Read()
        {
            read();
            return 0.5f;
        }

        public void Dispose() => closed();
    }
}
