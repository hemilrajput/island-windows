using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using Island.Core.Protocol;
using Island.Windows.Ipc;

namespace Island.Windows.Tests;

public class LocalPipeTests
{
    private readonly string _endpoint = "Test" + Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Request_reaches_the_handler_with_the_real_sender()
    {
        uint sender = 0;
        using LocalReceiver receiver = Start((payload, process, _) =>
        {
            sender = process;
            return Task.FromResult(payload.ToArray());
        });
        Assert.Equal([1, 2, 3], await LocalSender.SendAsync(_endpoint, [1, 2, 3]));
        Assert.Equal((uint)Environment.ProcessId, sender);
    }

    [Fact]
    public async Task Hundred_concurrent_senders_are_all_served_or_released_quickly()
    {
        int handled = 0;
        using LocalReceiver receiver = Start((payload, _, _) =>
        {
            Interlocked.Increment(ref handled);
            return Task.FromResult(payload.ToArray());
        });
        var clock = Stopwatch.StartNew();
        byte[]?[] replies = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => LocalSender.SendAsync(_endpoint, [7])));
        Assert.InRange(clock.Elapsed.TotalSeconds, 0, 3);
        Assert.InRange(replies.Count(r => r is not null), 1, handled);
        Assert.NotNull(await LocalSender.SendAsync(_endpoint, [7]));
    }

    [Fact]
    public async Task Stalled_and_oversized_clients_do_not_block_others()
    {
        int handled = 0;
        using LocalReceiver receiver = Start((payload, _, _) =>
        {
            Interlocked.Increment(ref handled);
            return Task.FromResult(payload.ToArray());
        });
        var stalled = new List<NamedPipeClientStream>();
        for (int i = 0; i < LocalReceiver.Clients; i++)
        {
            NamedPipeClientStream client = Connect();
            await client.WriteAsync(new byte[] { 9, 0 }); // Half a header, then silence.
            stalled.Add(client);
        }

        Assert.Null(await LocalSender.SendAsync(_endpoint, [1]));
        await Task.Delay(LocalReceiver.Deadline + TimeSpan.FromMilliseconds(300));
        Assert.NotNull(await LocalSender.SendAsync(_endpoint, [1]));
        stalled.ForEach(c => c.Dispose());

        using NamedPipeClientStream oversized = Connect();
        await oversized.WriteAsync(new byte[] { 1, 0x20, 0, 0 });
        var reply = new byte[StatusProtocol.MaximumReplyBytes];
        int read = await oversized.ReadAsync(reply);
        Assert.Equal(StatusResult.Invalid, StatusProtocol.ReadReply(reply.AsMemory(4, read - 4))!.Result);
        Assert.Equal(1, handled);
    }

    [Fact]
    public void Name_cannot_be_shared_or_taken_over()
    {
        using (LocalReceiver receiver = Start(Echo))
        {
            Assert.Null(LocalReceiver.TryStart(_endpoint, Echo));

            // A same-user process may connect but may not add its own server instance.
            Assert.ThrowsAny<Exception>(() => new NamedPipeServerStream(
                PipeNative.GetName(_endpoint), PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances));
        }

        using NamedPipeServerStream squatter = new(PipeNative.GetName(_endpoint), PipeDirection.InOut, 1);
        Assert.Null(LocalReceiver.TryStart(_endpoint, Echo));
    }

    [Fact]
    public void Only_this_logon_is_granted_access_and_never_instance_creation()
    {
        using LocalReceiver receiver = Start(Echo);
        using NamedPipeClientStream client = Connect();
        var rules = client.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier));
        var rule = (PipeAccessRule)Assert.Single(rules.Cast<PipeAccessRule>());
        Assert.StartsWith("S-1-5-5-", rule.IdentityReference.Value);
        Assert.False(rule.PipeAccessRights.HasFlag(PipeAccessRights.CreateNewInstance));
    }

    [Fact]
    public async Task Missing_receiver_returns_within_the_budget()
    {
        var clock = Stopwatch.StartNew();
        Assert.Null(await LocalSender.SendAsync(_endpoint, [1]));
        Assert.InRange(clock.ElapsedMilliseconds, 0, 1000);
    }

    private static Task<byte[]> Echo(ReadOnlyMemory<byte> payload, uint process, CancellationToken token) =>
        Task.FromResult(payload.ToArray());

    private LocalReceiver Start(LocalReceiver.Handler handler) =>
        LocalReceiver.TryStart(_endpoint, handler) ?? throw new Win32Exception("The test receiver did not start.");

    private NamedPipeClientStream Connect()
    {
        var client = new NamedPipeClientStream(
            ".", PipeNative.GetName(_endpoint), PipeAccessRights.ReadWrite, PipeOptions.Asynchronous,
            TokenImpersonationLevel.Identification, HandleInheritability.None);
        client.Connect(1000);
        return client;
    }
}
