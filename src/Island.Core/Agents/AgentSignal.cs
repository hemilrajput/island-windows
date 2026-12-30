using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Island.Core.Protocol;
using Island.Core.Tasks;

namespace Island.Core.Agents;

public enum AgentEvent { Started, Waiting, Resumed, Finished, Failed, Cancelled, SessionEnded }

/// <summary>
/// The whole adapter contract: who, which conversation, which turn and what happened. Session and
/// Turn are one-way hashes. There is no field for prompts, tools, paths or project names.
/// </summary>
public sealed record AgentSignal(TaskSource Provider, string Session, string? Turn, AgentEvent Event);

public static class AgentProtocol
{
    private const int KeyLength = 32;
    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    public static byte[] Write(AgentSignal signal)
    {
        ArgumentNullException.ThrowIfNull(signal);
        return StatusProtocol.Write(false, w =>
        {
            w.WriteNumber("version", StatusProtocol.Version);
            w.WriteString("provider", StatusProtocol.Name(signal.Provider));
            w.WriteString("session", signal.Session);
            if (signal.Turn is not null)
            {
                w.WriteString("turn", signal.Turn);
            }

            w.WriteString("event", StatusProtocol.Name(signal.Event));
        });
    }

    public static AgentSignal? Read(ReadOnlyMemory<byte> utf8)
    {
        if (utf8.Length > StatusProtocol.MaximumRequestBytes || FlatObject.Read(utf8, StrictUtf8) is not { } o
            || o.Integer("version") != StatusProtocol.Version)
        {
            return null;
        }

        TaskSource? provider = ParseProvider(o.Text("provider"));
        string? session = o.Text("session");
        string? turn = o.OptionalText("turn");
        return provider is { } p && IsKey(session) && (turn is null || IsKey(turn))
            && o.Enum<AgentEvent>("event") is { } e && o.IsComplete
                ? new AgentSignal(p, session!, turn, e)
                : null;
    }

    public static TaskSource? ParseProvider(string? name) => name switch
    {
        "codex" => TaskSource.Codex,
        "claudeCode" => TaskSource.ClaudeCode,
        _ => null,
    };

    /// <summary>Hides the original identifier while keeping equal inputs equal.</summary>
    public static string Key(string identifier) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identifier)))[..KeyLength];

    private static bool IsKey(string? text) =>
        text?.Length == KeyLength && text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

/// <summary>Reduces a tool's hook input to a signal. Everything not named here is dropped unread.</summary>
public static class HookInput
{
    public const int MaximumBytes = 4 * 1024 * 1024;

    public static AgentSignal? Read(TaskSource provider, ReadOnlyMemory<byte> utf8)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(utf8);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "session_id") is not { } session)
            {
                return null;
            }

            bool subagent = Text(root, "agent_id") is not null;
            AgentEvent? signal = (provider, Text(root, "hook_event_name")) switch
            {
                (_, "UserPromptSubmit") => AgentEvent.Started,
                (TaskSource.Codex, "PermissionRequest") => AgentEvent.Waiting,
                (TaskSource.ClaudeCode, "Notification")
                    when Text(root, "notification_type") is "permission_prompt" or "elicitation_dialog" => AgentEvent.Waiting,
                (_, "PostToolUse") => AgentEvent.Resumed,
                (_, "Stop") => AgentEvent.Finished,
                (TaskSource.ClaudeCode, "StopFailure") => AgentEvent.Failed,
                (_, "Interrupt") => AgentEvent.Cancelled,
                (_, "SessionEnd") => AgentEvent.SessionEnded,
                _ => null, // Includes SubagentStop, which never ends the main turn.
            };

            // A subagent may need the user, but nothing else it does describes the main turn.
            if (signal is not { } e || (subagent && e != AgentEvent.Waiting))
            {
                return null;
            }

            string? turn = Text(root, provider == TaskSource.Codex ? "turn_id" : "prompt_id");
            return new AgentSignal(
                provider, AgentProtocol.Key(session), turn is null ? null : AgentProtocol.Key(turn), e);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement root, string key) =>
        root.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String
        && value.GetString() is { Length: > 0 } text
            ? text
            : null;
}
