using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using Island.Core.Controls;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Media;
using Island.Core.Settings;
using Island.Desktop;
using Island.Windows.Audio;
using Island.Windows.Displays;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Windows.Tests;

[Collection("Windows")] // WPF cannot load pages on several threads at once, so these classes take turns.
public class ControlsTests
{
    [Fact]
    public void Controls_page_connects_only_while_open_and_follows_outside_changes() => Run(() =>
    {
        var pc = new FakePc();
        ControlsHub hub = pc.Hub();
        using WindowCoordinator windows = Show(hub, out IslandHost host, out IslandWindow window);
        host.TrySetExpanded(true);
        Assert.False(window.ControlsButton.IsVisible); // Off until turned on in Settings.
        long tasksHeight = Height(host);
        hub.Apply(true);
        Assert.True(window.ControlsButton.IsVisible);
        Assert.Equal(0, pc.Open);

        Click(window.ControlsButton);
        WaitFor(() => hub.Brightness is not null && hub.Radios.Wifi == RadioStatus.On);
        window.UpdateLayout();
        Assert.Equal(4, pc.Open);
        Assert.False(window.Tasks.IsVisible);
        CardPageTests.Fits(host);
        Assert.Equal(40, window.Controls.VolumeSlider.Value);
        Assert.Equal(70, window.Controls.BrightnessSlider.Value);
        Assert.True(window.Controls.WifiButton.IsVisible);
        Assert.False(window.Controls.BluetoothButton.IsVisible); // This PC has none.

        pc.Volume.Set(new VolumeState(55, false));
        pc.Brightness.Report(20);
        pc.Radios.Set(new RadioStates(RadioStatus.Off, RadioStatus.Missing));
        pc.Plans.Active = 1;
        pc.Plans.Raise();
        WaitFor(() => window.Controls.VolumeSlider.Value == 55 && window.Controls.BrightnessSlider.Value == 20
            && hub.Radios.Wifi == RadioStatus.Off && hub.Plans[1].Active);
        Assert.Empty(pc.Volume.Sent); // Showing a level must never write it back.
        Assert.Empty(pc.Brightness.Written);

        host.TrySetExpanded(false);
        WaitFor(() => pc.Open == 0);
        host.TrySetExpanded(true);
        window.UpdateLayout();
        Assert.True(window.Tasks.IsVisible); // Opens on tasks again.
        Assert.Equal(tasksHeight, Height(host));
        CardPageTests.Fits(host);
    });

    [Fact]
    public void Music_page_has_the_volume_and_leaves_everything_else_alone() => Run(() =>
    {
        var pc = new FakePc();
        ControlsHub hub = pc.Hub();
        var media = new MediaHub(TimeProvider.System);
        using WindowCoordinator windows = Show(hub, out IslandHost host, out IslandWindow window, media);
        media.Publish(new NowPlaying("a", "b", true, true, true, true, true, TimeSpan.Zero, TimeSpan.FromMinutes(3), media.Now), null);
        host.TrySetExpanded(true);
        Assert.True(window.Media.IsVisible);
        Assert.False(window.Media.VolumePart.IsVisible); // Quick controls are off.
        hub.Apply(true);
        window.UpdateLayout();
        Assert.True(window.Media.VolumePart.IsVisible);
        Assert.Equal((1, 40), (pc.Open, (int)window.Media.VolumeSlider.Value)); // No brightness, radios or plans.
        pc.Volume.Set(new VolumeState(55, false));
        WaitFor(() => window.Media.VolumeSlider.Value == 55);
        Assert.Empty(pc.Volume.Sent);
        window.Media.VolumeSlider.Value = 30;
        Assert.Equal([30], pc.Volume.Sent);
        Click(window.Media.VolumeButton);
        WaitFor(() => hub.Volume!.Muted && AutomationProperties.GetName(window.Media.VolumeButton) == "Unmute sound");

        Click(window.ControlsButton);
        WaitFor(() => pc.Open == 4);
        Click(window.MusicButton);
        WaitFor(() => pc.Open == 1);
        host.TrySetExpanded(false);
        WaitFor(() => pc.Open == 0);
    });

    [Fact]
    public void Each_control_sends_one_clear_request() => Run(() =>
    {
        var pc = new FakePc();
        ControlsHub hub = pc.Hub();
        var pages = new List<WindowsPage>();
        hub.PageRequested += pages.Add;
        hub.Apply(true);
        using WindowCoordinator windows = Show(hub, out IslandHost host, out IslandWindow window);
        host.TrySetExpanded(true);
        Click(window.ControlsButton);
        WaitFor(() => hub.Brightness is not null && hub.Radios.Wifi == RadioStatus.On);
        ControlsView view = window.Controls;

        view.VolumeSlider.Value = 30;
        Assert.Equal([30], pc.Volume.Sent);
        Click(view.VolumeButton);
        WaitFor(() => hub.Volume!.Muted);
        view.VolumeSlider.Value = 35; // Moving the slider turns the sound back on.
        WaitFor(() => hub.Volume is { Muted: false, Percent: 35 });

        view.BrightnessSlider.Value = 50;
        WaitFor(() => pc.Brightness.Written.LastOrDefault() == 50);
        Click(view.WifiButton);
        WaitFor(() => hub.Radios.Wifi == RadioStatus.Off);
        Click(view.PlanButton);
        WaitFor(() => hub.Plans[1].Active);
        hub.OpenPage(WindowsPage.Sound);
        Assert.Equal([WindowsPage.Sound], pages);

        hub.Apply(false); // Turned off in Settings while the page is open.
        WaitFor(() => pc.Open == 0);
        window.UpdateLayout();
        Assert.True(window.Tasks.IsVisible);
        Assert.False(window.ControlsButton.IsVisible);
    });

    [Fact]
    public void Power_mode_shows_what_windows_uses_and_changes_with_one_click() => Run(() =>
    {
        var pc = new FakePc { Modes = new FakeModes() };
        ControlsHub hub = pc.Hub();
        hub.Apply(true);
        using WindowCoordinator windows = Show(hub, out IslandHost host, out IslandWindow window);
        host.TrySetExpanded(true);
        Click(window.ControlsButton);
        window.UpdateLayout();
        GlyphButton[] choices = [.. window.Controls.Modes.Children.Cast<GlyphButton>()];
        Assert.True(window.Controls.ModeRow.IsVisible);
        Assert.Equal([true, false, false], On());
        Assert.Equal("Plugged in", window.Controls.ModeNote.Text);
        Click(choices[2]);
        Assert.Equal([PowerMode.Performance], pc.Modes.Sent);
        Assert.Equal([false, false, true], On());

        pc.Modes.Report(new PowerModeState(PowerMode.Balanced, true, true)); // Unplugged, with another mode.
        WaitFor(() => On()[1]);
        Assert.Equal("On battery · Energy saver on", window.Controls.ModeNote.Text);
        pc.Modes.Refuses = true;
        Click(choices[0]);
        Assert.Equal([false, true, false], On()); // Shows what is true.
        pc.Modes.Report(null);
        WaitFor(() => !window.Controls.ModeRow.IsVisible);
        Assert.Equal(2, pc.Modes.Sent.Count); // Showing a mode never sets it.

        host.TrySetExpanded(false);
        WaitFor(() => !pc.Modes.IsWatched);

        bool[] On() => [.. choices.Select(c => c.IsOn)];
    });

    [Fact]
    public void Missing_hardware_hides_its_control_and_nothing_fails() => Run(() =>
    {
        var pc = new FakePc { Broken = true };
        ControlsHub hub = pc.Hub();
        hub.Apply(true);
        using WindowCoordinator windows = Show(hub, out IslandHost host, out IslandWindow window);
        host.TrySetExpanded(true);
        Click(window.ControlsButton);
        WaitFor(() => pc.RadioReads > 0);
        window.UpdateLayout();
        Assert.False(window.Controls.VolumeRow.IsVisible);
        Assert.False(window.Controls.BrightnessRow.IsVisible);
        Assert.False(window.Controls.WifiButton.IsVisible);
        Assert.False(window.Controls.PlanButton.IsVisible);
    });

    /// <summary>A monitor can take a tenth of a second per change, and a drag asks for far more than that.</summary>
    [Fact]
    public void Slow_monitor_skips_to_the_newest_level() => Run(() =>
    {
        using var gate = new ManualResetEventSlim(true);
        var device = new FakeBrightness(new FakePc()) { Gate = gate };
        using (var link = new BrightnessLink(() => device, Dispatcher.CurrentDispatcher, () => { }))
        {
            WaitFor(() => link.Level is not null);
            gate.Reset();
            for (int i = 1; i <= 90; i++)
            {
                link.Set(i);
            }

            gate.Set();
            WaitFor(() => device.Written.LastOrDefault() == 90);
            Assert.InRange(device.Written.Count, 1, 3);
            link.Set(12);
        }

        WaitFor(() => device.Disposed);
        Assert.Equal(12, device.Written[^1]); // The last choice still arrives.
    });

    /// <summary>Read only: a build server can lack any of these, so only their consistency is checked.</summary>
    [Fact]
    public void Real_controls_can_be_read_without_changing_them() => Run(() =>
    {
        using var volume = new SystemVolume();
        if (volume.Read() is { } state)
        {
            Assert.InRange(state.Percent, 0, 100);
        }

        using var plans = new PowerPlans();
        int reports = 0;
        plans.Changed += () => Interlocked.Increment(ref reports);
        Assert.InRange(plans.Read().Count(p => p.Active), 0, 1);

        using var modes = new PowerModes();
        modes.Changed += () => Interlocked.Increment(ref reports);
        PowerModeState? mode = modes.Read();
        Assert.Equal(mode, modes.Read());

        bool panel = MonitorBrightness.Panel(null) is not null;
        for (int i = 0; i < 3; i++) // Only the first read used to work, so the slider vanished on the second visit.
        {
            Assert.Equal(panel, MonitorBrightness.Panel(null) is not null);
        }

        using var brightness = new MonitorBrightness(0); // No such monitor.
        Assert.Null(brightness.Read());
    });

    /// <summary>With music, the display may name the song.</summary>
    private static WindowCoordinator Show(ControlsHub hub, out IslandHost host, out IslandWindow window, MediaHub? media = null)
    {
        var tasks = new TaskHub(TimeProvider.System, Dispatcher.CurrentDispatcher);
        var windows = new WindowCoordinator(IslandFeeds.Create(tasks, media, controls: hub));
        hub.Changed += windows.RefreshControls;
        windows.SetReliable(true);
        IslandSettings settings = IslandSettings.Default with { Motion = MotionMode.Off };
        Surface screen = Screen();
        if (media is not null)
        {
            media.Changed += windows.Refresh;
            var id = new ProfileId(Guid.NewGuid());
            screen = screen with { Identity = new DisplayIdentity("f", "m") };
            settings = SettingsEditor.UpdateProfile(
                SettingsEditor.AddProfile(settings, screen.Identity, id, "Laptop"), id, p => p with { Overrides = p.Overrides with { Privacy = PrivacyLevel.Details } });
        }

        windows.Apply(DisplayPolicy.MatchProfiles(new Topology(1, [screen]), settings), settings);
        host = windows.Hosts.Single();
        window = (IslandWindow)HwndSource.FromHwnd(host.Handle).RootVisual;
        return windows;
    }

    private static Surface Screen()
    {
        var bounds = new PixelRect(0, 0, 1280, 720);
        return new Surface(new SurfaceId(Guid.NewGuid()), null, bounds, bounds, 96, true, false, false);
    }

    private static long Height(IslandHost h) =>
        (long)Math.Round(((IslandWindow)HwndSource.FromHwnd(h.Handle).RootVisual).Destination.Height);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void WaitFor(Func<bool> done)
    {
        long started = Environment.TickCount64;
        while (!done())
        {
            Assert.True(Environment.TickCount64 - started < 5000, "The change never arrived.");
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            Thread.Sleep(5);
        }
    }

    private static void Run(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            try
            {
                test();
            }
            catch (Exception error)
            {
                failure = error;
            }

            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new InvalidOperationException(failure.Message, failure);
        }
    }

    private sealed class FakePc
    {
        public FakePc()
        {
            Volume = new FakeVolume(this);
            Brightness = new FakeBrightness(this);
            Radios = new FakeRadios(this);
            Plans = new FakePlans(this);
        }

        public int Open;
        public int RadioReads;

        public bool Broken { get; init; }

        public FakeVolume Volume { get; }

        public FakeBrightness Brightness { get; }

        public FakeRadios Radios { get; }

        public FakePlans Plans { get; }

        public FakeModes? Modes { get; init; }

        public ControlsHub Hub() => new(
            new ControlSources(
                () => Broken ? throw new System.Runtime.InteropServices.COMException() : Opened(Volume),
                _ => Broken ? throw new InvalidOperationException() : Opened(Brightness),
                () => Opened(Radios), () => Opened(Plans), Modes is null ? null : () => Modes),
            Dispatcher.CurrentDispatcher);

        private T Opened<T>(T device)
        {
            Interlocked.Increment(ref Open);
            return device;
        }
    }

    private sealed class FakeVolume(FakePc pc) : IOutputVolume
    {
        private VolumeState _state = new(40, false);

        public event Action? Changed;

        public List<int> Sent { get; } = [];

        public VolumeState? Read() => _state;

        public void SetPercent(int percent)
        {
            Sent.Add(percent);
            Set(_state with { Percent = percent });
        }

        public void SetMuted(bool muted) => Set(_state with { Muted = muted });

        public void Set(VolumeState state)
        {
            _state = state;
            Changed?.Invoke();
        }

        public void Dispose() => Interlocked.Decrement(ref pc.Open);
    }

    private sealed class FakeBrightness(FakePc pc) : IBrightness
    {
        public event Action<int>? Changed;

        public ManualResetEventSlim? Gate { get; init; }

        public List<int> Written { get; } = [];

        public bool Disposed { get; private set; }

        public int? Read() => 70;

        public void Write(int percent)
        {
            Gate?.Wait();
            Written.Add(percent);
        }

        public void Report(int percent) => Changed?.Invoke(percent);

        public void Dispose()
        {
            Disposed = true;
            Interlocked.Decrement(ref pc.Open);
        }
    }

    private sealed class FakeRadios(FakePc pc) : IRadios
    {
        private RadioStates _states = new(RadioStatus.On, RadioStatus.Missing);

        public event Action? Changed;

        public Task<RadioStates> ReadAsync()
        {
            pc.RadioReads++;
            return pc.Broken ? Task.FromException<RadioStates>(new InvalidOperationException()) : Task.FromResult(_states);
        }

        public Task SetAsync(RadioKind kind, bool on)
        {
            Set(_states with { Wifi = on ? RadioStatus.On : RadioStatus.Off });
            return Task.CompletedTask;
        }

        public void Set(RadioStates states)
        {
            _states = states;
            Changed?.Invoke();
        }

        public void Dispose() => Interlocked.Decrement(ref pc.Open);
    }

    private sealed class FakeModes : IPowerModes
    {
        public event Action? Changed;

        public PowerModeState? Now { get; private set; } = new(PowerMode.Efficiency, false, false);

        public List<PowerMode> Sent { get; } = [];

        public bool Refuses { get; set; }

        public bool IsWatched => Changed is not null;

        public PowerModeState? Read() => Now;

        public void Activate(PowerMode mode)
        {
            Sent.Add(mode);
            Now = Refuses ? Now : Now! with { Mode = mode };
        }

        public void Report(PowerModeState? now)
        {
            Now = now;
            Changed?.Invoke();
        }

        public void Dispose() => Changed = null;
    }

    private sealed class FakePlans(FakePc pc) : IPowerPlans
    {
        private readonly Guid[] _ids = [Guid.NewGuid(), Guid.NewGuid()];

        public event Action? Changed;

        public int Active { get; set; }

        public IReadOnlyList<PowerPlan> Read() =>
            pc.Broken ? [] : [new(_ids[0], "Balanced", Active == 0), new(_ids[1], "Fast", Active == 1)];

        public void Activate(Guid plan) => Active = Array.IndexOf(_ids, plan);

        public void Raise() => Changed?.Invoke();

        public void Dispose() => Interlocked.Decrement(ref pc.Open);
    }
}
