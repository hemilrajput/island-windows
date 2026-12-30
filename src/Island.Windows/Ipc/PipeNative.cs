using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Island.Windows.Ipc;

/// <summary>Native named-pipe creation and identity checks for this user's interactive logon only.</summary>
internal static unsafe partial class PipeNative
{
    /// <summary>Read and write data, attributes and permissions, without FILE_CREATE_PIPE_INSTANCE.</summary>
    public const uint ClientRights = 0x0012019B;

    private const uint CreateInstance = 0x4;
    private const uint WriteDac = 0x00040000;
    private const uint AccessDuplex = 3, Overlapped = 0x40000000, FirstInstance = 0x00080000;
    private const uint RejectRemoteClients = 8; // Byte mode and blocking wait are both zero.
    private const uint DaclSecurityInformation = 4, ProtectedDacl = 0x80000000;

    /// <summary>The suffix separates sessions and users. It is public and grants nothing.</summary>
    public static string GetName(string endpoint)
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        string user = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes(identity.User!.Value)).AsSpan(0, 8));
        return $"Island.{endpoint}.v1.{CurrentSession}.{user}";
    }

    public static uint CurrentSession =>
        ProcessIdToSessionId((uint)Environment.ProcessId, out uint session) ? session : throw new Win32Exception();

    /// <summary>
    /// Creates every instance up front, then removes the right to add more. Another process of the
    /// same user therefore cannot insert its own server beside this one. Throws if the name is taken.
    /// </summary>
    public static SafePipeHandle[] CreateServers(string name, int count, int inputBytes, int outputBytes)
    {
        string logon = GetLogonSid();
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        var handles = new List<SafePipeHandle>();
        try
        {
            using (var open = new Descriptor(Sddl(ClientRights | CreateInstance)))
            {
                var attributes = new SecurityAttributes { Length = (uint)sizeof(SecurityAttributes), Descriptor = open.Pointer };
                for (int i = 0; i < count; i++)
                {
                    SafePipeHandle handle = CreateNamedPipe(
                        $@"\\.\pipe\{name}", AccessDuplex | Overlapped | WriteDac | (i == 0 ? FirstInstance : 0),
                        RejectRemoteClients, (uint)count, (uint)outputBytes, (uint)inputBytes, 0, &attributes);
                    if (handle.IsInvalid)
                    {
                        throw new Win32Exception(Marshal.GetLastPInvokeError());
                    }

                    handles.Add(handle);
                }
            }

            using var closed = new Descriptor(Sddl(ClientRights));
            if (!SetKernelObjectSecurity(handles[0], DaclSecurityInformation | ProtectedDacl, closed.Pointer))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            return [.. handles];
        }
        catch
        {
            handles.ForEach(h => h.Dispose());
            throw;
        }

        string Sddl(uint rights) => $"O:{identity.User!.Value}D:P(A;;0x{rights:x};;;{logon})";
    }

    /// <summary>The process on the other end, if it belongs to this session.</summary>
    public static uint? GetClientProcess(SafePipeHandle pipe) =>
        GetNamedPipeClientSessionId(pipe, out uint session) && session == CurrentSession
        && GetNamedPipeClientProcessId(pipe, out uint process)
            ? process
            : null;

    public static bool ServerIsInThisSession(SafePipeHandle pipe) =>
        GetNamedPipeServerSessionId(pipe, out uint session) && session == CurrentSession;

    private static string GetLogonSid()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        uint length = 0;
        _ = GetTokenInformation(identity.AccessToken, 28, null, 0, &length); // TokenLogonSid
        byte[] buffer = new byte[length];
        fixed (byte* p = buffer)
        {
            if (length == 0 || !GetTokenInformation(identity.AccessToken, 28, p, length, &length))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            // TOKEN_GROUPS: a count, padding, then SID_AND_ATTRIBUTES entries.
            if (*(uint*)p == 0)
            {
                throw new InvalidOperationException("This process has no interactive logon.");
            }

            return new SecurityIdentifier(*(nint*)(p + sizeof(nint))).Value;
        }
    }

    private sealed class Descriptor : IDisposable
    {
        public Descriptor(string sddl)
        {
            if (!ConvertStringSecurityDescriptorToSecurityDescriptor(sddl, 1, out nint pointer, 0))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            Pointer = pointer;
        }

        public nint Pointer { get; }

        public void Dispose() => _ = LocalFree(Pointer);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public uint Length;
        public nint Descriptor;
        public int Inherit;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateNamedPipeW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafePipeHandle CreateNamedPipe(
        string name, uint openMode, uint pipeMode, uint instances, uint output, uint input, uint timeout,
        SecurityAttributes* attributes);

    [LibraryImport("advapi32.dll", EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ConvertStringSecurityDescriptorToSecurityDescriptor(
        string sddl, uint revision, out nint descriptor, nint size);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKernelObjectSecurity(SafePipeHandle handle, uint information, nint descriptor);

    [LibraryImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetTokenInformation(
        SafeAccessTokenHandle token, int kind, byte* buffer, uint length, uint* needed);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ProcessIdToSessionId(uint process, out uint session);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientSessionId(SafePipeHandle pipe, out uint session);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint process);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerSessionId(SafePipeHandle pipe, out uint session);
}
