using System.Runtime.InteropServices;
using Island.Core.Geometry;

namespace Island.Windows.Displays;

/// <summary>The parts of Windows Graphics Capture that have no managed form. The caller owns every returned pointer.</summary>
public static unsafe partial class CaptureNative
{
    private const uint BgraSupport = 0x20, VideoSupport = 0x800;
    private static readonly Guid ItemInterop = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    private static readonly Guid CaptureItem = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid DxgiDevice = new("54EC77FA-1377-44E6-8C32-88FD5F44C84C");

    /// <summary>An IGraphicsCaptureItem for the display with exactly these bounds, or 0 when there is none any more.</summary>
    public static nint CreateItem(PixelRect display)
    {
        var bounds = new NativeRect { Left = display.Left, Top = display.Top, Right = display.Right, Bottom = display.Bottom };
        nint monitor = MonitorFromRect(in bounds, 0);
        var info = new MonitorInfo { Size = sizeof(MonitorInfo) };
        return monitor == 0 || !GetMonitorInfoW(monitor, ref info)
            || new PixelRect(info.Bounds.Left, info.Bounds.Top, info.Bounds.Right, info.Bounds.Bottom) != display
                ? 0 : Create(4, monitor);
    }

    /// <summary>The same for one window. Used to check recording without recording a display.</summary>
    public static nint CreateWindowItem(nint hwnd) => Create(3, hwnd);

    /// <summary>An IDirect3DDevice on the default graphics adapter.</summary>
    public static nint CreateDevice()
    {
        Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, 1, 0, BgraSupport | VideoSupport, 0, 0, 7, out nint device, 0, 0));
        try
        {
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device, in DxgiDevice, out nint dxgi));
            try
            {
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out nint result));
                return result;
            }
            finally
            {
                _ = Marshal.Release(dxgi);
            }
        }
        finally
        {
            _ = Marshal.Release(device);
        }
    }

    private static nint Create(int slot, nint target)
    {
        const string Name = "Windows.Graphics.Capture.GraphicsCaptureItem";
        Marshal.ThrowExceptionForHR(WindowsCreateString(Name, Name.Length, out nint name));
        nint factory = 0;
        try
        {
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(name, in ItemInterop, out factory));
            nint item = 0;
            fixed (Guid* id = &CaptureItem)
            {
                Marshal.ThrowExceptionForHR(((delegate* unmanaged<nint, nint, Guid*, nint*, int>)(*(void***)factory)[slot])(factory, target, id, &item));
            }

            return item;
        }
        finally
        {
            _ = WindowsDeleteString(name);
            if (factory != 0)
            {
                _ = Marshal.Release(factory);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Bounds, Work;
        public uint Flags;
    }

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromRect(in NativeRect bounds, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [LibraryImport("d3d11.dll")]
    private static partial int D3D11CreateDevice(
        nint adapter, int driver, nint software, uint flags, nint levels, uint count, uint version, out nint device, nint level, nint context);

    [LibraryImport("d3d11.dll")]
    private static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint device);

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int WindowsCreateString(string text, int length, out nint result);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint text);

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(nint name, in Guid id, out nint factory);
}
