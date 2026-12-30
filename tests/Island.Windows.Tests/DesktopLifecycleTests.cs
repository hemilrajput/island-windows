using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Desktop;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Windows.Tests;

/// <summary>
/// Real HWNDs on an STA dispatcher, kept hidden. The test host has its own DPI context, so these
/// cover lifetime only; mixed-DPI placement must be checked against the real executable.
/// </summary>
public class DesktopLifecycleTests
{
    private static readonly Surface A = Screen(0);
    private static readonly Surface B = Screen(1920);

    [Fact]
    public void Fifty_reconnects_leave_no_orphan_windows() => OnDispatcher(() =>
    {
        var tracker = new TopologyTracker();
        var coordinator = new WindowCoordinator();
        Apply(coordinator, tracker, A);
        nint survivor = Assert.Single(coordinator.Hosts).Handle;

        for (int i = 0; i < 50; i++)
        {
            Apply(coordinator, tracker, A, B);
            nint departed = coordinator.Hosts.Single(h => h.Handle != survivor).Handle;
            Apply(coordinator, tracker, A);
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
        var tracker = new TopologyTracker();
        using var coordinator = new WindowCoordinator();
        Apply(coordinator, tracker, A, B);
        nint[] before = [.. coordinator.Hosts.Select(h => h.Handle).Order()];
        Apply(coordinator, tracker, B, A);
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
        registry.Updated += (_, _) => frame.Continue = false;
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

    private static void Apply(WindowCoordinator coordinator, TopologyTracker tracker, params Surface[] screens)
    {
        Assert.True(tracker.TryAccept(new Topology(tracker.Invalidate(), screens), out TopologyDiff? diff));
        coordinator.Apply(diff!);
    }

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
