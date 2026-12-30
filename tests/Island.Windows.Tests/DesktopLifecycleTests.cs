using Island.Core.Media;
using Island.Core.Presentation;
using Island.Windows.Ipc;
using Island.Core.Protocol;
using Island.Core.Agents;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Desktop;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Windows.Tests;

/// <summary>
/// Real HWNDs on an STA dispatcher. The test host has its own DPI context, so these
/// cover lifetime and visibility only; mixed-DPI placement must be checked against the real executable.
/// </summary>
[Collection("Windows")] // WPF cannot load pages on several threads at once, so these classes take turns.
public class DesktopLifecycleTests
{
    private static readonly Surface A = Screen(0);
    private static readonly Surface B = Screen(1920);

    [Fact]
    public void Fifty_reconnects_leave_no_orphan_windows() => OnDispatcher(() =>
    {
        var coordinator = new WindowCoordinator(IslandFeeds.Create(Hub()));
        Apply(coordinator, A);
        nint survivor = Assert.Single(coordinator.Hosts).Handle;

        for (int i = 0; i < 50; i++)
        {
            Apply(coordinator, A, B);
            nint departed = coordinator.Hosts.Single(h => h.Handle != survivor).Handle;
            Apply(coordinator, A);
            Assert.Null(OverlayWindow.GetBounds(departed));
            Assert.Equal(survivor, Assert.Single(coordinator.Hosts).Handle);
        }

        coordinator.Dispose();
        Assert.Equal(0, coordinator.HostCount);
        Assert.Null(OverlayWindow.GetBounds(survivor));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // Such as docking while the session is locked.
    public void Twenty_reconnects_release_their_window_and_drawing_objects(bool shown) => OnDispatcher(() =>
    {
        using var hub = new TaskHub(TimeProvider.System, Dispatcher.CurrentDispatcher);
        using var windows = new WindowCoordinator(IslandFeeds.Create(hub));
        long generation = 0;
        windows.SetReliable(shown);
        for (int i = 0; i < 4; i++)
        {
            Reconnect(5); // Fill the framework's own caches first, which takes a few rounds.
        }

        (uint User, uint Drawing) before = Count();
        Reconnect(20);
        (uint User, uint Drawing) after = Count();
        Assert.Equal(2, windows.HostCount);
        Assert.InRange((int)after.User - (int)before.User, -100, 5);
        Assert.InRange((int)after.Drawing - (int)before.Drawing, -100, 5);

        void Reconnect(int times)
        {
            for (int i = 0; i < times; i++)
            {
                windows.Apply(new Topology(++generation, [A]), IslandSettings.Default);
                windows.Apply(new Topology(++generation, [A, B]), IslandSettings.Default);
            }

            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        static (uint, uint) Count() => (GetGuiResources(-1, 1), GetGuiResources(-1, 0));
    });

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetGuiResources(nint process, uint kind);

    [Fact]
    public void Reapplying_a_snapshot_keeps_the_same_windows() => OnDispatcher(() =>
    {
        using var coordinator = new WindowCoordinator(IslandFeeds.Create(Hub()));
        Apply(coordinator, A, B);
        nint[] before = [.. coordinator.Hosts.Select(h => h.Handle).Order()];
        Apply(coordinator, B, A);
        Assert.Equal(before, coordinator.Hosts.Select(h => h.Handle).Order());
    });

    [Fact]
    public void Registry_retries_a_failing_probe_then_recovers() => OnDispatcher(() =>
    {
        var probe = new FlakyProbe(failures: 2);
        using var registry = new DisplayRegistry(probe, Dispatcher.CurrentDispatcher, TimeProvider.System);
        int unreliable = 0;
        var frame = new DispatcherFrame();
        registry.Unreliable += () => unreliable++;
        registry.Updated += () => frame.Continue = false;
        for (int i = 0; i < 50; i++)
        {
            registry.Invalidate();
        }

        var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        timeout.Tick += (_, _) => frame.Continue = false;
        timeout.Start();
        Dispatcher.PushFrame(frame);
        timeout.Stop();

        Assert.Equal(2, unreliable);
        Assert.Equal(3, probe.Reads);
        Assert.Equal([A], registry.Current.Screens);
    });

    [Fact]
    public void Second_instance_only_signals_the_first()
    {
        string name = "Island.Test." + Guid.NewGuid().ToString("N");
        using var signalled = new ManualResetEventSlim();
        using (SingleInstance? first = SingleInstance.TryAcquire(name))
        {
            Assert.NotNull(first);
            first.OnShowSettings(signalled.Set);
            Assert.Null(SingleInstance.TryAcquire(name));
            Assert.True(signalled.Wait(TimeSpan.FromSeconds(5)));
        }

        using SingleInstance? afterExit = SingleInstance.TryAcquire(name);
        Assert.NotNull(afterExit);
    }

    private sealed class FlakyProbe(int failures) : IDisplayProbe
    {
        public int Reads { get; private set; }

        public ValueTask<Topology> ReadAsync(long generation, CancellationToken token) =>
            ++Reads <= failures
                ? ValueTask.FromException<Topology>(new InvalidOperationException("Simulated failure."))
                : ValueTask.FromResult(new Topology(generation, [A]));
    }

    [Fact]
    public void Disabled_display_loses_its_window_and_returns() => OnDispatcher(() =>
    {
        using var coordinator = new WindowCoordinator(IslandFeeds.Create(Hub()));
        Surface saved = A with { Identity = new DisplayIdentity("f", "m") };
        var id = new ProfileId(Guid.NewGuid());
        IslandSettings on = SettingsEditor.AddProfile(IslandSettings.Default, saved.Identity!, id, "Laptop");
        IslandSettings off = SettingsEditor.UpdateProfile(on, id, p => p with { Enabled = false });
        var topology = new Topology(1, [saved, B]);

        coordinator.Apply(DisplayPolicy.MatchProfiles(topology, on), on);
        Assert.Equal(2, coordinator.HostCount);
        coordinator.Apply(DisplayPolicy.MatchProfiles(topology, off), off);
        Assert.Equal(B.Id, Assert.Single(coordinator.Hosts).SurfaceId);
        coordinator.Apply(DisplayPolicy.MatchProfiles(topology, on), on);
        Assert.Equal(2, coordinator.HostCount);
    });

    [Fact]
    public void Fullscreen_lock_and_presentation_hide_the_right_islands() => OnDispatcher(() =>
    {
        using var coordinator = new WindowCoordinator(IslandFeeds.Create(Hub()));
        Apply(coordinator, A, B);
        Assert.Equal([false, false], Shown());
        coordinator.SetReliable(true);
        Assert.Equal([true, true], Shown());
        coordinator.SetOccupied(new HashSet<SurfaceId> { B.Id });
        Assert.Equal([true, false], Shown());
        coordinator.SetLocked(true);
        Assert.Equal([false, false], Shown());
        coordinator.SetLocked(false);
        Assert.Equal([true, false], Shown());
        coordinator.SetOccupied(new HashSet<SurfaceId>());
        coordinator.Apply(new Topology(2, [A, B]), IslandSettings.Default with { PresentationHidden = true });
        Assert.Equal([false, false], Shown());

        bool[] Shown() =>
            [.. new[] { A, B }.Select(s => coordinator.Hosts.Single(h => h.SurfaceId == s.Id).IsShown)];
    });

    [Fact]
    public void Generic_island_has_no_project_text_even_after_details_were_shown() => OnDispatcher(() =>
    {
        using TaskHub hub = Hub();
        var window = new IslandWindow();
        var task = new TaskReport(
            Guid.NewGuid(), Guid.NewGuid(), 1, TaskSource.Synthetic, "secret-project", TaskActivity.Test,
            TaskState.Failed, hub.Now, ExitCode: 1);
        Assert.Equal(ReduceResult.Accepted, hub.Report(task));
        TaskItem item = hub.Snapshot.Items[0];
        window.SetView(IslandView.Expanded);
        window.Show();
        window.SetTasks(hub, hub.Snapshot, PrivacyReason.None);
        window.SetAlert(CardPageTests.Alert(item), PrivacyLevel.Details, inline: true);
        window.UpdateLayout();
        Assert.Contains("secret-project", Texts(window));

        window.SetTasks(hub, hub.Snapshot, PrivacyReason.CountsOnly);
        window.SetAlert(CardPageTests.Alert(item), PrivacyLevel.Generic, inline: true);
        window.UpdateLayout();
        Assert.DoesNotContain("secret-project", Texts(window));
        window.Close();

        static string Texts(DependencyObject root)
        {
            var text = new System.Text.StringBuilder(AutomationProperties.GetName(root));
            text.Append((root as TextBlock)?.Text).Append((root as FrameworkElement)?.ToolTip);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                text.Append(Texts(VisualTreeHelper.GetChild(root, i)));
            }

            return text.ToString();
        }
    });

    [Fact]
    public void Source_window_is_rejected_after_its_window_closes() => OnDispatcher(() =>
    {
        var source = new HwndSource(new HwndSourceParameters("source"));
        SourceWindow? captured = SourceWindow.Capture(source.Handle);
        Assert.True(captured!.IsAlive);
        source.Dispose();
        Assert.False(captured.IsAlive);
        Assert.False(captured.Activate());
        Assert.Null(SourceWindow.Capture(0));
    });

    [Fact]
    public void Losing_a_shown_island_is_reported_once_after_reconciling() => OnDispatcher(() =>
    {
        using var coordinator = new WindowCoordinator(IslandFeeds.Create(Hub()));
        var lost = new List<(SurfaceId, int)>();
        coordinator.SurfaceLost += id => lost.Add((id, coordinator.HostCount));
        Apply(coordinator, A, B);
        coordinator.SetReliable(true);
        Apply(coordinator, A);
        Assert.Equal([(B.Id, 1)], lost);
    });

    [Fact]
    public void Taken_shortcut_is_reported_and_released() => OnDispatcher(() =>
    {
        using var first = new HwndSource(new HwndSourceParameters("a"));
        using var second = new HwndSource(new HwndSourceParameters("b"));
        Assert.True(Chord.TryParse("Ctrl+Alt+Shift+F23", out Chord? chord));
        using var owner = new HotKeys(first.Handle);
        using var other = new HotKeys(second.Handle);
        Assert.True(owner.Register(1, chord));
        Assert.False(other.Register(1, chord));
        Assert.True(owner.Register(1, null));
        Assert.True(other.Register(1, chord));
    });

    /// <summary>Details are allowed left of x = 900 only. Checks every position the window really takes.</summary>
    [Fact]
    public void Task_window_never_reaches_a_protected_area_with_details() => OnDispatcher(() =>
    {
        TaskHub hub = Hub();
        hub.SendTest(null);
        static PrivacyLevel Allowed(PixelRect b) => b.Right <= 900 ? PrivacyLevel.Details : PrivacyLevel.Generic;
        var window = new TaskWindow(hub) { ResolvePrivacy = Allowed, ShowActivated = false, ShowInTaskbar = false };
        nint handle = new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        int leaks = 0, moves = 0;
        System.Windows.Interop.HwndSource.FromHwnd(handle).AddHook((nint h, int message, nint w, nint l, ref bool handled) =>
        {
            if (message == 0x47) // WM_WINDOWPOSCHANGED, sent as soon as the new position is real.
            {
                moves++;
                leaks += window.Tasks.RowCount > 0 && Allowed(OverlayWindow.GetBounds(handle)!.Value) == PrivacyLevel.Generic ? 1 : 0;
            }

            return 0;
        });
        window.Moved += () => window.Refresh(Allowed(window.NativeBounds!.Value) == PrivacyLevel.Details ? PrivacyReason.None : PrivacyReason.CountsOnly);
        try
        {
            var home = new PixelRect(100, 100, 700, 500);
            OverlayWindow.Move(handle, home);
            window.Show();
            Wait(200);
            window.Refresh(PrivacyReason.None);
            Assert.Equal(1, window.Tasks.RowCount);

            foreach (PixelRect target in new PixelRect[]
            {
                new(500, 100, 1100, 500), // Straddles the boundary.
                new(1000, 100, 1600, 500), // Entirely on the protected side.
                new(100, 100, 1000, 500), // Grows into it.
            })
            {
                OverlayWindow.Move(handle, target);
                Assert.Equal(0, window.Tasks.RowCount); // Accessible names are gone at once.
                Assert.Equal(home, OverlayWindow.GetBounds(handle)); // And the window has not moved yet.
                Wait(400);
                Assert.Equal(target, OverlayWindow.GetBounds(handle));
                Assert.Equal(0, window.Tasks.RowCount);
                OverlayWindow.Move(handle, home);
                Wait(100);
                Assert.Equal(1, window.Tasks.RowCount); // Details return once fully back.
            }

            // A drag asks again and again. The last position wins, even if it is a safe one.
            OverlayWindow.Move(handle, new PixelRect(500, 100, 1100, 500));
            OverlayWindow.Move(handle, new PixelRect(200, 100, 800, 500));
            Wait(400);
            Assert.Equal(new PixelRect(200, 100, 800, 500), OverlayWindow.GetBounds(handle));
            Assert.Equal(1, window.Tasks.RowCount);
            Assert.Equal(0, leaks);
            Assert.True(moves > 6);
        }
        finally
        {
            window.Close();
        }
    });

    [Fact]
    public void Finished_history_costs_nothing_while_no_list_is_open() => OnDispatcher(() =>
    {
        TaskHub hub = Hub();
        for (int i = 0; i < 50; i++)
        {
            hub.SendTest(null);
        }

        Assert.False(hub.HasTimer); // Nothing active, so nothing can become stale.
        var window = new IslandWindow { ShowActivated = false, Left = 0, Top = 0, Width = 380, Height = 320 };
        window.SetTasks(hub, hub.Snapshot, PrivacyReason.None);
        window.Show();
        Assert.Equal(0, window.Tasks.RowCount);
        Assert.False(window.Tasks.HasTimer);

        window.SetView(IslandView.Expanded);
        window.SetTasks(hub, hub.Snapshot, PrivacyReason.None);
        Wait(50);
        Assert.Equal(50, window.Tasks.RowCount);
        Assert.True(window.Tasks.HasTimer); // Someone can see the ages now.

        window.SetView(IslandView.Compact);
        window.SetTasks(hub, hub.Snapshot, PrivacyReason.None);
        Assert.Equal(0, window.Tasks.RowCount);
        Assert.False(window.Tasks.HasTimer);
        window.Close();

        hub.Report(new TaskReport(
            Guid.NewGuid(), Guid.NewGuid(), 1, TaskSource.Synthetic, "example", TaskActivity.Build,
            TaskState.Running, hub.Now));
        Assert.True(hub.HasTimer);
        hub.Dispose();
    });

    [Theory]
    [InlineData(true, MotionMode.System, true)]
    [InlineData(false, MotionMode.System, false)] // Windows animation effects are off.
    [InlineData(true, MotionMode.Off, false)]
    public void Card_opens_and_closes_smoothly_only_where_motion_is_allowed(
        bool system, MotionMode mode, bool expected) => OnDispatcher(() =>
    {
        Func<bool> original = IslandHost.SystemAllowsMotion;
        IslandHost.SystemAllowsMotion = () => system;
        try
        {
            using var windows = new WindowCoordinator(IslandFeeds.Create(Hub()));
            windows.SetReliable(true);
            windows.Apply(new Topology(1, [A]), IslandSettings.Default with { Motion = mode });
            IslandHost host = windows.Hosts.Single();
            PixelRect compact = OverlayWindow.GetVisibleBounds(host.Handle)!.Value;
            PixelRect stage = OverlayWindow.GetBounds(host.Handle)!.Value;
            var window = (IslandWindow)HwndSource.FromHwnd(host.Handle).RootVisual;

            host.TrySetExpanded(true);
            PixelRect card = OverlayWindow.GetVisibleBounds(host.Handle)!.Value; // All of it may be drawn on.
            Assert.Equal(expected, host.IsMoving);
            List<double> widths = Play();
            PixelRect settled = OverlayWindow.GetVisibleBounds(host.Handle)!.Value;
            Assert.True(card.Left <= settled.Left && card.Top <= settled.Top && card.Right >= settled.Right && card.Bottom >= settled.Bottom);
            Assert.Equal(expected, card != settled); // The spring needs a little more room than the card.
            Assert.Equal(widths.Order(), widths); // Never jumps back.
            Assert.All(widths, w => Assert.True(w <= stage.Width * 96.0 / OverlayWindow.GetDpi(host.Handle) + 0.01)); // Nor leaves the window.
            Assert.Equal(expected, widths.Count > 2);

            host.TrySetExpanded(false);
            Assert.Equal(0, window.Tasks.RowCount); // Rows go at once, not at the end of the motion.
            Assert.Equal(expected, host.IsMoving);
            Play();
            Assert.Equal(compact, OverlayWindow.GetVisibleBounds(host.Handle));
            Assert.Equal(stage, OverlayWindow.GetBounds(host.Handle)); // Resizing the window would flash.
            Assert.False(window.HasAnimatedProperties); // Nothing keeps rendering at rest.

            if (expected)
            {
                host.TrySetExpanded(true);
                while (host.IsMoving && window.ShapeBounds.Width < 200)
                {
                    PumpOnce();
                }

                double reached = window.ShapeBounds.Width;
                host.TrySetExpanded(false); // The pointer left halfway: turn back from here.
                Assert.InRange(window.ShapeBounds.Width, reached - 1, reached + 1);
                host.SetVisible(false);
                Assert.False(host.IsMoving);
            }

            List<double> Play()
            {
                var widths = new List<double>();
                long started = Environment.TickCount64;
                while (host.IsMoving && Environment.TickCount64 - started < 5000)
                {
                    widths.Add(window.ShapeBounds.Width);
                    PumpOnce();
                }

                Assert.False(host.IsMoving);
                return widths;
            }

            static void PumpOnce()
            {
                Thread.Sleep(2);
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            }
        }
        finally
        {
            IslandHost.SystemAllowsMotion = original;
        }
    });

    [Fact]
    public void Empty_trusted_list_offers_a_test_and_setup_and_a_restricted_one_does_not() => OnDispatcher(() =>
    {
        using TaskHub hub = Hub();
        var window = new TaskWindow(hub);
        int tests = 0, setups = 0;
        window.TestRequested += () => tests++;
        window.IntegrationsRequested += () => setups++;
        window.Refresh(PrivacyReason.CountsOnly);
        Assert.Equal(Visibility.Collapsed, window.Tasks.Empty.Visibility);
        window.Refresh(PrivacyReason.None);
        Assert.Equal(Visibility.Visible, window.Tasks.Empty.Visibility);
        window.Tasks.TestButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        window.Tasks.IntegrationsButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal((1, 1), (tests, setups));

        hub.SendTest(null);
        hub.SendTest(null);
        window.Refresh(PrivacyReason.None);
        Assert.Equal(Visibility.Collapsed, window.Tasks.Empty.Visibility);
        Assert.Equal(["Needs review", ""], Headers());
        hub.MarkRead(hub.Snapshot.Items[0].Key);
        window.Refresh(PrivacyReason.None);
        Assert.Equal(["Needs review", "Recent"], Headers()); // A failure someone has read needs nothing more.
        window.Close();

        string[] Headers() => [.. window.Tasks.List.Items.Cast<TaskRow>().Select(r => r.Header)];
    });

    [Fact]
    public void Screen_filter_uses_only_verified_sources_and_never_loses_a_task() => OnDispatcher(() =>
    {
        using TaskHub hub = Hub();
        var origin = new HwndSource(new HwndSourceParameters("source") { PositionX = 10, PositionY = 10 });
        SourceWindow source = SourceWindow.Capture(origin.Handle)!;
        PixelRect here = source.Monitor!.Value;
        var elsewhere = new PixelRect(here.Left - 5000, 0, here.Left - 4000, 1000);
        hub.SendTest(source);
        hub.SendTest(null);
        var window = new TaskWindow(hub);
        PixelRect screen = here;
        window.Moved += Refresh;
        Refresh();
        Assert.Equal(2, window.Tasks.RowCount);
        TaskRow[] rows = [.. window.Tasks.List.Items.Cast<TaskRow>()];
        Assert.Single(rows, r => r.Detail.Contains("Unassigned") && r.Detail.Contains("Review in original tool"));
        Assert.Single(rows, r => !r.Detail.Contains("Unassigned") && r.OpenVisibility == Visibility.Visible);

        window.ThisScreen.IsChecked = true;
        Assert.Equal(1, window.Tasks.RowCount);
        window.ReadAllButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(1, hub.Snapshot.Status.Unread); // The hidden task is still unread.

        screen = elsewhere;
        Refresh();
        Assert.Equal(0, window.Tasks.RowCount);
        Assert.Equal(Visibility.Visible, window.Tasks.Filtered.Visibility);
        Assert.Equal(Visibility.Collapsed, window.Tasks.Empty.Visibility); // Filtered is not the same as empty.
        window.Refresh(PrivacyReason.CountsOnly, screen: elsewhere);
        Assert.Equal(Visibility.Collapsed, window.Tasks.Filtered.Visibility);
        Assert.Equal(Visibility.Collapsed, window.Filter.Visibility);

        origin.Dispose(); // Its display disconnected or it closed: the task stays, without an origin.
        window.AllScreens.IsChecked = true;
        Refresh();
        Assert.Equal(2, window.Tasks.RowCount);
        Assert.All(window.Tasks.List.Items.Cast<TaskRow>(), r => Assert.Contains("Unassigned", r.Detail));
        window.Close();

        void Refresh() => window.Refresh(PrivacyReason.None, screen: screen);
    });

    [Fact]
    public void New_results_and_changed_groups_keep_focus_and_scroll_position() => OnDispatcher(() =>
    {
        using TaskHub hub = Hub();
        for (int i = 0; i < 12; i++)
        {
            hub.SendTest(null);
        }

        var window = new TaskWindow(hub) { Width = 420, Height = 320, WindowStyle = WindowStyle.ToolWindow };
        hub.Changed += _ => window.Refresh(PrivacyReason.None);
        window.Refresh(PrivacyReason.None);
        window.Show();
        window.Activate();
        window.UpdateLayout();
        var scroll = (ScrollViewer)((StackPanel)((FrameworkElement)window.Tasks).Parent).Parent;
        TaskKey key = ((TaskRow)window.Tasks.List.Items[6]!).Key;
        Button read = Buttons(window.Tasks).Single(b => b.DataContext is TaskRow r && r.Key == key && (string)b.Tag == "Read");
        Assert.True(read.Focus());
        window.UpdateLayout();
        double before = scroll.VerticalOffset;
        Assert.True(before > 0);

        hub.MarkRead(((TaskRow)window.Tasks.List.Items[11]!).Key); // Another row changes group.
        window.UpdateLayout();
        Assert.Equal(key, Focused().Key);
        Assert.Equal(before, scroll.VerticalOffset, 1.0);

        read.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); // This row moves, and its button goes away.
        window.UpdateLayout();
        Assert.Equal(key, Focused().Key);
        Assert.Equal("Dismiss", ((Button)System.Windows.Input.Keyboard.FocusedElement).Tag);
        window.Close();

        static TaskRow Focused() =>
            Assert.IsType<TaskRow>(Assert.IsType<Button>(System.Windows.Input.Keyboard.FocusedElement).DataContext);

        static IEnumerable<Button> Buttons(DependencyObject root) =>
            Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root)).Select(i => VisualTreeHelper.GetChild(root, i))
                .SelectMany(c => c is Button b ? [b] : Buttons(c));
    });

    [Fact]
    public void A_strip_never_expands_and_its_button_stays_in_place_during_a_result() => OnDispatcher(() =>
    {
        using TaskHub hub = Hub();
        using var windows = new WindowCoordinator(IslandFeeds.Create(hub));
        List<SurfaceId> requests = [];
        windows.TaskWindowRequested += screen => requests.Add(screen.Id);
        var topology = new Topology(1, [A, B]);
        windows.SetReliable(true);
        windows.Apply(topology, IslandSettings.Default with { Shape = IslandShape.TaskStrip });
        Assert.Equal(2, windows.HostCount);
        IslandHost host = windows.Hosts.Single(h => h.SurfaceId == B.Id);
        var window = (IslandWindow)HwndSource.FromHwnd(host.Handle).RootVisual;
        window.UpdateLayout();
        Assert.True(window.Strip.IsVisible);
        Assert.False(window.Compact.IsVisible);
        Assert.False(host.TrySetExpanded(true));
        Assert.Empty(requests);
        Assert.Equal("Tasks, 0 unread", AutomationProperties.GetName(window.OpenBoard));
        window.OpenBoard.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal([B.Id], requests);

        Point position = window.OpenBoard.TranslatePoint(default, window);
        Rect shape = window.ShapeBounds;
        hub.SendTest(null);
        windows.Refresh();
        host.ShowAlert(CardPageTests.Alert(hub.Snapshot.Items.Single()), false, () => { });
        window.UpdateLayout();
        Assert.Equal(shape, window.ShapeBounds);
        Assert.Equal(position, window.OpenBoard.TranslatePoint(default, window));
        Assert.True(window.StripAlert.IsVisible);
        Assert.False(window.Banner.IsVisible);
        Assert.Equal("1", window.StripUnread.Text);
        Assert.Equal("Review 1", window.ReviewLabel.Text);
        Assert.DoesNotContain("example", window.StripAlert.Text);
        Assert.False(window.Tasks.HasTimer);
        Assert.Equal(0, window.Tasks.RowCount);
        Assert.Equal(1, hub.Snapshot.Status.Unread);
        host.HideAlert();
        Assert.True(window.StripCounts.IsVisible);

        windows.Apply(topology, IslandSettings.Default with { Shape = IslandShape.Attached, Motion = MotionMode.Off });
        Assert.False(window.Strip.IsVisible);
        Assert.True(host.TrySetExpanded(true));
        Assert.True(window.BoardButton.IsVisible);
        window.BoardButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal([B.Id, B.Id], requests);
        Assert.Equal(1, hub.Snapshot.Status.Unread);
    });

    [Fact]
    public void Restricted_task_window_offers_no_way_to_act_on_tasks() => OnDispatcher(() =>
    {
        using TaskHub hub = Hub();
        hub.SendTest(null);
        var window = new TaskWindow(hub);
        window.Refresh(PrivacyReason.CountsOnly, offersPersonal: true, displayNumber: 2);
        Assert.Equal("Tasks · Display 2", window.Summary.Text);
        Assert.Equal("1 unread", window.Chips.OtherText.Text);
        Assert.Equal(Visibility.Visible, window.Tasks.ChooseButton.Visibility);
        Assert.Equal(Visibility.Collapsed, window.SettingsButton.Visibility);
        Assert.Equal(Visibility.Collapsed, window.ReadAllButton.Visibility);
        Assert.Equal(0, window.Tasks.RowCount);
        Assert.Equal(PrivacyText.Message(PrivacyReason.CountsOnly), window.Tasks.Reason.Text);
        window.Refresh(PrivacyReason.None);
        Assert.Equal(Visibility.Visible, window.ReadAllButton.Visibility);
        Assert.Equal(1, window.Tasks.RowCount);
        window.Close();
    });

    [Fact]
    public void Counts_card_is_short_and_leads_to_settings_for_its_display() => OnDispatcher(() =>
    {
        Surface saved = A with { Identity = new DisplayIdentity("f", "m") };
        Surface other = B with { Identity = new DisplayIdentity("g", "n") }; // Recognised but never saved.
        var id = new ProfileId(Guid.NewGuid());
        IslandSettings settings = SettingsEditor.UpdateProfile(
            SettingsEditor.AddProfile(IslandSettings.Default, saved.Identity!, id, "Laptop"), id,
            p => p with { Overrides = p.Overrides with { Privacy = PrivacyLevel.Details } });
        using var windows = new WindowCoordinator(IslandFeeds.Create(Hub()));
        SurfaceId? requested = null;
        windows.SettingsRequested += surface => requested = surface;
        windows.SetReliable(true);
        windows.Apply(DisplayPolicy.MatchProfiles(new Topology(1, [saved, other]), settings), settings);

        IslandHost details = windows.Hosts.Single(h => h.SurfaceId == saved.Id), counts = windows.Hosts.Single(h => h.SurfaceId == B.Id);
        Assert.True(details.TrySetExpanded(true));
        Assert.True(counts.TrySetExpanded(true));
        long full = Height(details);
        CardPageTests.Fits(details);
        CardPageTests.Fits(counts); // Room to offer the personal display.
        Assert.Null(Button(details));

        Button button = Button(counts)!;
        Assert.True(button.TransformToAncestor(Root(counts)).Transform(new Point(0, button.ActualHeight)).Y <= Height(counts) - 15);
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(B.Id, requested);

        var card = (IslandWindow)Root(counts);
        Assert.Equal(PrivacyText.Message(PrivacyReason.Unsaved), card.Tasks.Reason.Text);
        SurfaceId? asked = null;
        windows.PersonalRequested += surface => asked = surface;
        Assert.True(card.Tasks.PersonalButton.IsVisible);
        Assert.False(((IslandWindow)Root(details)).Tasks.PersonalButton.IsVisible);
        card.Tasks.PersonalButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(B.Id, asked);

        windows.SetOccupied(new HashSet<SurfaceId> { saved.Id });
        Assert.Null(windows.FindPersonal(B.Id));
        Assert.False(card.Tasks.PersonalButton.IsVisible);
        windows.SetOccupied(new HashSet<SurfaceId>());
        Assert.Equal(saved.Id, windows.FindPersonal(B.Id)?.Id);

        windows.SetRedacted(true); // Details are withheld, so this card shrinks too.
        CardPageTests.Fits(details);
        Assert.False(card.Tasks.PersonalButton.IsVisible); // Nothing is trusted until a scan confirms it.
        Assert.Equal(PrivacyText.Message(PrivacyReason.Unverified), card.Tasks.Reason.Text);
        windows.SetRedacted(false);
        Assert.Equal(full, Height(details));

        windows.Apply(DisplayPolicy.MatchProfiles(new Topology(2, [other]), settings), settings);
        Assert.False(card.Tasks.PersonalButton.IsVisible); // The personal display is gone.
        CardPageTests.Fits(counts);

        // Each window converts with the DPI of the real monitor it is on.
        static long Height(IslandHost h) =>
            (long)Math.Round(((IslandWindow)HwndSource.FromHwnd(h.Handle).RootVisual).Destination.Height);

        static Visual Root(IslandHost h) => System.Windows.Interop.HwndSource.FromHwnd(h.Handle).RootVisual;

        static Button? Button(IslandHost h)
        {
            var window = (IslandWindow)Root(h);
            window.UpdateLayout();
            return window.Tasks.ChooseButton.IsVisible ? window.Tasks.ChooseButton : null;
        }
    });

    [Fact]
    public void Incomplete_scan_is_used_and_retried_a_limited_number_of_times() => OnDispatcher(() =>
    {
        foreach ((int incomplete, int reads) in new[] { (2, 3), (99, 4) })
        {
            var probe = new IncompleteProbe(incomplete);
            using var registry = new DisplayRegistry(probe, Dispatcher.CurrentDispatcher, TimeProvider.System);
            int updates = 0;
            registry.Updated += () => updates++;
            registry.Invalidate();
            Wait(2600);
            Assert.Equal((reads, reads), (probe.Reads, updates));
            Assert.Equal(incomplete == 2, registry.Current.Complete);
            Assert.False(registry.IsPending);
        }
    });

    private sealed class IncompleteProbe(int incomplete) : IDisplayProbe
    {
        public int Reads { get; private set; }

        public ValueTask<Topology> ReadAsync(long generation, CancellationToken token) =>
            ValueTask.FromResult(new Topology(generation, [A]) { Complete = ++Reads > incomplete });
    }

    private static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => frame.Continue = false;
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    [Fact]
    public void Claude_status_reflects_received_signals_only_while_enabled() => OnDispatcher(() =>
    {
        string prefix = "Test" + Guid.NewGuid().ToString("N");
        using var hub = new TaskHub(TimeProvider.System, Dispatcher.CurrentDispatcher);
        using var service = new IntegrationService(hub, Dispatcher.CurrentDispatcher, prefix);
        Assert.Contains("off", service.ClaudeStatus);
        service.Apply(new Island.Core.Settings.IntegrationSettings { ClaudeCode = true });
        Assert.False(service.HasProblem);
        Assert.Contains("nothing received", service.ClaudeStatus);

        int raised = 0;
        service.Received += () => raised++;
        Assert.Contains("ready to receive", Test(service)); // And it leaves no trace of a tool or a task.
        Assert.Contains("nothing received", service.ClaudeStatus);
        Assert.Empty(hub.Snapshot.Items);
        Assert.Equal(0, raised);
        Assert.Equal(StatusResult.Disabled, Send(TaskSource.Codex));
        Assert.Contains("nothing received", service.ClaudeStatus);
        Assert.Equal(StatusResult.Accepted, Send(TaskSource.ClaudeCode));
        Assert.Contains("Last status received", service.ClaudeStatus);
        Assert.Equal(1, raised);
        Assert.Single(hub.Snapshot.Items);

        service.Apply(new Island.Core.Settings.IntegrationSettings());
        Assert.Contains("off", service.ClaudeStatus);
        Assert.Contains("Turn on", Test(service));

        // An earlier period must not make this one look connected.
        service.Apply(new Island.Core.Settings.IntegrationSettings { ClaudeCode = true });
        Assert.Contains("nothing received", service.ClaudeStatus);
        Assert.Equal(StatusResult.Accepted, Send(TaskSource.ClaudeCode));
        Assert.Contains("Last status received", service.ClaudeStatus);

        // A receiver whose name is taken must not look connected either.
        using LocalReceiver taken = LocalReceiver.TryStart(prefix + "XAgent", (p, _, _) => Task.FromResult(p.ToArray()))!;
        using var blocked = new IntegrationService(hub, Dispatcher.CurrentDispatcher, prefix + "X");
        blocked.Apply(new Island.Core.Settings.IntegrationSettings { ClaudeCode = true });
        Assert.Contains("not available", blocked.ClaudeStatus);
        Assert.Contains("could not start", Test(blocked));

        static string Test(IntegrationService tested)
        {
            Task<string> result = tested.TestAsync();
            var frame = new DispatcherFrame();
            _ = result.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            return result.Result;
        }

        StatusResult? Send(TaskSource provider)
        {
            byte[] payload = AgentProtocol.Write(new AgentSignal(provider, AgentProtocol.Key("s"), null, AgentEvent.Started));
            Task<byte[]?> sending = Task.Run(() => LocalSender.SendAsync(prefix + "Agent", payload));
            var frame = new DispatcherFrame();
            _ = sending.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            return sending.Result is { } reply ? StatusProtocol.ReadReply(reply)?.Result : null;
        }
    });

    [Fact]
    public void Settings_window_builds_for_saved_and_unsaved_displays() => OnDispatcher(() =>
    {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "IslandTests-" + Guid.NewGuid().ToString("N"));
        using var service = new SettingsService(new SettingsStore(directory), Dispatcher.CurrentDispatcher);
        var window = new SettingsWindow(service);
        window.Update(new Topology(1, [A, B]), "Notice");
        window.Update(Topology.Empty, null);
        int tests = 0;
        window.ConnectionTestRequested += () => tests++;
        window.TestConnection.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(1, tests);
        window.ShowIntegrationStatus("build", "claude");
        Assert.Equal(("build", "claude"), (window.BuildStatus.Text, window.ClaudeStatus.Text));
        window.Close();
        Assert.False(System.IO.Directory.Exists(directory)); // Viewing settings must not write them.
    });

    [Fact]
    public void Settings_for_a_display_open_with_its_controls_in_view() => OnDispatcher(() =>
    {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "IslandTests-" + Guid.NewGuid().ToString("N"));
        using var service = new SettingsService(new SettingsStore(directory), Dispatcher.CurrentDispatcher);
        var window = new SettingsWindow(service);
        window.Update(new Topology(1, [A, B with { Identity = new DisplayIdentity("g", "n") }]), "Notice");
        window.Show();
        window.ShowIntegrations();
        Wait(200);
        Assert.True(InView(window.BuildCli));
        Viewer(window.DisplayTitle).ScrollToEnd();
        Wait(100);
        Assert.False(InView(window.DisplayTitle));

        window.Select(B.Id);
        Wait(200);
        Assert.StartsWith("Display 2", window.DisplayTitle.Text);
        Assert.True(InView(window.DisplayTitle));
        Assert.True(InView(window.NewLabel));
        window.Close();

        static ScrollViewer Viewer(DependencyObject element)
        {
            while (element is not ScrollViewer)
            {
                element = VisualTreeHelper.GetParent(element);
            }

            return (ScrollViewer)element;
        }

        static bool InView(FrameworkElement element)
        {
            ScrollViewer scroll = Viewer(element);
            double top = element.TransformToAncestor(scroll).Transform(default).Y;
            return top >= 0 && top + element.ActualHeight <= scroll.ViewportHeight;
        }
    });

    [Fact]
    public void Settings_respond_to_assistive_technology_toggles() => OnDispatcher(() =>
    {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "IslandTests-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var service = new SettingsService(new SettingsStore(directory), Dispatcher.CurrentDispatcher);
            var window = new SettingsWindow(service);
            window.Update(new Topology(1, [A, B]), null);
            window.Diagram.Measure(new Size(400, 170));
            window.Diagram.Arrange(new Rect(0, 0, 400, 170));
            window.Update(new Topology(1, [A, B]), null);

            Toggle(window.Sound);
            Assert.True(service.Current.SoundEnabled);
            Assert.StartsWith("Display 1", window.DisplayTitle.Text);
            Toggle(window.Diagram.Children.OfType<ToggleButton>().ElementAt(1));
            Assert.StartsWith("Display 2", window.DisplayTitle.Text);
            Toggle(window.Diagram.Children.OfType<ToggleButton>().ElementAt(1));
            Assert.StartsWith("Display 2", window.DisplayTitle.Text);
            Assert.Single(window.Diagram.Children.OfType<ToggleButton>(), b => b.IsChecked == true);
            window.Close();
        }
        finally
        {
            if (System.IO.Directory.Exists(directory))
            {
                System.IO.Directory.Delete(directory, recursive: true);
            }
        }

        static void Toggle(ToggleButton button) =>
            ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Toggle)).Toggle();
    });

    private static TaskHub Hub() => new(TimeProvider.System, Dispatcher.CurrentDispatcher);

    [Fact]
    public void Song_details_and_controls_follow_each_display() => OnDispatcher(() =>
    {
        Surface saved = A with { Identity = new DisplayIdentity("f", "m") };
        var id = new ProfileId(Guid.NewGuid());
        IslandSettings settings = SettingsEditor.UpdateProfile(
            SettingsEditor.AddProfile(IslandSettings.Default, saved.Identity!, id, "Laptop"), id,
            p => p with { Overrides = p.Overrides with { Privacy = PrivacyLevel.Details } });
        var media = new MediaHub(TimeProvider.System);
        var sent = new List<(MediaCommand, TimeSpan)>();
        media.Requested += (c, t) => sent.Add((c, t));
        using var windows = new WindowCoordinator(IslandFeeds.Create(Hub(), media));
        media.Changed += windows.Refresh;
        windows.SetReliable(true);
        windows.Apply(DisplayPolicy.MatchProfiles(new Topology(1, [saved, B]), settings), settings);
        IslandHost details = windows.Hosts.Single(h => h.SurfaceId == saved.Id), counts = windows.Hosts.Single(h => h.SurfaceId == B.Id);
        IslandWindow open = Root(details), closed = Root(counts);

        var song = new NowPlaying(
            "secret-song", "secret-artist", true, true, true, false, true,
            TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(200), media.Now);
        media.Publish(song, null);
        Assert.Equal("secret-song", open.Summary.Text);
        Assert.DoesNotContain("secret", AllText(closed));
        Assert.False(open.Media.IsTicking); // Nothing moves while the card is shut.

        details.TrySetExpanded(true);
        counts.TrySetExpanded(true);
        Assert.Equal((CardPage.Music, CardPage.Music), (details.Page, counts.Page)); // No task needs a look.
        CardPageTests.Fits(details);
        CardPageTests.Fits(counts);
        Assert.True(Height(counts) < Height(details)); // Only the buttons.
        open.UpdateLayout();
        closed.UpdateLayout();
        Assert.Contains("secret-artist", AllText(open));
        Assert.DoesNotContain("secret", AllText(closed));
        Assert.True(open.Media.IsTicking);
        Assert.False(closed.Media.IsTicking);

        Assert.False(open.Media.Next.IsEnabled);
        Click(closed.Media.Toggle); // The controls work without the details.
        Click(open.Media.Previous);
        open.Media.Seek.Value = 90;
        Assert.Equal(
            [(MediaCommand.Toggle, TimeSpan.Zero), (MediaCommand.Previous, TimeSpan.Zero), (MediaCommand.Seek, TimeSpan.FromSeconds(90))], sent);

        windows.SetRedacted(true);
        open.UpdateLayout();
        Assert.DoesNotContain("secret", AllText(open));
        windows.SetRedacted(false);

        media.Publish(song with { Playing = false }, null);
        Assert.False(open.Media.IsTicking);
        media.Publish(null, null);
        CardPageTests.Fits(details);
        Assert.False(open.Media.IsVisible);
        Assert.DoesNotContain("secret", AllText(open));

        static IslandWindow Root(IslandHost h) => (IslandWindow)HwndSource.FromHwnd(h.Handle).RootVisual;

        static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        static long Height(IslandHost h) =>
            (long)Math.Round(((IslandWindow)HwndSource.FromHwnd(h.Handle).RootVisual).Destination.Height);

        static string AllText(DependencyObject root)
        {
            string text = AutomationProperties.GetName(root) + (root as TextBlock)?.Text + (root as FrameworkElement)?.ToolTip;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                text += AllText(VisualTreeHelper.GetChild(root, i));
            }

            return text;
        }
    });

    private static void Apply(WindowCoordinator coordinator, params Surface[] screens) =>
        coordinator.Apply(new Topology(1, screens), IslandSettings.Default);

    private static Surface Screen(int left)
    {
        var bounds = new PixelRect(left, 0, left + 1920, 1080);
        return new Surface(new SurfaceId(Guid.NewGuid()), null, bounds, bounds, 96, left == 0, false, false);
    }

    private static void OnDispatcher(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            failure = Record.Exception(test);
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The dispatcher test timed out.");
        if (failure is not null)
        {
            throw new Xunit.Sdk.XunitException(failure.ToString());
        }
    }
}
