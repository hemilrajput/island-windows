using System.Text;
using System.Text.Json;
using Island.Core.Media;

namespace Island.Core.Notes;

public sealed record ToDo(Guid Id, string Text, bool IsDone);

/// <summary>Things to do and one free note, immutable, with their file format. The file is encrypted before it reaches the disk.</summary>
public sealed record NoteBook(IReadOnlyList<ToDo> Items, string Note)
{
    public const int Maximum = 200, MaximumNote = 10_000, MaximumBytes = 512 * 1024;

    public static NoteBook Empty { get; } = new([], string.Empty);

    public bool IsFull => Items.Count >= Maximum;

    public int Open => Items.Count(i => !i.IsDone);

    /// <summary>What is open first. Both parts keep the order in which they were written.</summary>
    public IEnumerable<ToDo> Arranged => Items.OrderBy(i => i.IsDone);

    /// <summary>Null when nothing readable is left of the text, or the list is full.</summary>
    public NoteBook? Add(string? text)
    {
        string clean = NowPlaying.Clean(text);
        return clean.Length == 0 || IsFull ? null : this with { Items = [.. Items, new ToDo(Guid.NewGuid(), clean, false)] };
    }

    public NoteBook Toggle(Guid id) => this with { Items = [.. Items.Select(i => i.Id == id ? i with { IsDone = !i.IsDone } : i)] };

    public NoteBook Remove(Guid id) => this with { Items = [.. Items.Where(i => i.Id != id)] };

    public NoteBook ClearDone() => this with { Items = [.. Items.Where(i => !i.IsDone)] };

    public NoteBook Write(string? note) => this with { Note = CleanNote(note) };

    public byte[] ToBytes()
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteNumber("version", 1);
            w.WriteString("note", Note);
            w.WriteStartArray("items");
            foreach (ToDo item in Items)
            {
                w.WriteStartObject();
                w.WriteString("id", item.Id);
                w.WriteString("text", item.Text);
                w.WriteBoolean("done", item.IsDone);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return stream.ToArray();
    }

    /// <summary>Null when the content is not a valid book. Nothing from it is ever echoed.</summary>
    public static NoteBook? Read(ReadOnlyMemory<byte> utf8)
    {
        if (utf8.Length > MaximumBytes)
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(utf8, new JsonDocumentOptions { MaxDepth = 4 });
            JsonElement root = document.RootElement, list = root.GetProperty("items");
            if (root.GetProperty("version").GetInt32() != 1 || list.GetArrayLength() > Maximum)
            {
                return null;
            }

            ToDo[] items = [.. list.EnumerateArray().Select(e =>
                new ToDo(e.GetProperty("id").GetGuid(), NowPlaying.Clean(e.GetProperty("text").GetString()), e.GetProperty("done").GetBoolean()))];
            return items.Any(i => i.Text.Length == 0) || items.Select(i => i.Id).Distinct().Count() != items.Length
                ? null : new NoteBook(items, CleanNote(root.GetProperty("note").GetString()));
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Lines and tabs stay. Other control characters could not be seen.</summary>
    private static string CleanNote(string? text)
    {
        var clean = new StringBuilder();
        foreach (Rune rune in (text ?? string.Empty).ReplaceLineEndings("\n").EnumerateRunes())
        {
            if (clean.Length + rune.Utf16SequenceLength > MaximumNote)
            {
                break;
            }

            if (!Rune.IsControl(rune) || rune.Value is '\n' or '\t')
            {
                clean.Append(rune);
            }
        }

        return clean.ToString();
    }
}
