using System.Runtime.InteropServices;
using Island.Core.Displays;
using Island.Core.Geometry;

namespace Island.Windows.Windowing;

/// <summary>
/// Reports that other applications' top-level windows changed, and reads their geometry on request.
/// Titles and content are never read. Create, use and dispose on one thread with a message loop.
/// </summary>
public sealed unsafe partial class DesktopObserver : IDisposable
{
    private const uint OutOfContext = 0, SkipOwnProcess = 2;
    private const int GwlStyle = -16, GwlExStyle = -20;
    private const long WsCaption = 0xC00000;
    private const long WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000;
    private const uint DwmExtendedFrameBounds = 9, DwmCloaked = 14;
    private const uint EventForeground = 3;

    // Foreground, minimise end, destroy through hide, location change, cloak and uncloak.
    private static readonly (uint First, uint Last)[] Events =
        [(EventForeground, EventForeground), (0x16, 0x17), (0x8001, 0x8003), (0x800B, 0x800B), (0x8017, 0x8018)];

    private static readonly HashSet<string> ShellClasses =
        new(StringComparer.Ordinal) { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };

    private delegate void WinEventProc(
        nint hook, uint type, nint hwnd, int objectId, int childId, uint thread, uint time);

    private readonly WinEventProc _callback; // Rooted for as long as the hooks exist.
    private readonly List<nint> _hooks = [];
    private nint _lastForeground;

    public DesktopObserver()
    {
        _callback = OnEvent;
        nint pointer = Marshal.GetFunctionPointerForDelegate(_callback);
        foreach ((uint first, uint last) in Events)
        {
            nint hook = SetWinEventHook(first, last, 0, pointer, 0, 0, OutOfContext | SkipOwnProcess);
            if (hook != 0)
            {
                _hooks.Add(hook);
            }
        }

        RememberForeground(GetForegroundWindow());
    }

    /// <summary>Raised often while windows move. Subscribers must throttle.</summary>
    public event Action? Changed;

    /// <summary>Another window became the active one, the taskbar included. Not throttled, so keep the answer short.</summary>
    public event Action? Activated;

    /// <summary>False when detection is partial, for example under a restrictive policy.</summary>
    public bool IsComplete => _hooks.Count == Events.Length;

    /// <summary>Candidate windows, topmost first.</summary>
    public static IReadOnlyList<DesktopWindow> ReadWindows()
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

        var result = new List<DesktopWindow>();
        foreach (nint hwnd in handles)
        {
            if (IsCandidate(hwnd) && GetFrame(hwnd) is { IsValid: true } frame)
            {
                bool caption = (GetWindowLongPtr(hwnd, GwlStyle) & WsCaption) == WsCaption;
                result.Add(new DesktopWindow(frame, caption && IsZoomed(hwnd)));
            }
        }

        return result;
    }

    /// <summary>Full bounds of the monitor holding the last real application window, if it still exists.</summary>
    public PixelRect? GetForegroundMonitor()
    {
        RememberForeground(GetForegroundWindow());
        return _lastForeground != 0 && IsCandidate(_lastForeground)
            ? GetBounds(MonitorFromWindow(_lastForeground, 0))
            : null;
    }

    /// <summary>Zero when no real application window has been active or it has since gone.</summary>
    public nint LastForeground => _lastForeground != 0 && IsCandidate(_lastForeground) ? _lastForeground : 0;

    public static PixelRect? GetPointerMonitor() =>
        GetCursorPos(out long point) ? GetBounds(MonitorFromPoint(point, 0)) : null;

    public static bool IsPointerIn(PixelRect area) => GetCursorPos(out long point)
        && (int)point >= area.Left && (int)point < area.Right && (int)(point >> 32) >= area.Top && (int)(point >> 32) < area.Bottom;

    public void Dispose()
    {
        Changed = Activated = null;
        foreach (nint hook in _hooks)
        {
            _ = UnhookWinEvent(hook);
        }

        _hooks.Clear();
        GC.KeepAlive(_callback);
    }

    private void OnEvent(nint hook, uint type, nint hwnd, int objectId, int childId, uint thread, uint time)
    {
        // Object 0 is the window itself; this drops the constant caret and cursor traffic.
        if (hwnd == 0 || objectId != 0 || childId != 0)
        {
            return;
        }

        if (type == EventForeground)
        {
            RememberForeground(hwnd);
            Activated?.Invoke();
        }
        else if (type != 0x8001 && GetAncestor(hwnd, 2) != hwnd)
        {
            return;
        }

        Changed?.Invoke();
    }

    private void RememberForeground(nint hwnd)
    {
        if (hwnd != 0 && IsCandidate(hwnd))
        {
            _lastForeground = hwnd;
        }
    }

    /// <summary>Visible application windows of each process, topmost first.</summary>
    internal static ILookup<uint, nint> ReadWindowsByProcess()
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

        return handles.Where(IsApplicationWindow).ToLookup(h =>
        {
            _ = GetWindowThreadProcessId(h, out uint process);
            return process;
        });
    }

    private static bool IsCandidate(nint hwnd) => IsApplicationWindow(hwnd) && !IsIconic(hwnd);

    private static bool IsApplicationWindow(nint hwnd)
    {
        if (!IsWindowVisible(hwnd)
            || (GetWindowLongPtr(hwnd, GwlExStyle) & (WsExTransparent | WsExToolWindow | WsExNoActivate)) != 0)
        {
            return false;
        }

        _ = GetWindowThreadProcessId(hwnd, out uint process);
        if (process == Environment.ProcessId)
        {
            return false;
        }

        int cloaked = 0;
        if (DwmGetWindowAttribute(hwnd, DwmCloaked, &cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            return false;
        }

        char* name = stackalloc char[64];
        int length = GetClassName(hwnd, name, 64);
        return !ShellClasses.Contains(new string(name, 0, length));
    }

    private static PixelRect? GetFrame(nint hwnd)
    {
        PixelRect rect;
        return DwmGetWindowAttribute(hwnd, DwmExtendedFrameBounds, &rect, (uint)sizeof(PixelRect)) == 0
            ? rect
            : OverlayWindow.GetBounds(hwnd);
    }

    internal static PixelRect? GetBounds(nint monitor)
    {
        MonitorInfo info = default;
        info.Size = (uint)sizeof(MonitorInfo);
        return monitor != 0 && GetMonitorInfo(monitor, &info) ? info.Bounds : null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    private static int Collect(nint hwnd, nint state)
    {
        ((List<nint>)GCHandle.FromIntPtr(state).Target!).Add(hwnd);
        return 1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public uint Size;
        public PixelRect Bounds, Work;
        public uint Flags;
    }

    [LibraryImport("user32.dll")]
    private static partial nint SetWinEventHook(
        uint first, uint last, nint module, nint callback, uint process, uint thread, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int UnhookWinEvent(nint hook);

    [LibraryImport("user32.dll")]
    private static partial int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> callback, nint data);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint hwnd, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsZoomed(nint hwnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out uint process);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    private static partial int GetClassName(nint hwnd, char* name, int capacity);

    [LibraryImport("user32.dll")]
    internal static partial nint MonitorFromWindow(nint hwnd, uint flags);

    // POINT is two ints passed by value, which the x64 ABI packs into one register.
    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(long point, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out long point);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, MonitorInfo* info);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint hwnd, uint attribute, void* value, uint size);
}
