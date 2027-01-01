using System.Runtime.InteropServices;
using Island.Core.Geometry;

namespace Island.Windows.Windowing;

/// <summary>A live picture of another window inside one of Island's own. Windows draws it, and Island never sees a pixel.</summary>
public sealed unsafe partial class LiveThumbnail : IDisposable
{
    private nint _handle;

    private LiveThumbnail(nint handle) => _handle = handle;

    public static LiveThumbnail? Show(nint inside, long window) =>
        DwmRegisterThumbnail(inside, (nint)window, out nint handle) == 0 && handle != 0 ? new LiveThumbnail(handle) : null;

    /// <summary>Fits it into this part of the window, in pixels, and keeps its shape.</summary>
    public void Place(PixelRect room)
    {
        if (_handle == 0 || DwmQueryThumbnailSourceSize(_handle, out Extent source) != 0 || source.Width <= 0 || source.Height <= 0)
        {
            return;
        }

        double scale = Math.Min((double)room.Width / source.Width, (double)room.Height / source.Height);
        int width = Math.Max(1, (int)(source.Width * scale)), height = Math.Max(1, (int)(source.Height * scale));
        int left = room.Left + (((int)room.Width - width) / 2), top = room.Top + (((int)room.Height - height) / 2);
        var properties = new Properties
        {
            Flags = 0x1 | 0x4 | 0x8 | 0x10, Target = new PixelRect(left, top, left + width, top + height), Opacity = 255, Visible = 1,
        };
        _ = DwmUpdateThumbnailProperties(_handle, &properties);
    }

    public void Dispose()
    {
        if (_handle != 0)
        {
            _ = DwmUnregisterThumbnail(_handle);
            _handle = 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Extent
    {
        public int Width, Height;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Properties
    {
        public uint Flags;
        public PixelRect Target, Source;
        public byte Opacity;
        public int Visible, ClientOnly;
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmRegisterThumbnail(nint destination, nint source, out nint thumbnail);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmUnregisterThumbnail(nint thumbnail);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmQueryThumbnailSourceSize(nint thumbnail, out Extent size);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmUpdateThumbnailProperties(nint thumbnail, Properties* properties);
}
