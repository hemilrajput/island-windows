using System.Runtime.InteropServices;

namespace Island.Windows.Shell;

public enum ProtectedFileState { Missing, Read, Unreadable }

/// <summary>
/// A small file only this Windows account can read. Another account, or a copy on another PC, gets nothing.
/// It does not protect against programs this user runs.
/// </summary>
public sealed unsafe partial class ProtectedFile(string path)
{
    public const int MaximumBytes = 1024 * 1024;

    private const uint NoPrompt = 1;

    public ProtectedFileState TryRead(out byte[] content)
    {
        content = [];
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists)
            {
                return ProtectedFileState.Missing;
            }

            if (file.Length > MaximumBytes || Transform(File.ReadAllBytes(path), protect: false) is not { } plain)
            {
                return ProtectedFileState.Unreadable;
            }

            content = plain;
            return ProtectedFileState.Read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return ProtectedFileState.Unreadable;
        }
    }

    /// <summary>Replaces the file in one step, so a crash leaves the old or the new content, never half of it.</summary>
    /// <returns>False when nothing was saved.</returns>
    public bool TryWrite(ReadOnlySpan<byte> content)
    {
        string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            if (Transform(content.ToArray(), protect: true) is not { } sealedBytes || sealedBytes.Length > MaximumBytes)
            {
                return false;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(sealedBytes);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>Moves an unreadable file aside, so saving again cannot destroy it.</summary>
    public void SetAside()
    {
        try
        {
            File.Move(path, path + ".unreadable", overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static byte[]? Transform(byte[] input, bool protect)
    {
        fixed (byte* first = input)
        {
            byte empty = 0;
            var source = new Blob { Size = (uint)input.Length, Data = first is null ? &empty : first };
            Blob result = default;
            bool done = protect
                ? CryptProtectData(&source, null, null, 0, 0, NoPrompt, &result)
                : CryptUnprotectData(&source, null, null, 0, 0, NoPrompt, &result);
            if (!done)
            {
                return null;
            }

            try
            {
                return new ReadOnlySpan<byte>(result.Data, (int)result.Size).ToArray();
            }
            finally
            {
                new Span<byte>(result.Data, (int)result.Size).Clear();
                _ = LocalFree((nint)result.Data);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public uint Size;
        public byte* Data;
    }

    [LibraryImport("crypt32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptProtectData(
        Blob* source, char* description, Blob* entropy, nint reserved, nint prompt, uint flags, Blob* result);

    [LibraryImport("crypt32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptUnprotectData(
        Blob* source, char** description, Blob* entropy, nint reserved, nint prompt, uint flags, Blob* result);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
