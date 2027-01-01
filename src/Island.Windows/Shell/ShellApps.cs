using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Island.Windows.Shell;

/// <summary>A picture as rows of blue, green, red and alpha, from the top. The colours are multiplied by alpha.</summary>
public sealed record ShellPicture(byte[] Pixels, int Width, int Height);

/// <summary>What Windows knows about installed apps: name, program and picture. Keep the slow ones off the UI thread.</summary>
public static unsafe partial class ShellApps
{
    private static readonly Guid AppModel = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Link = new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25");
    private static readonly PropertyKey AppId = new(AppModel, 5), Target = new(Link, 2);

    /// <summary>The name for people and the program behind it. Nulls for what Windows does not say.</summary>
    public static (string? Name, string? Path) Describe(string appId)
    {
        try
        {
            if (Find<IShellItem2>($@"shell:AppsFolder\{appId}") is not { } item)
            {
                return default;
            }

            string? name = item.GetDisplayName(0, out nint text) == 0 ? Take(text) : null;
            PropertyKey target = Target;
            return (name, item.GetString(in target, out nint path) == 0 ? Take(path) : null);
        }
        catch (COMException)
        {
            return default;
        }
    }

    /// <summary>Windows names a program without a name of its own by its path, often from a known folder on.</summary>
    public static string? PathFrom(string appId)
    {
        ArgumentNullException.ThrowIfNull(appId);
        if (appId is [_, ':', '\\', ..])
        {
            return appId;
        }

        int end = appId.IndexOf('\\');
        return end > 0 && Guid.TryParseExact(appId[..end], "B", out Guid folder) && SHGetKnownFolderPath(in folder, 0, 0, out nint text) == 0 && Take(text) is { } place
            ? place + appId[end..] : null;
    }

    /// <summary>Of an installed app, or of a program when Windows does not list it.</summary>
    public static ShellPicture? ReadPicture(string? appId, string? path, int size)
    {
        foreach (string? place in new[] { appId is null ? null : $@"shell:AppsFolder\{appId}", path })
        {
            try
            {
                if (place is not null && Find<IShellItemImageFactory>(place) is { } factory
                    && factory.GetImage(new Extent { Width = size, Height = size }, 0x4, out nint bitmap) == 0 && bitmap != 0) // Icon only.
                {
                    try
                    {
                        if (Copy(bitmap) is { } picture)
                        {
                            return picture;
                        }
                    }
                    finally
                    {
                        _ = DeleteObject(bitmap);
                    }
                }
            }
            catch (COMException)
            {
                // The next place may have one.
            }
        }

        return null;
    }

    /// <summary>Starts it, or opens another window of it. False when Windows could not.</summary>
    public static bool Start(string? appId, string? path)
    {
        try
        {
            using Process? process = appId is not null && Find<IShellItem2>($@"shell:AppsFolder\{appId}") is not null
                ? Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { $@"shell:AppsFolder\{appId}" } })
                : path is not null ? Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }) : null;
            return process is not null;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or COMException or IOException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>The app a window says it belongs to.</summary>
    internal static string? ReadWindowApp(nint hwnd)
    {
        Guid type = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, in type, out IPropertyStore? store) != 0 || store is null)
        {
            return null;
        }

        Variant value = default;
        PropertyKey key = AppId;
        try
        {
            return store.GetValue(in key, &value) == 0 && value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) is { Length: > 0 } app ? app : null : null;
        }
        finally
        {
            _ = PropVariantClear(&value);
            _ = Marshal.ReleaseComObject(store);
        }
    }

    internal static string? ReadProcessApp(uint process) => Ask(process, static handle =>
    {
        uint length = 256;
        char* text = stackalloc char[256];
        return GetApplicationUserModelId(handle, &length, text) == 0 && length > 1 ? new string(text, 0, (int)length - 1) : null;
    });

    internal static string? ReadProcessPath(uint process) => Ask(process, static handle =>
    {
        uint length = 1024;
        char* text = stackalloc char[1024];
        return QueryFullProcessImageName(handle, 0, text, &length) != 0 ? new string(text, 0, (int)length) : null;
    });

    private static string? Ask(uint process, Func<nint, string?> question)
    {
        nint handle = OpenProcess(0x1000, 0, process); // Limited information only.
        if (handle == 0)
        {
            return null;
        }

        try
        {
            return question(handle);
        }
        finally
        {
            _ = CloseHandle(handle);
        }
    }

    private static T? Find<T>(string place)
        where T : class
    {
        Guid type = typeof(T).GUID;
        return SHCreateItemFromParsingName(place, 0, in type, out object? item) == 0 ? item as T : null;
    }

    private static string? Take(nint text)
    {
        string? value = Marshal.PtrToStringUni(text);
        Marshal.FreeCoTaskMem(text);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static ShellPicture? Copy(nint bitmap)
    {
        Bitmap info;
        if (GetObject(bitmap, sizeof(Bitmap), &info) == 0 || info.Width is <= 0 or > 1024 || info.Height is <= 0 or > 1024)
        {
            return null;
        }

        var header = new BitmapHeader { Size = (uint)sizeof(BitmapHeader), Width = info.Width, Height = -info.Height, Planes = 1, Bits = 32 };
        var pixels = new byte[info.Width * info.Height * 4];
        nint screen = GetDC(0);
        try
        {
            fixed (byte* at = pixels)
            {
                return GetDIBits(screen, bitmap, 0, (uint)info.Height, at, &header, 0) != 0 ? new ShellPicture(pixels, info.Width, info.Height) : null;
            }
        }
        finally
        {
            _ = ReleaseDC(0, screen);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private readonly struct PropertyKey(Guid set, uint id)
    {
        public readonly Guid Set = set;
        public readonly uint Id = id;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct Variant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public nint Pointer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Extent
    {
        public int Width, Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bitmap
    {
        public int Type, Width, Height, Stride;
        public ushort Planes, Bits;
        public nint Pixels;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, Bits;
        public uint Compression, ImageSize;
        public int HorizontalPpm, VerticalPpm;
        public uint Used, Important;
    }

    /// <summary>Method order is the native layout, so never reorder or remove one.</summary>
    [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem2
    {
        [PreserveSig] int BindToHandler(nint context, in Guid handler, in Guid type, out nint result);

        [PreserveSig] int GetParent(out nint parent);

        [PreserveSig] int GetDisplayName(uint form, out nint name);

        [PreserveSig] int GetAttributes(uint mask, out uint attributes);

        [PreserveSig] int Compare(nint other, uint hint, out int order);

        [PreserveSig] int GetPropertyStore(int flags, in Guid type, out nint store);

        [PreserveSig] int GetPropertyStoreWithCreateObject(int flags, nint create, in Guid type, out nint store);

        [PreserveSig] int GetPropertyStoreForKeys(nint keys, uint count, int flags, in Guid type, out nint store);

        [PreserveSig] int GetPropertyDescriptionList(in PropertyKey key, in Guid type, out nint list);

        [PreserveSig] int Update(nint context);

        [PreserveSig] int GetProperty(in PropertyKey key, out Variant value);

        [PreserveSig] int GetClsid(in PropertyKey key, out Guid value);

        [PreserveSig] int GetFileTime(in PropertyKey key, out long value);

        [PreserveSig] int GetInt32(in PropertyKey key, out int value);

        [PreserveSig] int GetString(in PropertyKey key, out nint value);
    }

    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(Extent size, int flags, out nint bitmap);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);

        [PreserveSig] int GetAt(uint index, out PropertyKey key);

        [PreserveSig] int GetValue(in PropertyKey key, Variant* value);

        [PreserveSig] int SetValue(in PropertyKey key, Variant* value);

        [PreserveSig] int Commit();
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        string name, nint context, in Guid type, [MarshalAs(UnmanagedType.IUnknown)] out object? item);

    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(nint hwnd, in Guid type, out IPropertyStore? store);

    [LibraryImport("shell32.dll")]
    private static partial int SHGetKnownFolderPath(in Guid folder, uint flags, nint token, out nint path);

    [LibraryImport("ole32.dll")]
    private static partial int PropVariantClear(Variant* value);

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, int inherit, uint process);

    [LibraryImport("kernel32.dll")]
    private static partial int CloseHandle(nint handle);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    private static partial int QueryFullProcessImageName(nint process, uint flags, char* name, uint* size);

    [LibraryImport("kernel32.dll")]
    private static partial int GetApplicationUserModelId(nint process, uint* length, char* id);

    [LibraryImport("gdi32.dll", EntryPoint = "GetObjectW")]
    private static partial int GetObject(nint handle, int size, Bitmap* result);

    [LibraryImport("gdi32.dll")]
    private static partial int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte* bits, BitmapHeader* info, uint usage);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteObject(nint handle);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint hwnd, nint dc);
}
