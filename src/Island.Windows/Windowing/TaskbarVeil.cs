using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Island.Windows.Windowing;

/// <summary>
/// Makes a taskbar of Windows see-through, and back. While Start or a panel is open Windows lifts its taskbar into a
/// layer no app can reach, so a bar that lies over it would be covered. A mark on the window says what to undo, and
/// any process can read it, so <see cref="Guard"/> can do it after a crash.
/// </summary>
public static partial class TaskbarVeil
{
    private const string Mark = "Island.Veil";
    private const int ExStyle = -20;
    private const long Layered = 0x80000;
    private const uint ByAlpha = 2;

    public static bool IsOn(nint bar) => GetProp(bar, Mark) != 0;

    /// <summary>Clicks go through to what lies below. False when Windows refuses, and then nothing was changed.</summary>
    public static bool PutOn(nint bar)
    {
        if (IsOn(bar))
        {
            return true;
        }

        long style = GetWindowLongPtr(bar, ExStyle);
        if ((style & Layered) != 0 || SetProp(bar, Mark, 1) == 0)
        {
            return false; // Another program already changes this taskbar, and its look could not be given back.
        }

        _ = SetWindowLongPtr(bar, ExStyle, (nint)(style | Layered));
        if (SetLayeredWindowAttributes(bar, 0, 0, ByAlpha) != 0)
        {
            return true;
        }

        TakeOff(bar);
        return false;
    }

    public static void TakeOff(nint bar)
    {
        if (!IsOn(bar))
        {
            return;
        }

        _ = SetLayeredWindowAttributes(bar, 0, 255, ByAlpha);
        _ = SetWindowLongPtr(bar, ExStyle, (nint)(GetWindowLongPtr(bar, ExStyle) & ~Layered));
        _ = RedrawWindow(bar, 0, 0, 0x1 | 0x80 | 0x100 | 0x400); // All of it, with its frame and children.
        _ = RemoveProp(bar, Mark);
    }

    public static void TakeOffAll()
    {
        foreach (nint bar in OverlayWindow.FindTaskbars())
        {
            TakeOff(bar);
        }
    }

    /// <summary>
    /// The whole life of the guard process: says that it is there, waits until the process it watches ends in whatever way,
    /// and gives the taskbars back.
    /// </summary>
    public static void Guard(int process, string ready, Action? takeOff = null)
    {
        try
        {
            using Process watched = Process.GetProcessById(process);
            _ = watched.SafeHandle; // From here on the number cannot come to mean another process.
            using (EventWaitHandle there = EventWaitHandle.OpenExisting(ready))
            {
                there.Set();
            }

            watched.WaitForExit();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or WaitHandleCannotBeOpenedException or System.ComponentModel.Win32Exception)
        {
            // It has already ended.
        }

        (takeOff ?? TakeOffAll)();
    }

    [LibraryImport("user32.dll", EntryPoint = "GetPropW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetProp(nint hwnd, string name);

    [LibraryImport("user32.dll", EntryPoint = "SetPropW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetProp(nint hwnd, string name, nint value);

    [LibraryImport("user32.dll", EntryPoint = "RemovePropW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint RemoveProp(nint hwnd, string name);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [LibraryImport("user32.dll")]
    private static partial int SetLayeredWindowAttributes(nint hwnd, uint colour, byte alpha, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int RedrawWindow(nint hwnd, nint area, nint region, uint flags);
}
