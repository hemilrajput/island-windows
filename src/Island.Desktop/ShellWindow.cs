using System.Windows.Interop;
using Island.Core.Settings;
using Island.Windows.Shell;

namespace Island.Desktop;

/// <summary>
/// Invisible top-level message recipient and tray owner. It is deliberately not a message-only
/// window, because those miss broadcasts such as WM_DISPLAYCHANGE.
/// </summary>
internal sealed class ShellWindow : IDisposable
{
    private const nint SetDesktopWallpaper = 0x14;
    private const int WmClose = 0x10, WmSettingChange = 0x1A, WmDisplayChange = 0x7E;
    private const int WmTimeChange = 0x1E, WmPowerBroadcast = 0x218, WmDeviceChange = 0x219;
    private const int PbtResumeSuspend = 7, PbtResumeAutomatic = 0x12;

    private readonly HwndSource _source;
    private readonly TrayIcon _tray;
    private readonly SessionNotifications _session;
    private readonly HotKeys _hotKeys;
    private ClipboardListener? _clipboard;

    public ShellWindow(string tip)
    {
        _source = new HwndSource(new HwndSourceParameters("Island.Shell")
        {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP, never made visible
            Width = 0,
            Height = 0,
        });
        _tray = new TrayIcon(_source.Handle, tip);
        _session = new SessionNotifications(_source.Handle);
        _hotKeys = new HotKeys(_source.Handle);
        _source.AddHook(OnMessage);
        HasTrayIcon = _tray.Add();
    }

    /// <summary>True when content could already be visible on another display.</summary>
    public event Action<bool>? DisplaysChanged;

    public event Action? WallpaperChanged;

    public event Action<bool>? LockChanged;

    /// <summary>The clock or time zone was changed, or time passed while nothing ran.</summary>
    public event Action? ClockChanged;

    /// <summary>Something was copied. Only raised while <see cref="WatchClipboard"/> is on.</summary>
    public event Action? Copied;

    public event Action<nint>? MenuRequested;

    public event Action? CloseRequested;

    public event Action<int>? HotKeyPressed;

    public bool HasTrayIcon { get; private set; }

    public int ShowMenu(IEnumerable<TrayMenuItem> items, nint position) => _tray.ShowMenu(items, position);

    public bool RegisterHotKey(int id, Chord? chord) => _hotKeys.Register(id, chord);

    public bool IsHotKeyFree(Chord chord) => _hotKeys.IsFree(chord);

    /// <summary>False when Windows refused.</summary>
    public bool WatchClipboard(bool on)
    {
        if (on != _clipboard is not null)
        {
            _clipboard?.Dispose();
            _clipboard = on ? ClipboardListener.TryStart(_source.Handle) : null;
        }

        return on == _clipboard is not null;
    }

    public void Dispose()
    {
        _clipboard?.Dispose();
        _source.RemoveHook(OnMessage);
        _hotKeys.Dispose();
        _session.Dispose();
        _tray.Dispose();
        _source.Dispose();
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case WmSettingChange:
                if (wParam == SetDesktopWallpaper)
                {
                    WallpaperChanged?.Invoke();
                }

                DisplaysChanged?.Invoke(false);
                break;
            case WmDisplayChange or WmDeviceChange:
            case WmPowerBroadcast when wParam is PbtResumeSuspend or PbtResumeAutomatic:
                DisplaysChanged?.Invoke(true);
                if (message == WmPowerBroadcast)
                {
                    ClockChanged?.Invoke();
                }

                break;
            case WmTimeChange:
                ClockChanged?.Invoke();
                break;
            case ClipboardListener.Message:
                Copied?.Invoke();
                break;
            case SessionNotifications.Message when wParam is SessionNotifications.Lock:
                LockChanged?.Invoke(true);
                break;
            case SessionNotifications.Message when wParam is SessionNotifications.Unlock:
                LockChanged?.Invoke(false);
                DisplaysChanged?.Invoke(true);
                break;
            case TrayIcon.CallbackMessage when TrayIcon.IsMenuRequest(lParam):
                // Leave the native callback before running a modal menu loop.
                _source.Dispatcher.BeginInvoke(() => MenuRequested?.Invoke(wParam));
                handled = true;
                break;
            case HotKeys.Message:
                HotKeyPressed?.Invoke((int)wParam);
                handled = true;
                break;
            case WmClose:
                CloseRequested?.Invoke();
                handled = true;
                break;
            default:
                if (message == _tray.TaskbarCreatedMessage)
                {
                    HasTrayIcon = _tray.Add();
                }

                break;
        }

        return 0;
    }
}
