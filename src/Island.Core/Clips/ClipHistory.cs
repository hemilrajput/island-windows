using System.Text.Json;

namespace Island.Core.Clips;

/// <summary>Immutable history, newest first. The limits keep memory use small on a long day.</summary>
public sealed record ClipHistory(IReadOnlyList<ClipItem> Items)
{
    public const int MaximumItems = 100;
    public const int MaximumPinned = 50;
    public const int MaximumSize = 24 * 1024 * 1024;
    public const int MaximumPinnedSize = 8 * 1024 * 1024;
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(10);

    public static ClipHistory Empty { get; } = new([]);

    /// <summary>Copying something again moves it to the top and keeps its pin.</summary>
    public ClipHistory Add(ClipItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        ClipItem? known = Items.FirstOrDefault(item.Matches);
        ClipItem top = known is null ? item : known with { CopiedAt = item.CopiedAt };
        return Trim([top, .. Items.Where(i => i != known)]);
    }

    /// <summary>Unchanged when there is no room for another pin.</summary>
    public ClipHistory Pin(Guid id, bool pinned)
    {
        ClipItem[] pins = [.. Items.Where(i => i.IsPinned && i.Id != id)];
        ClipItem? item = Items.FirstOrDefault(i => i.Id == id);
        bool full = pins.Length >= MaximumPinned || pins.Sum(p => (long)p.Size) + (item?.Size ?? 0) > MaximumPinnedSize;
        return item is null || (pinned && full) ? this : new([.. Items.Select(i => i.Id == id ? i with { IsPinned = pinned } : i)]);
    }

    public ClipHistory Remove(Guid id) => new([.. Items.Where(i => i.Id != id)]);

    /// <summary>Pinned items stay.</summary>
    public ClipHistory Clear() => new([.. Items.Where(i => i.IsPinned)]);

    public ClipHistory Expire(DateTimeOffset now) => new([.. Items.Where(i => i.IsPinned || now - i.CopiedAt < Lifetime)]);

    /// <summary>Null when nothing will expire.</summary>
    public DateTimeOffset? NextExpiry => Items.Where(i => !i.IsPinned).Select(i => (DateTimeOffset?)(i.CopiedAt + Lifetime)).Min();

    /// <summary>Pinned first, then newest. Every word has to appear, in any order.</summary>
    public IReadOnlyList<ClipItem> Find(string? search)
    {
        string[] words = (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return [.. Items.Where(i => words.Length == 0
                || (i.Kind != ClipKind.Picture && words.All(w => i.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase))))
            .OrderByDescending(i => i.IsPinned)];
    }

    /// <summary>Only pinned items are ever written, and only encrypted.</summary>
    public byte[] WritePinned()
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteNumber("version", 1);
            w.WriteStartArray("pinned");
            foreach (ClipItem i in Items.Where(i => i.IsPinned))
            {
                w.WriteStartObject();
                w.WriteString("id", i.Id);
                w.WriteString("kind", i.Kind.ToString());
                w.WriteString("text", i.Text);
                w.WriteString("copied", i.CopiedAt);
                if (!i.Picture.IsEmpty)
                {
                    w.WriteBase64String("picture", i.Picture.Span);
                }

                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary>Null when the content is not valid. Nothing from it is ever echoed.</summary>
    public static ClipHistory? ReadPinned(ReadOnlyMemory<byte> utf8)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(utf8, new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = document.RootElement, pinned = root.GetProperty("pinned");
            if (root.GetProperty("version").GetInt32() != 1 || pinned.GetArrayLength() > MaximumPinned)
            {
                return null;
            }

            var items = new List<ClipItem>();
            foreach (JsonElement e in pinned.EnumerateArray())
            {
                string text = e.GetProperty("text").GetString() ?? "";
                byte[] picture = e.TryGetProperty("picture", out JsonElement p) ? p.GetBytesFromBase64() : [];
                if (!Enum.TryParse(e.GetProperty("kind").GetString(), out ClipKind kind) || !Enum.IsDefined(kind)
                    || text.Length is 0 or > ClipItem.MaximumText || picture.Length > ClipItem.MaximumPicture
                    || picture.Length > 0 != (kind == ClipKind.Picture))
                {
                    return null;
                }

                items.Add(new ClipItem(e.GetProperty("id").GetGuid(), kind, text, picture, e.GetProperty("copied").GetDateTimeOffset(), true));
            }

            return items.Sum(i => (long)i.Size) > MaximumPinnedSize ? null : new ClipHistory(items);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Drops the oldest unpinned items first. The newest one always stays.</summary>
    private static ClipHistory Trim(List<ClipItem> items)
    {
        long size = items.Sum(i => (long)i.Size);
        for (int i = items.Count - 1; i > 0 && (items.Count > MaximumItems || size > MaximumSize); i--)
        {
            if (!items[i].IsPinned)
            {
                size -= items[i].Size;
                items.RemoveAt(i);
            }
        }

        return new ClipHistory(items);
    }
}
