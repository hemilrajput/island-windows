using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Island.Core.Tasks;

namespace Island.Core.Protocol;

public enum StatusResult { Accepted, Duplicate, Ignored, Invalid, Disabled, UnsupportedVersion, Busy }

/// <summary>Exactly one of <see cref="Report"/> and <see cref="Error"/> is set.</summary>
public sealed record StatusRequest(TaskReport? Report, StatusResult? Error, Guid? EventId);

public sealed record StatusReply(Guid? EventId, StatusResult Result);

/// <summary>Version 1 wire format. Fields and limits are owned by INTEGRATIONS.md section 1.</summary>
public static class StatusProtocol
{
    public const int Version = 1;
    public const int MaximumRequestBytes = 8192;
    public const int MaximumReplyBytes = 512;
    public const int HeaderBytes = 4;

    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    /// <summary>Prefixes a payload with its unsigned little-endian length.</summary>
    public static byte[] Frame(ReadOnlySpan<byte> payload)
    {
        var frame = new byte[HeaderBytes + payload.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(frame, (uint)payload.Length);
        payload.CopyTo(frame.AsSpan(HeaderBytes));
        return frame;
    }

    /// <summary>Returns null for a zero or oversized length, before any buffer is reserved.</summary>
    public static int? ReadLength(ReadOnlySpan<byte> header, int maximum)
    {
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(header);
        return length == 0 || length > (uint)maximum ? null : (int)length;
    }

    /// <summary>Checks shape and types only. <see cref="TaskReport.IsValid"/> checks meaning.</summary>
    public static StatusRequest ReadRequest(ReadOnlyMemory<byte> utf8)
    {
        Guid? eventId = null;
        if (utf8.Length > MaximumRequestBytes || FlatObject.Read(utf8, StrictUtf8) is not { } o)
        {
            return new StatusRequest(null, StatusResult.Invalid, null);
        }

        eventId = o.Uuid("eventId");
        if (o.Integer("version") is not { } version)
        {
            return Fail(StatusResult.Invalid);
        }

        if (version != Version)
        {
            return Fail(StatusResult.UnsupportedVersion);
        }

        TaskSource? source = o.Text("source") switch
        {
            "buildCli" => TaskSource.BuildCli,
            "codex" => TaskSource.Codex,
            "claudeCode" => TaskSource.ClaudeCode,
            _ => null, // Synthetic is deliberately not accepted over the wire.
        };
        Guid? runId = o.Uuid("runId");
        long? sequence = o.Integer("sequence");
        string? project = o.Text("project");
        TaskActivity? activity = o.Enum<TaskActivity>("activity");
        TaskState? state = o.Enum<TaskState>("state");
        DateTimeOffset? occurredAt = ReadTime(o.Text("occurredAt"));
        long? exitCode = o.OptionalInteger("exitCode");
        long? progress = o.OptionalInteger("progress");
        if (eventId is null || runId is null || sequence is null || source is null || project is null
            || activity is null || state is null || occurredAt is null || !o.IsComplete
            || exitCode is < int.MinValue or > int.MaxValue || progress is < 0 or > 100)
        {
            return Fail(StatusResult.Invalid);
        }

        return new StatusRequest(
            new TaskReport(
                eventId.Value, runId.Value, sequence.Value, source.Value, project, activity.Value, state.Value,
                occurredAt.Value, (int?)exitCode, (int?)progress),
            null, eventId);

        StatusRequest Fail(StatusResult error) => new(null, error, eventId);
    }

    public static byte[] WriteRequest(TaskReport report, bool indented = false)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Write(indented, w =>
        {
            w.WriteNumber("version", Version);
            w.WriteString("eventId", report.EventId);
            w.WriteString("runId", report.RunId);
            w.WriteNumber("sequence", report.Sequence);
            w.WriteString("source", Name(report.Source));
            w.WriteString("project", report.Project);
            w.WriteString("activity", Name(report.Activity));
            w.WriteString("state", Name(report.State));
            w.WriteString("occurredAt", report.OccurredAt.UtcDateTime.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
            if (report.ExitCode is { } exitCode)
            {
                w.WriteNumber("exitCode", exitCode);
            }

            if (report.Progress is { } progress)
            {
                w.WriteNumber("progress", progress);
            }
        });
    }

    public static byte[] WriteReply(StatusReply reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        return Write(false, w =>
        {
            w.WriteNumber("version", Version);
            if (reply.EventId is { } id)
            {
                w.WriteString("eventId", id);
            }

            w.WriteString("result", Name(reply.Result));
        });
    }

    public static StatusReply? ReadReply(ReadOnlyMemory<byte> utf8)
    {
        if (utf8.Length > MaximumReplyBytes || FlatObject.Read(utf8, StrictUtf8) is not { } o
            || o.Integer("version") != Version)
        {
            return null;
        }

        Guid? id = o.Uuid("eventId");
        return o.Enum<StatusResult>("result") is { } result && o.IsComplete ? new StatusReply(id, result) : null;
    }

    internal static byte[] Write(bool indented, Action<Utf8JsonWriter> body)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented }))
        {
            writer.WriteStartObject();
            body(writer);
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }

    internal static string Name<T>(T value) where T : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    private static DateTimeOffset? ReadTime(string? text) =>
        text is not null && text.Length <= 40 && text.EndsWith('Z')
        && DateTimeOffset.TryParseExact(
            text, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out DateTimeOffset time)
            ? time
            : null;
}

/// <summary>A JSON object holding only scalars, with each key consumed once.</summary>
internal sealed class FlatObject
{
    private readonly Dictionary<string, JsonElement> _values;
    private bool _malformed;

    private FlatObject(Dictionary<string, JsonElement> values) => _values = values;

    /// <summary>False when an unknown key remains or an optional value had the wrong type.</summary>
    public bool IsComplete => !_malformed && _values.Count == 0;

    public static FlatObject? Read(ReadOnlyMemory<byte> utf8, UTF8Encoding strict)
    {
        try
        {
            _ = strict.GetCharCount(utf8.Span); // JsonDocument checks string encoding lazily.
            using JsonDocument document = JsonDocument.Parse(
                utf8, new JsonDocumentOptions { MaxDepth = 1, AllowDuplicateProperties = false });
            return document.RootElement.ValueKind == JsonValueKind.Object
                ? new FlatObject(document.RootElement.EnumerateObject()
                    .ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.Ordinal))
                : null;
        }
        catch (Exception error) when (error is JsonException or DecoderFallbackException or InvalidOperationException)
        {
            return null;
        }
    }

    public string? Text(string key)
    {
        try
        {
            return _values.Remove(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }
        catch (InvalidOperationException)
        {
            return null; // An escaped lone surrogate.
        }
    }

    public Guid? Uuid(string key) =>
        Guid.TryParseExact(Text(key), "D", out Guid id) && id != Guid.Empty ? id : null;

    public long? Integer(string key) =>
        _values.Remove(key, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n)
            ? n
            : null;

    public long? OptionalInteger(string key)
    {
        bool present = _values.ContainsKey(key);
        long? value = Integer(key);
        _malformed |= present && value is null;
        return value;
    }

    public string? OptionalText(string key)
    {
        bool present = _values.ContainsKey(key);
        string? value = Text(key);
        _malformed |= present && value is null;
        return value;
    }

    public T? Enum<T>(string key) where T : struct, Enum
    {
        string? text = Text(key);
        foreach (T value in System.Enum.GetValues<T>())
        {
            if (StatusProtocol.Name(value) == text)
            {
                return value;
            }
        }

        return null;
    }
}
