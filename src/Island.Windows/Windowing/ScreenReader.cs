using System.Runtime.InteropServices;
using Island.Core.Capture;
using Island.Core.Geometry;

namespace Island.Windows.Windowing;

/// <summary>Copies part of the desktop once, only when the user asks for it. Keeps and logs nothing.</summary>
public static partial class ScreenReader
{
    private const uint SourceCopy = 0x00CC0020, IncludeLayered = 0x40000000;

    /// <summary>Null when Windows refuses, for example on the lock screen.</summary>
    public static ScreenPicture? Read(PixelRect area)
    {
        nint screen = GetDC(0); // Uses virtual desktop coordinates, so they may be negative.
        if (screen == 0)
        {
            return null;
        }

        try
        {
            return Read(screen, area);
        }
        finally
        {
            _ = ReleaseDC(0, screen);
        }
    }

    /// <summary>Waits until windows that were just hidden are gone from the screen.</summary>
    public static void WaitForScreen()
    {
        _ = DwmFlush();
        _ = DwmFlush();
    }

    internal static unsafe ScreenPicture? Read(nint source, PixelRect area)
    {
        if (!area.IsValid)
        {
            throw new ArgumentException("The area must have positive dimensions.", nameof(area));
        }

        int width = checked((int)area.Width), height = checked((int)area.Height);
        var pixels = new byte[checked(width * height * 4)];
        // A negative height puts the top row first.
        var header = new BitmapHeader { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        nint memory = CreateCompatibleDC(source), bitmap = 0, previous = 0;
        byte* bits = null;
        try
        {
            bitmap = memory == 0 ? 0 : CreateDIBSection(memory, in header, 0, out bits, 0, 0);
            if (bitmap == 0)
            {
                return null;
            }

            previous = SelectObject(memory, bitmap);
            if (previous == 0
                || !BitBlt(memory, 0, 0, width, height, source, area.Left, area.Top, SourceCopy | IncludeLayered) || !GdiFlush())
            {
                return null;
            }

            new ReadOnlySpan<byte>(bits, pixels.Length).CopyTo(pixels);
            return new ScreenPicture(width, height, pixels);
        }
        finally
        {
            if (previous != 0)
            {
                _ = SelectObject(memory, previous);
            }

            _ = bitmap != 0 && DeleteObject(bitmap);
            _ = memory != 0 && DeleteDC(memory);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, ImageSize;
        public int PixelsPerMeterX, PixelsPerMeterY;
        public uint Used, Important;
    }

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    private static unsafe partial nint CreateDIBSection(
        nint dc, in BitmapHeader header, uint usage, out byte* bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool BitBlt(
        nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GdiFlush();

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmFlush();
}
