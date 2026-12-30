using System.Windows.Interop;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;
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
        var coordinator = new WindowCoordinator();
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

    [Fact]
    public void Reapplying_a_snapshot_keeps_the_same_windows() => OnDispatcher(() =>
    {
        using var coordinator = new WindowCoordinator();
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
        using var coordinator = new WindowCoordinator();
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
        using var coordinator = new WindowCoordinator();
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
