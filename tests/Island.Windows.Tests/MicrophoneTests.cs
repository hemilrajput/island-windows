using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Threading;
using Island.Core.Audio;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;
using Island.Desktop;
using Island.Windows.Audio;
using Microsoft.Win32;

namespace Island.Windows.Tests;

/// <summary>Uses pretend microphones. Nothing here changes a real one.</summary>
[Collection("Windows")] // WPF cannot load pages on several threads at once, so these classes take turns.
public class MicrophoneTests
{
    private sealed class Fake : IMicrophones
    {
        public Dictionary<string, bool> Devices { get; } = new() { ["laptop"] = false };

        public bool Refuses { get; set; }

        public bool Fails { get; set; }

        public int Reads { get; private set; }

        public bool IsDisposed { get; private set; }

        public event Action? Changed;

        public IReadOnlyList<Microphone> Read()
        {
            Reads++;
            return Fails ? throw new COMException() : [.. Devices.Select(d => new Microphone(d.Key, d.Value, d.Key == "laptop"))];
        }

        public void SetMuted(IReadOnlyList<string> ids, bool muted)
        {
            foreach (string id in Refuses ? [] : ids)
            {
                Devices[id] = muted;
                Changed?.Invoke();
            }
        }

        public void Raise() => Changed?.Invoke();

        public void Dispose() => IsDisposed = true;
    }

    [Fact]
    public void Every_display_shows_muted_and_one_click_unmutes() => Run(() =>
    {
        var fake = new Fake();
        using var hub = new MicrophoneHub(() => fake, Dispatcher.CurrentDispatcher);
        using var tasks = new TaskHub(TimeProvider.System, Dispatcher.CurrentDispatcher);
        using var windows = new WindowCoordinator(IslandFeeds.Create(tasks, null, hub));
        hub.Changed += windows.RefreshTasks;
        windows.SetReliable(true);
        windows.Apply(new Topology(1, [Screen(0), Screen(1920)]), IslandSettings.Default);
        IslandWindow[] all = [.. windows.Hosts.Select(h => (IslandWindow)HwndSource.FromHwnd(h.Handle).RootVisual)];
        Assert.All(all, w => Assert.Equal(Visibility.Collapsed, w.MicrophoneButton.Visibility)); // Off until turned on.

        hub.Apply(true);
        Assert.All(all, w => Assert.Equal(Visibility.Visible, w.MicrophoneButton.Visibility));
        Assert.All(all, w => Assert.False(w.MutedButton.IsVisible));
        Click(all[0].MicrophoneButton);
        Assert.True(fake.Devices["laptop"]);
        Assert.All(all, w => Assert.True(w.MutedButton.IsVisible));
        Assert.All(all, w => Assert.EndsWith("Microphone muted.", AutomationProperties.GetName(w)));
        Click(all[1].MutedButton);
        Assert.False(fake.Devices["laptop"]);
        Assert.All(all, w => Assert.False(w.MutedButton.IsVisible));
        Assert.All(all, w => Assert.DoesNotContain("muted", AutomationProperties.GetName(w)));
    });

    [Fact]
    public void Sign_follows_changes_made_elsewhere_and_never_claims_a_failed_mute() => Run(() =>
    {
        var fake = new Fake { Refuses = true };
        using var hub = new MicrophoneHub(() => fake, Dispatcher.CurrentDispatcher);
        hub.Apply(true);
        hub.Toggle();
        Assert.False(hub.IsMuted);

        fake.Refuses = false;
        fake.Devices["laptop"] = true;
        int reads = fake.Reads;
        for (int i = 0; i < 100; i++)
        {
            fake.Raise(); // As a volume slider does.
        }

        Pump();
        Assert.True(hub.IsMuted);
        Assert.Equal(reads + 1, fake.Reads);

        fake.Devices["laptop"] = false;
        hub.Toggle(); // The event has not been handled yet, but the press still mutes.
        Assert.True(fake.Devices["laptop"]);
        fake.Devices["headset"] = false;
        fake.Raise();
        Pump();
        Assert.True(fake.Devices["headset"]); // Connected during a muted call.
        Assert.True(hub.IsMuted);
    });

    [Fact]
    public void Turning_the_control_off_or_losing_the_service_removes_the_sign_and_unmutes_nobody() => Run(() =>
    {
        var fake = new Fake();
        using var hub = new MicrophoneHub(() => fake, Dispatcher.CurrentDispatcher);
        hub.Apply(true);
        hub.Toggle();
        hub.Apply(false);
        Assert.True(fake.IsDisposed);
        Assert.True(fake.Devices["laptop"]);
        Assert.False(hub.IsMuted || hub.IsAvailable);

        var broken = new Fake();
        using var second = new MicrophoneHub(() => broken, Dispatcher.CurrentDispatcher);
        second.Apply(true);
        second.Toggle();
        Assert.True(second.IsMuted);
        broken.Fails = true;
        broken.Raise();
        Pump();
        Assert.True(second.HasProblem);
        Assert.False(second.IsMuted);
    });

    /// <summary>Uses a throwaway copy of the layout, never the records Windows keeps.</summary>
    [Fact]
    public void Sign_appears_and_goes_as_windows_records_use_and_names_the_app_only_with_details() => Run(() =>
    {
        string store = $@"Software\IslandTests-{Guid.NewGuid():N}";
        try
        {
            using RegistryKey app = Registry.CurrentUser.CreateSubKey($@"{store}\microphone\NonPackaged\C:#Apps#secret-app.exe");
            Registry.CurrentUser.CreateSubKey($@"{store}\webcam").Dispose();
            app.SetValue("LastUsedTimeStart", 5L, RegistryValueKind.QWord);
            app.SetValue("LastUsedTimeStop", 6L, RegistryValueKind.QWord);
            using var sensors = new SensorHub(() => new SensorWatcher(store), Dispatcher.CurrentDispatcher);
            using var tasks = new TaskHub(TimeProvider.System, Dispatcher.CurrentDispatcher);
            using var windows = new WindowCoordinator(IslandFeeds.Create(tasks, null, null, sensors));
            sensors.Changed += windows.RefreshTasks;
            windows.SetReliable(true);
            windows.Apply(new Topology(1, [Screen(0)]), IslandSettings.Default);
            var window = (IslandWindow)HwndSource.FromHwnd(windows.Hosts.Single().Handle).RootVisual;
            sensors.Apply(true);
            Assert.False(window.SensorIcons.IsVisible);

            for (int i = 0; i < 3; i++) // The request for the next change is renewed each time.
            {
                app.SetValue("LastUsedTimeStop", 0L, RegistryValueKind.QWord);
                WaitFor(() => sensors.Current.Microphone == "secret-app");
                Assert.True(window.SensorIcons.IsVisible);
                Assert.Equal("Microphone in use", window.SensorNote.Text); // This display shows counts only.
                Assert.DoesNotContain("secret", AutomationProperties.GetName(window));
                app.SetValue("LastUsedTimeStop", 7L, RegistryValueKind.QWord);
                WaitFor(() => !sensors.Current.IsActive);
                Assert.False(window.SensorIcons.IsVisible);
            }

            app.SetValue("LastUsedTimeStop", 0L, RegistryValueKind.QWord);
            WaitFor(() => sensors.Current.IsActive);
            sensors.Apply(false);
            Assert.False(window.SensorIcons.IsVisible);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(store, throwOnMissingSubKey: false);
        }

        static void WaitFor(Func<bool> done)
        {
            long started = Environment.TickCount64;
            while (!done())
            {
                Assert.True(Environment.TickCount64 - started < 5000, "The change never arrived.");
                Pump();
                Thread.Sleep(5);
            }
        }
    });

    /// <summary>Read only: a PC without a microphone gives an empty list.</summary>
    [Fact]
    public void Real_microphones_can_be_listed_without_changing_them() => Run(() =>
    {
        using var microphones = new Microphones();
        IReadOnlyList<Microphone> first = microphones.Read();
        Assert.Equal(first, microphones.Read());
        Assert.Equal(first.Count, first.Select(m => m.Id).Distinct().Count());
        Assert.True(first.Count == 0 || first.Any(m => m.Default));
    });

    private static Surface Screen(int left)
    {
        var bounds = new PixelRect(left, 0, left + 1920, 1080);
        return new Surface(new SurfaceId(Guid.NewGuid()), null, bounds, bounds, 96, left == 0, false, false);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static void Run(Action test)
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
        Assert.True(failure is null, failure?.ToString());
    }
}
