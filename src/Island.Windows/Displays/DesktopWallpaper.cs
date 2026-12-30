using System.Runtime.InteropServices;
using Island.Core.Geometry;
using Island.Core.Looks;

namespace Island.Windows.Displays;

/// <summary>Which picture Windows shows on each display. Paths are used to open the file and never leave the app.</summary>
public sealed record WallpaperLayout(
    IReadOnlyList<(PixelRect Screen, string Path)> Pictures, WallpaperPosition Position, int BackgroundRgb);

public static class DesktopWallpaper
{
    /// <summary>Null when Windows does not say. Uses COM, so keep it off the UI thread.</summary>
    public static WallpaperLayout? Read()
    {
        try
        {
            var wallpaper = (IDesktopWallpaper)Activator.CreateInstance(
                Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"), throwOnError: true)!)!;
            var pictures = new List<(PixelRect, string)>();
            wallpaper.GetMonitorDevicePathCount(out uint count);
            for (uint i = 0; i < count; i++)
            {
                // Windows also lists displays that are not connected. Those have no rectangle.
                if (wallpaper.GetMonitorDevicePathAt(i, out string? monitor) == 0 && !string.IsNullOrEmpty(monitor)
                    && wallpaper.GetMonitorRect(monitor, out PixelRect screen) == 0 && screen.IsValid
                    && wallpaper.GetWallpaper(monitor, out string? path) == 0 && !string.IsNullOrEmpty(path))
                {
                    pictures.Add((screen, path));
                }
            }

            if (wallpaper.GetPosition(out int position) != 0 || !Enum.IsDefined((WallpaperPosition)position))
            {
                return null;
            }

            int colour = wallpaper.GetBackgroundColor(out uint value) == 0 // Stored as blue, green, red.
                ? (int)((value & 0xFF) << 16 | (value & 0xFF00) | (value >> 16 & 0xFF)) : 0;
            return new WallpaperLayout(pictures, (WallpaperPosition)position, colour);
        }
        catch (COMException)
        {
            return null;
        }
    }

    /// <summary>Method order is the native layout, so never reorder or remove one.</summary>
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        [PreserveSig]
        int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);

        [PreserveSig]
        int GetWallpaper(
            [MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] out string? path);

        [PreserveSig] int GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string? monitor);

        [PreserveSig] int GetMonitorDevicePathCount(out uint count);

        [PreserveSig] int GetMonitorRect([MarshalAs(UnmanagedType.LPWStr)] string monitor, out PixelRect rect);

        [PreserveSig] int SetBackgroundColor(uint color);

        [PreserveSig] int GetBackgroundColor(out uint color);

        [PreserveSig] int SetPosition(int position);

        [PreserveSig] int GetPosition(out int position);
    }
}
