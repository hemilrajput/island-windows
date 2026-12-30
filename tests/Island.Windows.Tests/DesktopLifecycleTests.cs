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
public class DesktopLifecycleTests
{
    private static readonly Surface A = Screen(0);
    private static readonly Surface B = Screen(1920);

    [Fact]
    public void Fifty_reconnects_leave_no_orphan_windows() => OnDispatcher(() =>
    {
        var coordinator = new WindowCoordinator(Hub());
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
        using var windows = new WindowCoordinator(hub);
        long generation = 0;
        windows.SetReliable(shown);
        Reconnect(5); // Fill the framework's own caches first.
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
        using var coordinator = new WindowCoordinator(Hub());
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
        using var coordinator = new WindowCoordinator(Hub());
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
        using var coordinator = new WindowCoordinator(Hub());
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
        window.SetTasks(hub, hub.Snapshot, PrivacyLevel.Details);
        window.SetAlert(item, PrivacyLevel.Details, inline: true);
        window.UpdateLayout();
        Assert.Contains("secret-project", Texts(window));

        window.SetTasks(hub, hub.Snapshot, PrivacyLevel.Generic);
        window.SetAlert(item, PrivacyLevel.Generic, inline: true);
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
        using var coordinator = new WindowCoordinator(Hub());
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
        Assert.Equal(StatusResult.Disabled, Send(TaskSource.Codex));
        Assert.Contains("nothing received", service.ClaudeStatus);
        Assert.Equal(StatusResult.Accepted, Send(TaskSource.ClaudeCode));
        Assert.Contains("connected", service.ClaudeStatus);
        Assert.Equal(1, raised);
        Assert.Single(hub.Snapshot.Items);

        service.Apply(new Island.Core.Settings.IntegrationSettings());
        Assert.Contains("off", service.ClaudeStatus);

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
        window.Close();
        Assert.False(System.IO.Directory.Exists(directory)); // Viewing settings must not write them.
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
