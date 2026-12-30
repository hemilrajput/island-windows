using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Settings;
using Island.Desktop;
using Island.Windows.Shell;

namespace Island.Windows.Tests;

/// <summary>
/// Sends key messages to the test's own window and sets this thread's key state only.
/// Nothing reaches the real keyboard or another application.
/// </summary>
[Collection("Windows")] // WPF cannot load pages on several threads at once, so these classes take turns.
public partial class ShortcutTests
{
    private const int Shift = 0x10, Ctrl = 0x11, Alt = 0x12, Escape = 0x1B, F22 = 0x85, F23 = 0x86;

    [Fact]
    public void Pressing_keys_records_a_shortcut_and_a_refusal_keeps_the_old_one() => Run((window, service, taken) =>
    {
        ShortcutBox box = window.TasksShortcut;
        Assert.Equal("Ctrl+Alt+I", box.Record.Content);
        Click(box.Record);
        Assert.True(box.IsRecording);

        Press(window, 'K', Ctrl);
        Assert.True(box.IsRecording); // One modifier would take over an ordinary app shortcut.
        Press(window, Ctrl, Ctrl, Alt);
        Assert.True(box.IsRecording);
        Press(window, F23, Ctrl, Alt);
        Assert.False(box.IsRecording);
        Assert.Equal("Ctrl+Alt+F23", service.Current.Shortcuts.Tasks!.ToString());
        Assert.Equal("Ctrl+Alt+F23", box.Record.Content);

        taken.Add("Ctrl+Shift+F22");
        Click(box.Record);
        Press(window, F22, Ctrl, Shift);
        Assert.True(box.IsRecording); // Ready for another try.
        Assert.Equal("Another app uses Ctrl+Shift+F22.", box.Message.Text);
        Press(window, Escape);
        Assert.False(box.IsRecording);
        Assert.Equal("Ctrl+Alt+F23", service.Current.Shortcuts.Tasks!.ToString());
        Assert.Equal(Visibility.Collapsed, box.Message.Visibility);
    });

    [Fact]
    public void Islands_own_shortcuts_are_recorded_instead_of_used() => Run((window, service, _) =>
    {
        Chord tasks = service.Current.Shortcuts.Tasks!;
        Assert.False(window.Record(tasks)); // Nothing is recording, so the action runs.
        Click(window.PresentationShortcut.Record);
        Assert.True(window.Record(tasks));
        Assert.Contains("Open the island", window.PresentationShortcut.Message.Text);
        Assert.True(window.PresentationShortcut.IsRecording);

        Click(window.TasksShortcut.Record); // Moves the keyboard, so the first one stops.
        Assert.False(window.PresentationShortcut.IsRecording);
        Assert.True(window.Record(tasks)); // The same shortcut again changes nothing.
        Assert.False(window.TasksShortcut.IsRecording);
        Assert.Equal(new ShortcutSettings(), service.Current.Shortcuts);
    });

    [Fact]
    public void Shortcut_can_be_turned_off_and_an_update_does_not_interrupt_recording() => Run((window, service, _) =>
    {
        ShortcutBox box = window.PresentationShortcut;
        Click(box.Off);
        Assert.Null(service.Current.Shortcuts.Presentation);
        Assert.Equal("Off", box.Record.Content);
        Assert.False(box.Off.IsVisible);

        Click(box.Record);
        service.Update(s => s with { SoundEnabled = true });
        Assert.True(box.IsRecording);
        Press(window, F23, Ctrl, Alt, Shift);
        Assert.Equal("Ctrl+Alt+Shift+F23", service.Current.Shortcuts.Presentation!.ToString());
    });

    [Fact]
    public void Checking_a_shortcut_does_not_keep_it() => Run((_, _, _) =>
    {
        using var a = new HwndSource(new HwndSourceParameters("a"));
        using var b = new HwndSource(new HwndSourceParameters("b"));
        using var ours = new HotKeys(a.Handle);
        using var other = new HotKeys(b.Handle);
        var chord = new Chord(ChordModifiers.Ctrl | ChordModifiers.Alt | ChordModifiers.Shift, F22);
        Assert.True(ours.IsFree(chord));
        Assert.True(other.Register(1, chord)); // The check released it.
        Assert.False(ours.IsFree(chord));
        Assert.True(other.Register(1, null));
        Assert.True(ours.IsFree(chord));
    });

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Press(Window window, int key, params int[] held)
    {
        var state = new byte[256];
        foreach (int modifier in held)
        {
            state[modifier] = 0x80;
            state[0xA0 + (modifier - Shift) * 2] = 0x80; // The left key of each pair.
        }

        Assert.True(SetKeyboardState(state));
        bool system = held.Contains(Alt);
        nint hwnd = new WindowInteropHelper(window).Handle;
        nint lParam = system ? 0x20000001 : 1;
        _ = SendMessage(hwnd, system ? 0x104 : 0x100, key, lParam);
        _ = SendMessage(hwnd, system ? 0x105 : 0x101, key, lParam | unchecked((nint)0xC0000000));
        Assert.True(SetKeyboardState(new byte[256]));
    }

    private static void Run(Action<SettingsWindow, SettingsService, HashSet<string>> test)
    {
        Exception? failure = null;
        string directory = Path.Combine(Path.GetTempPath(), "IslandTests-" + Guid.NewGuid().ToString("N"));
        var thread = new Thread(() =>
        {
            failure = Record.Exception(() =>
            {
                using var service = new SettingsService(new SettingsStore(directory), Dispatcher.CurrentDispatcher);
                var taken = new HashSet<string>();
                var window = new SettingsWindow(service) { IsShortcutFree = c => !taken.Contains(c.ToString()) };
                service.Changed += () => window.Update(Topology.Empty, null);
                window.Update(Topology.Empty, null);
                window.Show();
                test(window, service, taken);
                window.Close();
            });
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The dispatcher test timed out.");
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }

        Assert.True(failure is null, failure?.ToString());
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKeyboardState(byte[] state);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);
}
