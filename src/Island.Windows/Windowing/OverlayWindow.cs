using System.ComponentModel;
using System.Runtime.InteropServices;
using Island.Core.Geometry;

namespace Island.Windows.Windowing;

/// <summary>Native placement for overlay HWNDs. Never activates the window. Call on its owning thread.</summary>
public static unsafe partial class OverlayWindow
{
    public const int WmMouseActivate = 0x0021;
    public const int MaNoActivate = 3;

    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x80;
    private const long WsExNoActivate = 0x08000000;
    private const uint SwpNoSize = 0x1, SwpNoMove = 0x2, SwpNoZOrder = 0x4, SwpNoActivate = 0x10;
    private const int RegionUnion = 2;
    private static readonly nint HwndTopmost = -1;

    public static void MakePassive(nint hwnd)
    {
        long style = GetWindowLongPtr(hwnd, GwlExStyle);
        Marshal.SetLastPInvokeError(0);
        if (SetWindowLongPtr(hwnd, GwlExStyle, (nint)(style | WsExToolWindow | WsExNoActivate)) == 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error != 0)
            {
                throw new Win32Exception(error);
            }
        }

        Check(SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate));
    }

    public static void Move(nint hwnd, PixelRect bounds) =>
        Check(SetWindowPos(
            hwnd, 0, bounds.Left, bounds.Top, (int)bounds.Width, (int)bounds.Height, SwpNoZOrder | SwpNoActivate));

    /// <summary>Limits painting and hit testing to a rounded shape so corners never take clicks.</summary>
    /// <param name="square">The corners on this edge meet the edge of the screen, so only the others are round.</param>
    public static void ClipToRoundedShape(nint hwnd, PixelRect shape, int radius, ScreenEdge square = ScreenEdge.None)
    {
        // CreateRoundRectRgn excludes its right and bottom edge pixels.
        nint region = CreateRoundRectRgn(
            shape.Left, shape.Top, shape.Right + 1, shape.Bottom + 1, radius * 2, radius * 2);
        if (region != 0 && square != ScreenEdge.None)
        {
            nint strip = CreateRectRgn(
                square == ScreenEdge.Right ? Math.Max(shape.Left, shape.Right - radius) : shape.Left, shape.Top,
                square == ScreenEdge.Left ? Math.Min(shape.Right, shape.Left + radius) : shape.Right,
                square == ScreenEdge.Top ? Math.Min(shape.Bottom, shape.Top + radius) : shape.Bottom);
            bool joined = strip != 0 && CombineRgn(region, region, strip, RegionUnion) != 0;
            _ = DeleteObject(strip);
            if (!joined)
            {
                _ = DeleteObject(region);
                region = 0;
            }
        }

        if (region == 0)
        {
            throw new InvalidOperationException("Could not create the overlay region.");
        }

        if (SetWindowRgn(hwnd, region, true) == 0)
        {
            _ = DeleteObject(region); // Windows owns the region only after success.
            throw new InvalidOperationException("Could not apply the overlay region.");
        }
    }

    public const int WmWindowPosChanging = 0x46;

    /// <summary>Where a pending WM_WINDOWPOSCHANGING would put the window, or null if it stays put.</summary>
    public static PixelRect? GetProposedBounds(nint hwnd, nint message)
    {
        var position = Marshal.PtrToStructure<WindowPosition>(message);
        if ((position.Flags & (SwpNoMove | SwpNoSize)) == (SwpNoMove | SwpNoSize) || GetBounds(hwnd) is not { } now)
        {
            return null;
        }

        bool moves = (position.Flags & SwpNoMove) == 0, sizes = (position.Flags & SwpNoSize) == 0;
        int left = moves ? position.X : now.Left, top = moves ? position.Y : now.Top;
        return new PixelRect(
            left, top,
            left + (sizes ? position.Width : (int)now.Width), top + (sizes ? position.Height : (int)now.Height));
    }

    /// <summary>Keeps the window where it is for this message. Other changes in it still apply.</summary>
    public static void HoldPosition(nint message)
    {
        var position = Marshal.PtrToStructure<WindowPosition>(message);
        position.Flags |= SwpNoMove | SwpNoSize;
        Marshal.StructureToPtr(position, message, false);
    }

    /// <summary>Waits until everything submitted so far is on screen.</summary>
    public static void WaitForComposition() => _ = DwmFlush();

    /// <summary>Matches an ordinary window's title bar to its content. Older Windows versions ignore it.</summary>
    public static void DarkTitleBar(nint hwnd, bool dark)
    {
        const uint UseImmersiveDarkMode = 20;
        int value = dark ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, UseImmersiveDarkMode, &value, sizeof(int));
    }

    /// <summary>Rounds a window without a title bar and gives it a shadow, as Windows 11 does for its own. Older versions ignore it.</summary>
    public static void RoundCorners(nint hwnd)
    {
        const uint WindowCornerPreference = 33;
        int round = 2;
        _ = DwmSetWindowAttribute(hwnd, WindowCornerPreference, &round, sizeof(int));
    }

    /// <summary>Asks Windows to leave a window out of recordings while it stays visible. False when Windows refuses.</summary>
    public static bool ExcludeFromCapture(nint hwnd, bool excluded)
    {
        const uint Everywhere = 0, NotInCapture = 0x11;
        return SetWindowDisplayAffinity(hwnd, excluded ? NotInCapture : Everywhere);
    }

    /// <summary>Leaves a window as it is, but keeps it off the screen and out of pictures of the screen.</summary>
    public static void Cloak(nint hwnd, bool cloaked)
    {
        const uint DwmCloak = 13;
        int value = cloaked ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DwmCloak, &value, sizeof(int));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowPosition
    {
        public nint Window, After;
        public int X, Y, Width, Height;
        public uint Flags;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowDisplayAffinity(nint hwnd, uint affinity);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, uint attribute, void* value, uint size);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmFlush();

    /// <summary>Valid only until the next display change, so never keep it.</summary>
    public static nint GetMonitor(nint hwnd) => DesktopObserver.MonitorFromWindow(hwnd, 0);

    /// <summary>Zero means the handle is no longer valid.</summary>
    public static int GetDpi(nint hwnd) => (int)GetDpiForWindow(hwnd);

    public static PixelRect? GetBounds(nint hwnd)
    {
        PixelRect rect; // Four sequential ints, identical to a native RECT.
        return GetWindowRect(hwnd, &rect) ? rect : null;
    }

    /// <summary>Screen bounds of the clipped shape, or of the whole window when it is not clipped.</summary>
    public static PixelRect? GetVisibleBounds(nint hwnd)
    {
        PixelRect box;
        return GetBounds(hwnd) is not { } window ? null
            : GetWindowRgnBox(hwnd, &box) == 0 ? window
            : new PixelRect(
                window.Left + box.Left, window.Top + box.Top, window.Left + box.Right, window.Top + box.Bottom);
    }

    /// <summary>Whether Windows still limits the window to a shape.</summary>
    public static bool IsClipped(nint hwnd)
    {
        PixelRect box;
        return GetWindowRgnBox(hwnd, &box) != 0;
    }

    /// <summary>For tests: takes the shape away, as something outside Island might.</summary>
    internal static void Unclip(nint hwnd) => _ = SetWindowRgn(hwnd, 0, false);

    private static void Check(bool success)
    {
        if (!success)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, uint flags);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint hwnd, PixelRect* rect);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowRgnBox(nint hwnd, PixelRect* box);

    [LibraryImport("user32.dll")]
    private static partial int SetWindowRgn(nint hwnd, nint region, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateRectRgn(int left, int top, int right, int bottom);

    [LibraryImport("gdi32.dll")]
    private static partial int CombineRgn(nint target, nint first, nint second, int mode);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateRoundRectRgn(int left, int top, int right, int bottom, int w, int h);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint handle);
}
