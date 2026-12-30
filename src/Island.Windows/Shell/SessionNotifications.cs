using System.Runtime.InteropServices;

namespace Island.Windows.Shell;

/// <summary>Delivers WM_WTSSESSION_CHANGE for this session to an HWND until disposed.</summary>
public sealed partial class SessionNotifications : IDisposable
{
    public const int Message = 0x02B1;
    public const int Lock = 7;
    public const int Unlock = 8;

    private readonly nint _hwnd;

    public SessionNotifications(nint hwnd)
    {
        _hwnd = hwnd;
        IsRegistered = WTSRegisterSessionNotification(hwnd, 0);
    }

    public bool IsRegistered { get; private set; }

    public void Dispose()
    {
        if (IsRegistered)
        {
            _ = WTSUnRegisterSessionNotification(_hwnd);
            IsRegistered = false;
        }
    }

    [LibraryImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSRegisterSessionNotification(nint hwnd, uint flags);

    [LibraryImport("wtsapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSUnRegisterSessionNotification(nint hwnd);
}
