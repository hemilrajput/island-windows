using System.Text.Json;

namespace Island.Core.Time;

/// <summary>Immutable list with its file format. The file is encrypted before it reaches the disk.</summary>
public sealed record ReminderList(IReadOnlyList<Reminder> Items)
{
    public const int Maximum = 200;
    public const int MaximumBytes = 256 * 1024;

    public static ReminderList Empty { get; } = new([]);

    public bool IsFull => Items.Count >= Maximum;

    /// <summary>Unchanged when full.</summary>
    public ReminderList Add(Reminder reminder) => IsFull ? this : new([.. Items, reminder]);

    public ReminderList Remove(Guid id) => new([.. Items.Where(r => r.Id != id)]);

    /// <summary>Finished reminders that never repeat leave the list.</summary>
    public ReminderList Complete(Guid id, DateTimeOffset now, TimeZoneInfo zone) =>
        new([.. Items.Select(r => r.Id == id ? r.Complete(now) : r).Where(r => r.DueIn(zone) is not null)]);

    public ReminderList Snooze(Guid id, TimeSpan time, DateTimeOffset now) =>
        new([.. Items.Select(r => r.Id == id ? r.Snooze(time, now) : r)]);

    /// <summary>Soonest first.</summary>
    public IReadOnlyList<(Reminder Reminder, DateTimeOffset Due)> Upcoming(TimeZoneInfo zone) =>
        [.. Items.Select(r => (Reminder: r, Due: r.DueIn(zone))).Where(x => x.Due is not null)
            .Select(x => (x.Reminder, x.Due!.Value)).OrderBy(x => x.Value)];

    public byte[] Write()
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteNumber("version", 1);
            w.WriteStartArray("reminders");
            foreach (Reminder r in Items)
            {
                w.WriteStartObject();
                w.WriteString("id", r.Id);
                w.WriteString("text", r.Text);
                w.WriteString("start", r.Start);
                w.WriteString("repeat", r.Repeat.ToString());
                w.WriteString("handled", r.HandledAt);
                if (r.SnoozedUntil is { } until)
                {
                    w.WriteString("snoozed", until);
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary>Null when the content is not a valid list. Nothing from it is ever echoed.</summary>
    public static ReminderList? Read(ReadOnlyMemory<byte> utf8)
    {
        if (utf8.Length > MaximumBytes)
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(utf8, new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = document.RootElement;
            if (root.GetProperty("version").GetInt32() != 1 || root.GetProperty("reminders").GetArrayLength() > Maximum)
            {
                return null;
            }

            var items = new List<Reminder>();
            foreach (JsonElement e in root.GetProperty("reminders").EnumerateArray())
            {
                DateTimeOffset handled = e.GetProperty("handled").GetDateTimeOffset();
                if (!Enum.TryParse(e.GetProperty("repeat").GetString(), out ReminderRepeat repeat) || !Enum.IsDefined(repeat)
                    || Reminder.Create(e.GetProperty("text").GetString() ?? "", e.GetProperty("start").GetDateTime(), repeat, handled)
                        is not { } reminder)
                {
                    return null;
                }

                items.Add(reminder with
                {
                    Id = e.GetProperty("id").GetGuid(),
                    SnoozedUntil = e.TryGetProperty("snoozed", out JsonElement s) ? s.GetDateTimeOffset() : null,
                });
            }

            return new ReminderList(items);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }
}
