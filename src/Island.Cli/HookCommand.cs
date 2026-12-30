using Island.Core.Agents;
using Island.Core.Tasks;
using Island.Windows.Ipc;

namespace Island.Cli;

/// <summary>
/// Runs inside a coding tool. It must have no influence there: nothing on stdout or stderr, because
/// some tools feed that to the model, and always exit code 0, because others can block.
/// </summary>
internal static class HookCommand
{
    private static readonly TimeSpan ReadBudget = TimeSpan.FromSeconds(1);

    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            TaskSource? provider = args is [_, var name] ? name switch
            {
                "claude" => TaskSource.ClaudeCode,
                "codex" => TaskSource.Codex,
                _ => null,
            } : null;
            if (provider is { } p && await ReadInputAsync() is { } input && HookInput.Read(p, input) is { } signal)
            {
                _ = await LocalSender.SendAsync("Agent", AgentProtocol.Write(signal));
            }
        }
        catch (Exception)
        {
            // Deliberately silent: a status problem must never surface in the coding tool.
        }

        return 0;
    }

    private static async Task<ReadOnlyMemory<byte>?> ReadInputAsync()
    {
        using var limit = new CancellationTokenSource(ReadBudget);
        await using Stream stdin = Console.OpenStandardInput();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stdin.ReadAsync(chunk, limit.Token).AsTask().WaitAsync(limit.Token)) > 0)
        {
            if (buffer.Length + read > HookInput.MaximumBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
