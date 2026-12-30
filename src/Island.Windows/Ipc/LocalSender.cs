using System.IO.Pipes;
using System.Security.Principal;
using Island.Core.Protocol;

namespace Island.Windows.Ipc;

public static class LocalSender
{
    /// <summary>Total effort for one report, so a build or hook is never held up.</summary>
    public static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(300);

    /// <summary>Returns the reply payload, or null when Island is closed, busy or not trusted.</summary>
    public static async Task<byte[]?> SendAsync(string endpoint, byte[] payload)
    {
        using var limit = new CancellationTokenSource(Budget);
        try
        {
            // CurrentUserOnly verifies the pipe owner. Asking for exact rights avoids the
            // create-instance right that a generic write request would include.
            using var pipe = new NamedPipeClientStream(
                ".", PipeNative.GetName(endpoint), PipeAccessRights.ReadWrite,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
                TokenImpersonationLevel.Identification, HandleInheritability.None);
            await pipe.ConnectAsync(limit.Token).ConfigureAwait(false);
            if (!PipeNative.ServerIsInThisSession(pipe.SafePipeHandle))
            {
                return null;
            }

            await pipe.WriteAsync(StatusProtocol.Frame(payload), limit.Token).ConfigureAwait(false);
            var header = new byte[StatusProtocol.HeaderBytes];
            await pipe.ReadExactlyAsync(header, limit.Token).ConfigureAwait(false);
            if (StatusProtocol.ReadLength(header, StatusProtocol.MaximumReplyBytes) is not { } length)
            {
                return null;
            }

            var reply = new byte[length];
            await pipe.ReadExactlyAsync(reply, limit.Token).ConfigureAwait(false);
            return reply;
        }
        catch (Exception error) when (error is IOException or OperationCanceledException
            or UnauthorizedAccessException or TimeoutException or InvalidOperationException)
        {
            return null;
        }
    }
}
