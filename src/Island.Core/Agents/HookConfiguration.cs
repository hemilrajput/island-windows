using System.Text.Json;
using System.Text.Json.Nodes;

namespace Island.Core.Agents;

/// <summary>
/// Adds and removes Island's own Claude Code hook entries, leaving everything else as it was.
/// Entries are recognised by their exact arguments, so no separate record can go out of date.
/// </summary>
public static class HookConfiguration
{
    private static readonly string[] Arguments = ["hook", "claude"];

    private static readonly (string Event, string? Matcher)[] Events =
    [
        ("UserPromptSubmit", null),
        ("Notification", "permission_prompt|elicitation_dialog"),
        ("PostToolUse", null),
        ("Stop", null),
        ("StopFailure", null),
        ("Interrupt", null),
        ("SessionEnd", null),
    ];

    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static IEnumerable<string> EventNames => Events.Select(e => e.Event);

    /// <summary>Null when the file is not plain JSON of the expected shape and must be edited by hand.</summary>
    public static string? Connect(string? json, string executable)
    {
        if (Parse(json) is not { } root || !Remove(root))
        {
            return null; // Removing first makes a repeat or an updated path produce one entry.
        }

        if (root["hooks"] is not JsonObject hooks)
        {
            root["hooks"] = hooks = [];
        }

        foreach ((string name, string? matcher) in Events)
        {
            var group = new JsonObject();
            if (matcher is not null)
            {
                group["matcher"] = matcher;
            }

            group["hooks"] = new JsonArray(new JsonObject
            {
                ["type"] = "command",
                ["command"] = executable,
                ["args"] = new JsonArray([.. Arguments.Select(a => JsonValue.Create(a))]),
                ["timeout"] = 5,
                ["async"] = true,
            });
            if (hooks[name] is not JsonArray groups)
            {
                hooks[name] = groups = [];
            }

            groups.Add(group);
        }

        return root.ToJsonString(Format);
    }

    /// <summary>With <paramref name="executable"/>, only the entries that start that copy of Island.</summary>
    public static string? Disconnect(string? json, string? executable = null) =>
        Parse(json) is { } root && Remove(root, executable) ? root.ToJsonString(Format) : null;

    public static bool IsConnected(string? json, string? executable = null) =>
        Parse(json)?["hooks"] is JsonObject hooks
        && hooks.Any(e => (e.Value as JsonArray)?.Any(
            g => ((g as JsonObject)?["hooks"] as JsonArray)?.Any(h => IsOurs(h, executable)) == true) == true);

    private static JsonObject? Parse(string? json)
    {
        try
        {
            return string.IsNullOrWhiteSpace(json)
                ? []
                : JsonNode.Parse(json, null, new JsonDocumentOptions { AllowDuplicateProperties = false }) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool Remove(JsonObject root, string? executable = null)
    {
        if (root["hooks"] is null)
        {
            return true;
        }

        if (root["hooks"] is not JsonObject hooks)
        {
            return false;
        }

        foreach (string name in hooks.Select(h => h.Key).ToArray())
        {
            if (hooks[name] is not JsonArray groups)
            {
                return false;
            }

            bool removed = false;
            foreach (JsonNode? group in groups.ToArray())
            {
                if ((group as JsonObject)?["hooks"] is not JsonArray handlers)
                {
                    continue;
                }

                JsonNode?[] ours = [.. handlers.Where(h => IsOurs(h, executable))];
                foreach (JsonNode? handler in ours)
                {
                    handlers.Remove(handler);
                }

                if (ours.Length > 0 && handlers.Count == 0)
                {
                    groups.Remove(group);
                    removed = true;
                }
            }

            if (removed && groups.Count == 0)
            {
                hooks.Remove(name);
            }
        }

        if (hooks.Count == 0)
        {
            root.Remove("hooks");
        }

        return true;
    }

    private static bool IsOurs(JsonNode? handler, string? executable) =>
        handler is JsonObject o && o["command"] is JsonValue c && c.TryGetValue(out string? command)
        && Path.GetFileName(command.Replace('\\', '/')).Equals("island.exe", StringComparison.OrdinalIgnoreCase)
        && (executable is null || command.Replace('\\', '/').Equals(executable.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase))
        && o["args"] is JsonArray args && args.Count == Arguments.Length
        && args.Select(a => a is JsonValue v && v.TryGetValue(out string? s) ? s : null).SequenceEqual(Arguments);
}
