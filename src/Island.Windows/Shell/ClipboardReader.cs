using System.Runtime.InteropServices;

namespace Island.Windows.Shell;

/// <summary>What was copied. Only one part is set. <see cref="Bitmap"/> is a device-independent bitmap without a file header.</summary>
public sealed record ClipboardContent(string? Text = null, IReadOnlyList<string>? Files = null, byte[]? Png = null, byte[]? Bitmap = null);

/// <summary>Tells a window about each new copy, with <see cref="Message"/>, until disposed.</summary>
public sealed partial class ClipboardListener : IDisposable
{
    public const int Message = 0x031D; // WM_CLIPBOARDUPDATE, posted.

    private readonly nint _window;

    private ClipboardListener(nint window) => _window = window;

    public static ClipboardListener? TryStart(nint window) => AddClipboardFormatListener(window) ? new ClipboardListener(window) : null;

    public void Dispose() => _ = RemoveClipboardFormatListener(_window);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AddClipboardFormatListener(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RemoveClipboardFormatListener(nint window);
}

/// <summary>
/// Reads the clipboard once, unless the app that copied asked for it not to be kept. Call it away from the UI
/// thread: the other app may take a while to hand over its content.
/// </summary>
public static unsafe partial class ClipboardReader
{
    private const uint UnicodeText = 13, Files = 15, DeviceIndependentBitmap = 8;
    private const int MaximumBitmap = 64 * 1024 * 1024;
    private const int MaximumFiles = 1000;

    /// <summary>Documented: its presence alone keeps content out of clipboard history.</summary>
    private static readonly uint Exclude = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");

    /// <summary>Documented: a DWORD, and zero means no.</summary>
    private static readonly uint CanInclude = RegisterClipboardFormatW("CanIncludeInClipboardHistory");

    /// <summary>An older convention that password managers still use.</summary>
    private static readonly uint Ignore = RegisterClipboardFormatW("Clipboard Viewer Ignore");

    private static readonly uint PngFormat = RegisterClipboardFormatW("PNG");

    /// <summary>Null when it is empty, excluded, busy or of a kind Island does not keep.</summary>
    public static ClipboardContent? Read(int maximumText, int maximumPicture)
    {
        // Another program often still has it open right after copying.
        for (int attempt = 0; !OpenClipboard(0); attempt++)
        {
            if (attempt == 10)
            {
                return null;
            }

            Thread.Sleep(20);
        }

        try
        {
            return IsExcluded() ? null
                : ReadFiles() is { Count: > 0 } files ? new ClipboardContent(Files: files)
                : ReadText(maximumText) is { Length: > 0 } text ? new ClipboardContent(Text: text)
                : IsClipboardFormatAvailable(UnicodeText) ? null // Too long. Do not fall back to a picture of it.
                : ReadBytes(PngFormat, maximumPicture) is { } png ? new ClipboardContent(Png: png)
                : ReadBytes(DeviceIndependentBitmap, MaximumBitmap) is { } bitmap ? new ClipboardContent(Bitmap: bitmap)
                : null;
        }
        finally
        {
            _ = CloseClipboard();
        }
    }

    private static bool IsExcluded()
    {
        if (IsClipboardFormatAvailable(Exclude) || IsClipboardFormatAvailable(Ignore))
        {
            return true;
        }

        // An unreadable answer counts as no.
        return IsClipboardFormatAvailable(CanInclude)
            && (ReadBytes(CanInclude, 4096) is not { Length: >= sizeof(int) } answer || BitConverter.ToInt32(answer) == 0);
    }

    private static string? ReadText(int maximum)
    {
        // One character more than allowed, so a longer text is noticed instead of cut.
        nint memory = IsClipboardFormatAvailable(UnicodeText) ? GetClipboardData(UnicodeText) : 0;
        char* first = memory == 0 ? null : (char*)GlobalLock(memory);
        if (first is null)
        {
            return null;
        }

        try
        {
            var all = new ReadOnlySpan<char>(first, (int)Math.Min(GlobalSize(memory) / sizeof(char), (nuint)maximum + 2));
            int end = all.IndexOf('\0');
            all = end < 0 ? all : all[..end];
            return all.Length > maximum ? null : all.ToString();
        }
        finally
        {
            _ = GlobalUnlock(memory);
        }
    }

    private static byte[]? ReadBytes(uint format, int maximum)
    {
        nint memory = format != 0 && IsClipboardFormatAvailable(format) ? GetClipboardData(format) : 0;
        nuint size = memory == 0 ? 0 : GlobalSize(memory);
        if (size == 0 || size > (nuint)maximum)
        {
            return null;
        }

        void* first = GlobalLock(memory);
        if (first is null)
        {
            return null;
        }

        try
        {
            return new ReadOnlySpan<byte>(first, (int)size).ToArray();
        }
        finally
        {
            _ = GlobalUnlock(memory);
        }
    }

    private static List<string>? ReadFiles()
    {
        nint drop = IsClipboardFormatAvailable(Files) ? GetClipboardData(Files) : 0;
        if (drop == 0)
        {
            return null;
        }

        uint count = DragQueryFileW(drop, uint.MaxValue, null, 0);
        var paths = new List<string>();
        for (uint i = 0; i < Math.Min(count, MaximumFiles); i++)
        {
            char[] path = new char[DragQueryFileW(drop, i, null, 0) + 1];
            fixed (char* buffer = path)
            {
                int length = (int)DragQueryFileW(drop, i, buffer, (uint)path.Length);
                if (length > 0)
                {
                    paths.Add(new string(path, 0, length));
                }
            }
        }

        return paths;
    }

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterClipboardFormatW(string name);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenClipboard(nint owner);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseClipboard();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsClipboardFormatAvailable(uint format);

    /// <summary>The memory belongs to the clipboard. Never free it.</summary>
    [LibraryImport("user32.dll")]
    private static partial nint GetClipboardData(uint format);

    [LibraryImport("kernel32.dll")]
    private static partial void* GlobalLock(nint memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalUnlock(nint memory);

    [LibraryImport("kernel32.dll")]
    private static partial nuint GlobalSize(nint memory);

    [LibraryImport("shell32.dll")]
    private static partial uint DragQueryFileW(nint drop, uint index, char* path, uint length);
}
