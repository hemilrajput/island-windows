using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Island.Core.Clips;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Pc;
using Island.Core.Presentation;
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
        Assert.False(desk.Open.Home.NextPart.IsVisible || desk.Open.Home.DropZone.IsVisible || desk.Open.Home.TimerButton.IsVisible);

        desk.FillPersonal();
        Settle(desk);
        Fits(desk.Details);
        Assert.True(desk.Open.Home.NextPart.IsVisible && desk.Open.Home.DropZone.IsVisible);
        Assert.Equal(("1", "1 item on the shelf. Show shelf"), (desk.Open.Home.DropCountText.Text, AutomationProperties.GetName(desk.Open.Home.DropZone)));
        Assert.Equal(("secret-reminder one", "Now"), (desk.Open.Home.NextText.Text, desk.Open.Home.NextWhen.Text));
        Assert.Equal(("2 reminders", ""), (desk.Closed.Home.NextText.Text, desk.Closed.Home.NextWhen.Text));
        Click(desk.Open.Home.DropZone);
        Assert.Equal(CardPage.Shelf, desk.Details.Page);
    });

    [Theory]
    [InlineData(1920)]
    [InlineData(360)]
    public void Levels_are_low_beside_the_day_or_square_below_it(int width) => Run(() =>
    {
        using var desk = new Desk(width, styled: true, IslandShape.Attached);
        desk.Pc.Apply(true);
        desk.FillPersonal();
        desk.Expand(true);
        Click(desk.Open.MainButton);
        Settle(desk);
        Rect[] places = [.. desk.Open.Home.Hero.Children.Cast<FrameworkElement>().Select(t => t.TransformToAncestor(desk.Open.Home.Hero).TransformBounds(new Rect(t.RenderSize)))];
        Assert.Equal(5, places.Length);
        Assert.All(places[1..], p => Assert.Equal(width == 1920 ? 92 : p.Width, p.Height, 1.0));
        Assert.All(places, p => Assert.All(places.Where(o => o != p), o => Assert.False(Rect.Inflate(p, -1, -1).IntersectsWith(o))));
        Assert.Equal(desk.Open.Home.Hero.ActualWidth, places.Max(p => p.Right), 1.0);
        Assert.Equal(width == 1920 ? places[0].Bottom : places[1].Bottom, places[^1].Bottom, 1.0);
        if (width == 1920)
        {
            Assert.Equal(192, places[0].Height, 1.0); // As low as the clock face allows.
        }

        FreeRing(desk.Open.Home);
    });

    /// <summary>The ring can be pulled all the way around, and no button lies on it.</summary>
    internal static void FreeRing(HomeView home)
    {
        double middle = home.Day.ActualWidth / 2, ring = Math.Min(middle, home.Day.ActualHeight / 2) - 9;
        for (int angle = 0; angle < 360; angle += 5)
        {
            double turn = angle * Math.PI / 180;
            Point at = home.Day.TransformToAncestor(home.DayPart).Transform(new Point(middle + (ring * Math.Sin(turn)), (home.Day.ActualHeight / 2) - (ring * Math.Cos(turn))));
            Assert.Same(home.Day, home.DayPart.InputHitTest(at));
        }
    }

    [Fact]
    public void Focus_timer_starts_and_pauses_on_the_face_of_the_clock() => Run(() =>
    {
        using Desk desk = WithPc();
        desk.Time.Apply(true);
        desk.Windows.Refresh();
        desk.Expand(true);
        HomeView home = desk.Open.Home;
        string clock = home.ClockText.Text;
        Click(home.TimerButton);
        Assert.Equal((CardPage.Main, "25:00", clock), (desk.Details.Page, home.ClockText.Text, home.NextText.Text)); // The time stays there.
        desk.Clock.Now += TimeSpan.FromSeconds(5);
        Until(() => home.ClockText.Text == "24:55"); // By itself.
        Click(home.TimerButton);
        Assert.Equal(("Paused", "Resume timer"), (home.DateText.Text, AutomationProperties.GetName(home.TimerButton)));
        Click(home.TimerButton);
        desk.Clock.Now += TimeSpan.FromMinutes(25);
        desk.Time.Refresh();
        Assert.Equal(("0:00", "Dismiss timer"), (home.ClockText.Text, AutomationProperties.GetName(home.TimerButton)));
        Click(home.TimerButton);
        Assert.Null(desk.Time.Timer);
        Click(home.DayCentre);
        Assert.Equal(CardPage.Time, desk.Details.Page);
        Assert.False(home.HasTimer);
    });

    [Fact]
    public void Pull_around_the_day_sets_the_timer_and_the_middle_gives_up() => Run(() =>
    {
        using Desk desk = WithPc(styled: true);
        desk.Time.Apply(true);
        desk.Windows.Refresh();
        desk.Expand(true);
        Settle(desk);
        HomeView home = desk.Open.Home;
        string clock = home.ClockText.Text;
        Point top = On(0), right = On(90);
        home.Day.Pull(top, right);
        Assert.Equal("15 min", home.ClockText.Text);
        home.Day.Pull(top, new Point(home.Day.ActualWidth / 2, home.Day.ActualHeight / 2));
        Assert.Equal(("0 min", "Let go to cancel"), (home.ClockText.Text, home.DateText.Text));
        Release();
        Assert.Equal((null, clock), (desk.Time.Timer, home.ClockText.Text));

        home.Day.Pull(top, right);
        home.Day.Pull(top, On(180));
        Release();
        Assert.Equal("30:00", home.ClockText.Text);
        desk.Time.StopTimer();
        desk.Time.Apply(false);
        desk.Windows.Refresh();
        home.Day.Pull(top, right);
        Assert.Equal(clock, home.ClockText.Text); // Without the feature there is nothing to set.

        Point On(double angle)
        {
            double radius = (Math.Min(home.Day.ActualWidth, home.Day.ActualHeight) / 2) - 9, turn = angle * Math.PI / 180;
            return new Point((home.Day.ActualWidth / 2) + (radius * Math.Sin(turn)), (home.Day.ActualHeight / 2) - (radius * Math.Cos(turn)));
        }

        void Release() => home.Day.RaiseEvent(
            new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
    });

    [Fact]
    public void Day_shows_names_only_where_they_are_allowed() => Run(() =>
    {
        using Desk desk = WithPc(styled: true);
        desk.FillPersonal();
        desk.Expand(true);
        Click(desk.Open.MainButton);
        Click(desk.Closed.MainButton); // A due reminder opened Time.
        Settle(desk);
        Assert.Equal([DayKind.Event], Kinds(desk.Open)); // One reminder is due and the other days away.
        Assert.Empty(Kinds(desk.Closed));
        Assert.Contains("secret-event one", Said(desk.Open));
        Assert.DoesNotContain("secret", Said(desk.Closed));

        desk.Time.Apply(false); // So no reminder opens another page.
        desk.Windows.Refresh();
        desk.Clock.Now = DateTimeOffset.UtcNow; // The made-up calendar is long over by then.
        CardPageTests.Report(desk.Tasks, "secret-project", TaskState.Running);
        Until(() => Kinds(desk.Open).Contains(DayKind.Working));
        Assert.Contains("secret-project", Said(desk.Open));
        Assert.Empty(Kinds(desk.Closed)); // Island cannot tell which display this is.
        (Topology topology, IslandSettings settings) = desk.Applied;
        settings = SettingsEditor.UpdateProfile(settings, settings.Profiles[0].Id, p => p with { Overrides = p.Overrides with { Privacy = PrivacyLevel.Generic } });
        desk.Windows.Apply(DisplayPolicy.MatchProfiles(topology, settings), settings);
        Assert.Equal([DayKind.Working], Kinds(desk.Open));
        Assert.Contains("since", Said(desk.Open)); // When something works, but not in which project.
        Assert.DoesNotContain("secret", Said(desk.Open));

        desk.Windows.SetRedacted(true);
        Assert.Empty(desk.Open.Home.Day.Arcs); // Someone watches.
        Assert.DoesNotContain("secret", desk.Open.Home.NextText.Text + AutomationProperties.GetName(desk.Open.Home.DayCentre));

        static DayKind[] Kinds(IslandWindow window) => [.. window.Home.Day.Arcs.Select(a => a.Mark.Kind).Distinct().Order()];

        static string Said(IslandWindow window)
        {
            DayDial day = window.Home.Day;
            string all = string.Empty;
            for (int angle = 0; angle < 360; angle += 3)
            {
                double turn = angle * Math.PI / 180;
                day.Point(new Point((day.ActualWidth / 2) + (50 * Math.Sin(turn)), (day.ActualHeight / 2) - (50 * Math.Cos(turn))));
                all += window.Home.NextText.Text + window.Home.NextWhen.Text;
            }

            day.Point(null);
            return all;
        }
    });

    [Fact]
    public void Water_settles_and_its_number_stays_dry_or_under_it() => WithMotion(() =>
    {
        var text = new TextBlock { Text = "20%", FontSize = 18, Margin = new Thickness(8), VerticalAlignment = VerticalAlignment.Bottom };
        var water = new Liquid { Rider = text, Brush = Brushes.Teal, Value = 20 };
        Window window = Shown(new Grid { Width = 100, Height = 100, Children = { water, text } });
        Assert.True(water.IsMoving);
        Until(() => !water.IsMoving);
        Assert.Equal(0.2, water.Shown, 3);
        Assert.InRange(Bottom(), 76, 79); // Just above the surface at 80.
        water.Value = 60;
        Assert.True(water.IsMoving);
        Until(() => !water.IsMoving);
        Assert.Equal((0.6, 92), (Math.Round(water.Shown, 3), Math.Round(Bottom())));

        Motions.SetAreAllowed(window, false);
        water.Value = 10;
        Assert.Equal((false, 0.1), (water.IsMoving, Math.Round(water.Shown, 3)));
        Assert.InRange(Bottom(), 86, 89);
        window.Close();

        double Bottom() => text.TransformToAncestor((Visual)window.Content).Transform(new Point(0, text.ActualHeight)).Y;
    });

    [Fact]
    public void Lights_run_only_where_they_can_be_seen_and_may_move() => WithMotion(() =>
    {
        var light = new Comet { Brush = Brushes.Teal };
        var day = new DayDial { Width = 150, Height = 150 };
        day.Show([], 60, null, alive: true);
        day.Resources["Island.Active"] = Brushes.Teal;
        Window window = Shown(new StackPanel { Children = { light, day } });
        Assert.Equal((true, true), (light.IsMoving, day.IsPulsing));
        Motions.SetAreAllowed(window, false);
        window.UpdateLayout();
        Assert.Equal((false, false), (light.IsMoving, day.IsPulsing));
        Motions.SetAreAllowed(window, true);
        window.UpdateLayout();
        Assert.True(light.IsMoving && day.IsPulsing);
        light.Visibility = day.Visibility = Visibility.Collapsed;
        Assert.Equal((false, false), (light.IsMoving, day.IsPulsing));
        window.Close();
    });

    [Fact]
    public void Pointer_lights_up_the_blocks_of_the_open_page() => Run(() =>
    {
        using Desk desk = WithPc(styled: true);
        desk.Expand(true);
        Settle(desk);
        desk.Open.Shine.Light(desk.Open.Card, new Point(100, 100));
        Assert.True(desk.Open.Shine.Blocks >= 5); // The day and the four levels.
        Assert.False(desk.Open.Shine.IsHitTestVisible);
        Assert.Equal(0, desk.Open.Shine.Opacity); // Until the pointer comes.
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
    public void Quiet_island_shows_the_time_and_network_whole_or_not_at_all() => Run(() =>
    {
        using Desk desk = WithPc(styled: true);
        IslandWindow window = desk.Open;
        Assert.Equal(["Clock", "Network"], Shown(168));
        Assert.Equal(["Clock"], Shown(70));
        Assert.Equal("Island. No active tasks. 0 unread.", AutomationProperties.GetName(window));
        Assert.Equal((Visibility.Collapsed, Visibility.Collapsed), (window.CompactMark.Visibility, window.Sign.Visibility)); // The time needs no mark.
        string before = window.GlanceClock.Text;
        desk.Clock.Now += TimeSpan.FromMinutes(1);
        desk.Time.Refresh();
        desk.Windows.Refresh();
        Assert.NotEqual(before, window.GlanceClock.Text);

        desk.Play(null);
        Assert.False(window.Glance.IsVisible); // The song takes its place where it may be shown.
        Assert.True(window.SongWave.IsVisible);
        window = desk.Closed;
        Assert.Equal(["Clock", "Network", "Wave"], Shown(210)); // Elsewhere only that something plays.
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
            FrameworkElement[] parts = [window.GlanceClock, window.GlanceNetwork, window.GlanceWave];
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

    private static void WithMotion(Action test) => Run(() =>
    {
        Func<bool> usual = IslandHost.SystemAllowsMotion;
        IslandHost.SystemAllowsMotion = () => true;
        try
        {
            test();
        }
        finally
        {
            IslandHost.SystemAllowsMotion = usual;
        }
    });

    private static Window Shown(FrameworkElement content)
    {
        var window = new Window { ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, SizeToContent = SizeToContent.WidthAndHeight, Left = 0, Top = 0, Content = content };
        window.Show();
        window.UpdateLayout();
        return window;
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
