using System.Runtime.InteropServices;
using Island.Core.Taskbar;
using Island.Windows.Shell;

namespace Island.Windows.Windowing;

/// <summary>
/// The windows that belong on a taskbar, and what a taskbar does with them. Titles are read one at a time, only when
/// someone asks to see them. Use on one thread.
/// </summary>
public sealed unsafe partial class AppWindows
{
    private const long WsExToolWindow = 0x80, WsExAppWindow = 0x40000, WsExNoActivate = 0x08000000;
    private static readonly HashSet<string> Shell = new(StringComparer.Ordinal) { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow" };

    private readonly Dictionary<nint, (uint Process, string? App, string? Path)> _owners = [];

    /// <summary>Topmost first.</summary>
    public IReadOnlyList<BarWindowInfo> Read()
    {
        var handles = new List<nint>();
        GCHandle state = GCHandle.Alloc(handles);
        try
        {
            _ = EnumWindows(&Collect, GCHandle.ToIntPtr(state));
        }
        finally
        {
            state.Free();
        }

        nint active = GetForegroundWindow();
        nint[] shown = [.. handles.Where(Belongs)];
        foreach (nint gone in _owners.Keys.Except(shown).ToArray())
        {
            _owners.Remove(gone);
        }

        return [.. shown.Select(h =>
        {
            (_, string? app, string? path) = Owner(h);
            return new BarWindowInfo(h, app, path, h == active || GetAncestor(active, 3) == h, IsIconic(h)); // A dialog counts as its app.
        })];
    }

    public static string Title(long window)
    {
        char* text = stackalloc char[256];
        return new string(text, 0, Math.Max(0, InternalGetWindowText((nint)window, text, 256))); // Does not wait for an app that hangs.
    }

    /// <summary>Belongs to the window, so never destroy it. Zero when there is none.</summary>
    public static nint Icon(long window)
    {
        nint icon = 0;
        return SendMessageTimeout((nint)window, 0x7F, 1, 0, 0x2, 200, &icon) != 0 && icon != 0 ? icon : GetClassLongPtr((nint)window, -14);
    }

    /// <summary>Only after a click, which gives Island the right to change the active window.</summary>
    public static void Activate(long window)
    {
        nint hwnd = (nint)window;
        if (IsIconic(hwnd))
        {
            _ = ShowWindowAsync(hwnd, 9);
        }

        nint popup = GetLastActivePopup(hwnd); // An open dialog blocks its window.
        _ = SetForegroundWindow(popup != 0 && IsWindowVisible(popup) ? popup : hwnd);
    }

    public static void Minimize(long window) => _ = ShowWindowAsync((nint)window, 6);

    /// <summary>Asks, so the app can still save.</summary>
    public static void Close(long window) => _ = PostMessage((nint)window, 0x10, 0, 0);

    private (uint Process, string? App, string? Path) Owner(nint hwnd)
    {
        _ = GetWindowThreadProcessId(hwnd, out uint process);
        if (!_owners.TryGetValue(hwnd, out (uint Process, string? App, string? Path) owner) || owner.Process != process)
        {
            owner = (process, ShellApps.ReadWindowApp(hwnd) ?? ShellApps.ReadProcessApp(process), ShellApps.ReadProcessPath(process));
            _owners[hwnd] = owner;
        }

        return owner;
    }

    /// <summary>The rules Windows documents for its own taskbar.</summary>
    private static bool Belongs(nint hwnd)
    {
        long style = GetWindowLongPtr(hwnd, -20);
        if (!IsWindowVisible(hwnd) || ((style & WsExAppWindow) == 0 && ((style & (WsExToolWindow | WsExNoActivate)) != 0 || GetWindow(hwnd, 4) != 0)))
        {
            return false;
        }

        int cloaked = 0;
        if (DwmGetWindowAttribute(hwnd, 14, &cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            return false;
        }

        char* name = stackalloc char[64];
        return !Shell.Contains(new string(name, 0, GetClassName(hwnd, name, 64)));
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int Collect(nint hwnd, nint state)
    {
        ((List<nint>)GCHandle.FromIntPtr(state).Target!).Add(hwnd);
        return 1;
    }

    [LibraryImport("user32.dll")]
    private static partial int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> callback, nint data);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint hwnd, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint hwnd, uint command);

    [LibraryImport("user32.dll")]
    private static partial nint GetLastActivePopup(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hwnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static partial int GetClassName(nint hwnd, char* name, int size);

    [LibraryImport("user32.dll")]
    private static partial int InternalGetWindowText(nint hwnd, char* text, int size);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out uint process);

    [LibraryImport("user32.dll")]
    private static partial int SetForegroundWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial int ShowWindowAsync(nint hwnd, int command);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static partial nint SendMessageTimeout(nint hwnd, uint message, nint wParam, nint lParam, uint flags, uint milliseconds, nint* result);

    [LibraryImport("user32.dll", EntryPoint = "GetClassLongPtrW")]
    private static partial nint GetClassLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    private static partial int PostMessage(nint hwnd, uint message, nint wParam, nint lParam);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint hwnd, uint attribute, int* value, uint size);
}
