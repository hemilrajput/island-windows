using System.Diagnostics;
using Island.Windows.Windowing;

namespace Island.Windows.Tests;

/// <summary>With windows of its own in place of the taskbar. The real one is never touched.</summary>
[Collection("Windows")]
public partial class TaskbarVeilTests
{
    [Fact]
    public void Clicks_reach_the_bar_below_and_everything_comes_back() => CardPageTests.Run(() =>
    {
        // Plain windows, because WPF does not let others change how its own are drawn.
        nint Make() => CreateWindowEx(0x08000088, "Button", string.Empty, 0x90000000, 200, 200, 90, 40, 0, 0, 0, 0);
        nint below = Make(), above = Make();
        OverlayWindow.PutOnTop(below);
        OverlayWindow.PutOnTop(above);
        long before = GetWindowLongPtr(above, -20), at = 240 | (220L << 32);
        Assert.Equal(above, WindowFromPoint(at));
        Assert.True(TaskbarVeil.PutOn(above) && TaskbarVeil.PutOn(above));
        Assert.True(TaskbarVeil.IsOn(above));
        Assert.Equal(below, WindowFromPoint(at));
        TaskbarVeil.TakeOff(above);
        Assert.False(TaskbarVeil.IsOn(above));
        Assert.Equal(before, (long)GetWindowLongPtr(above, -20));
        Assert.Equal(above, WindowFromPoint(at));
        _ = DestroyWindow(above);
        _ = DestroyWindow(below);
    });

    [Fact]
    public async Task Guard_acts_when_the_process_it_watches_is_killed()
    {
        string name = $@"Local\Island.Test.{Guid.NewGuid():N}";
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        using Process watched = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
        bool gaveBack = false;
        Task guard = Task.Run(() => TaskbarVeil.Guard(watched.Id, name, () => gaveBack = true));
        Assert.True(ready.WaitOne(5000));
        Assert.False(gaveBack);
        watched.Kill();
        await guard.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(gaveBack);
    }

    [System.Runtime.InteropServices.LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint extended, string type, string name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint module, nint data);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial int DestroyWindow(nint hwnd);

    [System.Runtime.InteropServices.LibraryImport("user32.dll")]
    private static partial nint WindowFromPoint(long point);

    [System.Runtime.InteropServices.LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);
}
