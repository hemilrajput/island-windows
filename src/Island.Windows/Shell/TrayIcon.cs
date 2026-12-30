using System.Runtime.InteropServices;

namespace Island.Windows.Shell;

public sealed record TrayMenuItem(int Id, string Text)
{
    public static TrayMenuItem Separator { get; } = new(0, string.Empty);
}

/// <summary>Notification-area icon owned by an existing top-level HWND. Call on its owning thread.</summary>
public sealed unsafe partial class TrayIcon : IDisposable
{
    public const int CallbackMessage = 0x8000 + 1; // WM_APP + 1
    private const uint NimAdd = 0, NimDelete = 2, NimSetVersion = 4;
    private const uint NifMessage = 1, NifIcon = 2, NifTip = 4, NifShowTip = 0x80;
    private const uint Version4 = 4;
    private const int NinSelect = 0x400, NinKeySelect = 0x401, WmContextMenu = 0x7B;
    private const uint MfSeparator = 0x800;
    private const uint TpmReturnCommand = 0x100, TpmNoNotify = 0x80, TpmRightButton = 2;
    private const uint IconId = 1, ImageIcon = 1;
    private const nint ApplicationIcon = 32512;
    private const int SmallIconWidth = 49, SmallIconHeight = 50;

    private readonly nint _owner;
    private readonly string _tip;
    private bool _added;
    private nint _icon;

    public TrayIcon(nint owner, string tip)
    {
        _owner = owner;
        _tip = tip;
        TaskbarCreatedMessage = (int)RegisterWindowMessage("TaskbarCreated");
    }

    /// <summary>Broadcast by Explorer after it restarts. Call <see cref="Add"/> again on receipt.</summary>
    public int TaskbarCreatedMessage { get; }

    public bool Add()
    {
        Remove();
        IconData data = Create();
        data.Flags = NifMessage | NifIcon | NifTip | NifShowTip;
        data.Callback = CallbackMessage;
        // The compiler gives a program's own icon the number of Windows' standard one. Test hosts have none.
        _icon = LoadImage(GetModuleHandle(0), ApplicationIcon, ImageIcon, GetSystemMetrics(SmallIconWidth), GetSystemMetrics(SmallIconHeight), 0);
        data.Icon = _icon != 0 ? _icon : LoadIcon(0, ApplicationIcon); // The shared one must not be destroyed.
        _tip.AsSpan(0, Math.Min(_tip.Length, 127)).CopyTo(new Span<char>(data.Tip, 128));
        _added = ShellNotifyIcon(NimAdd, &data);
        if (_added)
        {
            data.Version = Version4;
            _ = ShellNotifyIcon(NimSetVersion, &data);
        }

        return _added;
    }

    /// <summary>True when a callback message asks for the menu.</summary>
    public static bool IsMenuRequest(nint lParam) =>
        (int)(lParam & 0xFFFF) is NinSelect or NinKeySelect or WmContextMenu;

    /// <summary>Shows the native menu and returns the chosen ID, or zero when dismissed.</summary>
    public int ShowMenu(IEnumerable<TrayMenuItem> items, nint wParam)
    {
        nint menu = CreatePopupMenu();
        if (menu == 0)
        {
            return 0;
        }

        try
        {
            foreach (TrayMenuItem item in items)
            {
                _ = item.Id == 0
                    ? AppendMenu(menu, MfSeparator, 0, null)
                    : AppendMenu(menu, 0, (nuint)item.Id, item.Text);
            }

            // Without foreground status the menu would not close on an outside click.
            _ = SetForegroundWindow(_owner);
            int x = (short)(wParam & 0xFFFF);
            int y = (short)((wParam >> 16) & 0xFFFF);
            int choice = TrackPopupMenuEx(menu, TpmReturnCommand | TpmNoNotify | TpmRightButton, x, y, _owner, 0);
            _ = PostMessage(_owner, 0, 0, 0);
            return choice;
        }
        finally
        {
            _ = DestroyMenu(menu);
        }
    }

    public void Dispose() => Remove();

    private void Remove()
    {
        if (_added)
        {
            IconData data = Create();
            _ = ShellNotifyIcon(NimDelete, &data);
            _added = false;
        }

        if (_icon != 0)
        {
            _ = DestroyIcon(_icon);
            _icon = 0;
        }
    }

    private IconData Create() => new() { Size = (uint)sizeof(IconData), Window = _owner, Id = IconId };

    [StructLayout(LayoutKind.Sequential)]
    internal struct IconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Callback;
        public nint Icon;
        public fixed char Tip[128];
        public uint State, StateMask;
        public fixed char Info[256];
        public uint Version;
        public fixed char InfoTitle[64];
        public uint InfoFlags;
        public Guid Item;
        public nint BalloonIcon;
    }

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShellNotifyIcon(uint message, IconData* data);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessage(string name);

    [LibraryImport("user32.dll", EntryPoint = "LoadIconW")]
    private static partial nint LoadIcon(nint instance, nint name);

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW")]
    private static partial nint LoadImage(nint instance, nint name, uint type, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    private static partial nint GetModuleHandle(nint name);

    [LibraryImport("user32.dll")]
    private static partial nint CreatePopupMenu();

    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenu(nint menu, uint flags, nuint id, string? text);

    [LibraryImport("user32.dll")]
    private static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint owner, nint parameters);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyMenu(nint menu);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint hwnd, uint message, nint wParam, nint lParam);
}
