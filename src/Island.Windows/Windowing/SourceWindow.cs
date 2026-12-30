using System.Runtime.InteropServices;
using Island.Core.Geometry;

namespace Island.Windows.Windowing;

/// <summary>
/// A window captured locally as the origin of a task. Handles and process IDs are recycled, so owner,
/// session and process creation time are checked again before every use. Never built from a message.
/// </summary>
public sealed unsafe partial class SourceWindow
{
    private readonly nint _hwnd;
    private readonly uint _process;
    private readonly long _created;

    private SourceWindow(nint hwnd, uint process, long created)
    {
        _hwnd = hwnd;
        _process = process;
        _created = created;
    }

    public bool IsAlive => Inspect(_hwnd) is { } now && now.Process == _process && now.Created == _created;

    /// <summary>Full bounds of the display with the largest overlap, or null once the window is gone.</summary>
    public PixelRect? Monitor =>
        IsAlive && !IsIconic(_hwnd) ? DesktopObserver.GetBounds(DesktopObserver.MonitorFromWindow(_hwnd, 0)) : null;

    public static SourceWindow? Capture(nint hwnd) =>
        Inspect(hwnd) is { } owner ? new SourceWindow(hwnd, owner.Process, owner.Created) : null;

    /// <summary>
    /// Finds the window a command was started from by walking up its parent processes. Returns null
    /// when the nearest process with windows has more than one, because any choice would be a guess.
    /// </summary>
    public static SourceWindow? FindForProcess(uint process)
    {
        Dictionary<uint, uint> parents = ReadParents();
        ILookup<uint, nint> windows = DesktopObserver.ReadWindowsByProcess();
        _ = GetWindowThreadProcessId(GetShellWindow(), out uint shell);
        long? childCreated = null;
        for (int depth = 0; depth < 16 && process != 0 && process != shell; depth++)
        {
            // A parent created after its child is a recycled process ID, not the real parent.
            if (ReadCreationTime(process) is not { } created || created > childCreated)
            {
                return null;
            }

            nint[] own = [.. windows[process]];
            if (own.Length > 0)
            {
                return own.Length == 1 ? Capture(own[0]) : null;
            }

            childCreated = created;
            process = parents.GetValueOrDefault(process);
        }

        return null;
    }

    /// <summary>Only for an explicit user action. Windows may still refuse the focus change.</summary>
    public bool Activate()
    {
        if (!IsAlive)
        {
            return false;
        }

        if (IsIconic(_hwnd))
        {
            _ = ShowWindow(_hwnd, 9); // SW_RESTORE
        }

        return SetForegroundWindow(_hwnd);
    }

    private static (uint Process, long Created)? Inspect(nint hwnd)
    {
        if (hwnd == 0 || GetWindowThreadProcessId(hwnd, out uint process) == 0
            || !ProcessIdToSessionId(process, out uint session)
            || !ProcessIdToSessionId((uint)Environment.ProcessId, out uint own) || session != own)
        {
            return null;
        }

        return ReadCreationTime(process) is { } created ? (process, created) : null;
    }

    private static long? ReadCreationTime(uint process)
    {
        nint handle = OpenProcess(0x1000, false, process); // PROCESS_QUERY_LIMITED_INFORMATION
        if (handle == 0)
        {
            return null;
        }

        try
        {
            return GetProcessTimes(handle, out long created, out _, out _, out _) ? created : null;
        }
        finally
        {
            _ = CloseHandle(handle);
        }
    }

    private static Dictionary<uint, uint> ReadParents()
    {
        var parents = new Dictionary<uint, uint>();
        nint snapshot = CreateToolhelp32Snapshot(2, 0); // TH32CS_SNAPPROCESS
        if (snapshot == -1)
        {
            return parents;
        }

        try
        {
            ProcessEntry entry = default;
            entry.Size = (uint)sizeof(ProcessEntry);
            for (int more = Process32First(snapshot, &entry); more != 0; more = Process32Next(snapshot, &entry))
            {
                parents[entry.Process] = entry.Parent;
            }

            return parents;
        }
        finally
        {
            _ = CloseHandle(snapshot);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessEntry
    {
        public uint Size, Usage, Process;
        public nuint Heap;
        public uint Module, Threads, Parent;
        public int Priority;
        public uint Flags;
        public fixed char File[260];
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint CreateToolhelp32Snapshot(uint flags, uint process);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")]
    private static partial int Process32First(nint snapshot, ProcessEntry* entry);

    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")]
    private static partial int Process32Next(nint snapshot, ProcessEntry* entry);

    [LibraryImport("user32.dll")]
    private static partial nint GetShellWindow();

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint hwnd, out uint process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hwnd, int command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ProcessIdToSessionId(uint process, out uint session);

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint process);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessTimes(nint process, out long created, out long exited, out long kernel, out long user);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
