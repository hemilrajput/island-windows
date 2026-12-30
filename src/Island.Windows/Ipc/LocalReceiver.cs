using System.ComponentModel;
using System.IO.Pipes;
using Island.Core.Protocol;
using Microsoft.Win32.SafeHandles;

namespace Island.Windows.Ipc;

/// <summary>
/// Accepts one bounded request and sends one reply per connection. A fixed set of instances limits
/// concurrency, so no more than that many requests can ever be queued.
/// </summary>
public sealed class LocalReceiver : IDisposable
{
    public const int Clients = 8;
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(1);

    /// <summary>Receives the payload and sender process, and returns the reply payload.</summary>
    public delegate Task<byte[]> Handler(ReadOnlyMemory<byte> payload, uint process, CancellationToken token);

    private readonly CancellationTokenSource _stop = new();
    private readonly Handler _handler;
    private readonly NamedPipeServerStream[] _pipes;

    private LocalReceiver(string name, Handler handler)
    {
        _handler = handler;
        SafePipeHandle[] handles = PipeNative.CreateServers(
            name, Clients, StatusProtocol.MaximumRequestBytes, StatusProtocol.MaximumReplyBytes);
        _pipes = [.. handles.Select(h => new NamedPipeServerStream(PipeDirection.InOut, true, false, h))];
        foreach (NamedPipeServerStream pipe in _pipes)
        {
            _ = Task.Run(() => ServeAsync(pipe));
        }
    }

    /// <summary>Returns null when elevated, when the name is taken, or when access control cannot be applied.</summary>
    public static LocalReceiver? TryStart(string endpoint, Handler handler)
    {
        if (Environment.IsPrivilegedProcess)
        {
            return null; // Never read from lower-trust senders with administrator rights.
        }

        try
        {
            return new LocalReceiver(PipeNative.GetName(endpoint), handler);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        foreach (NamedPipeServerStream pipe in _pipes)
        {
            pipe.Dispose();
        }
    }

    private async Task ServeAsync(NamedPipeServerStream pipe)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await pipe.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                limit.CancelAfter(Deadline);
                await ExchangeAsync(pipe, limit.Token).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or OperationCanceledException or InvalidOperationException)
            {
                // A stalled, broken or departed client only costs its own connection.
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            try
            {
                pipe.Disconnect();
            }
            catch (Exception error) when (error is IOException or InvalidOperationException)
            {
                if (_stop.IsCancellationRequested)
                {
                    return;
                }
            }
        }
    }

    private async Task ExchangeAsync(NamedPipeServerStream pipe, CancellationToken token)
    {
        if (PipeNative.GetClientProcess(pipe.SafePipeHandle) is not { } process)
        {
            return;
        }

        var header = new byte[StatusProtocol.HeaderBytes];
        await pipe.ReadExactlyAsync(header, token).ConfigureAwait(false);
        byte[] reply;
        if (StatusProtocol.ReadLength(header, StatusProtocol.MaximumRequestBytes) is { } length)
        {
            var payload = new byte[length];
            await pipe.ReadExactlyAsync(payload, token).ConfigureAwait(false);
            reply = await _handler(payload, process, token).ConfigureAwait(false);
        }
        else
        {
            reply = StatusProtocol.WriteReply(new StatusReply(null, StatusResult.Invalid));
        }

        await pipe.WriteAsync(StatusProtocol.Frame(reply), token).ConfigureAwait(false);

        // Disconnecting discards unread data, so wait for the client to close first.
        _ = await pipe.ReadAsync(header, token).ConfigureAwait(false);
    }
}
