using Island.Core.Media;

namespace Island.Core.Clips;

public enum ClipKind { Text, Link, Files, Picture }

/// <summary>
/// One copied thing. Personal, so it is only for displays that allow details. <see cref="Text"/> is the exact
/// text, one path per line for files, or the size of a picture. <see cref="Picture"/> is an encoded PNG.
/// </summary>
public sealed record ClipItem(Guid Id, ClipKind Kind, string Text, ReadOnlyMemory<byte> Picture, DateTimeOffset CopiedAt, bool IsPinned)
{
    public const int MaximumText = 100_000;
    public const int MaximumPicture = 8 * 1024 * 1024;
    private const int PreviewLength = 300;

    /// <summary>Memory it takes, roughly.</summary>
    public int Size => Text.Length * sizeof(char) + Picture.Length;

    /// <summary>Safe to draw on one line. Hidden and reordering characters are gone.</summary>
    public string Preview => NowPlaying.Clean(Text.Length > PreviewLength ? Text[..PreviewLength] : Text);

    /// <summary>Null when there is nothing worth keeping, or something that must not be kept.</summary>
    public static ClipItem? FromText(string? text, DateTimeOffset now) =>
        string.IsNullOrWhiteSpace(text) || text.Length > MaximumText || HoldsPrivateKey(text) ? null
            : new(Guid.NewGuid(), IsLink(text) ? ClipKind.Link : ClipKind.Text, text, default, now, false);

    public static ClipItem? FromFiles(IReadOnlyList<string> paths, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(paths);
        string text = string.Join('\n', paths);
        return paths.Count == 0 || text.Length > MaximumText ? null
            : new(Guid.NewGuid(), ClipKind.Files, text, default, now, false);
    }

    public static ClipItem? FromPicture(ReadOnlyMemory<byte> png, int width, int height, DateTimeOffset now) =>
        png.Length is 0 or > MaximumPicture ? null
            : new(Guid.NewGuid(), ClipKind.Picture, $"{width} × {height}", png, now, false);

    /// <summary>Same content, whenever it was copied.</summary>
    public bool Matches(ClipItem other) =>
        other is not null && Kind == other.Kind && Text == other.Text && Picture.Span.SequenceEqual(other.Picture.Span);

    private static bool HoldsPrivateKey(string text) => text.Contains("PRIVATE KEY-----", StringComparison.Ordinal)
        || text.Contains("PuTTY-User-Key-File", StringComparison.Ordinal);

    private static bool IsLink(string text)
    {
        string link = text.Trim();
        return link.Length <= 2048 && !link.Any(char.IsWhiteSpace)
            && (link.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || link.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            && Uri.TryCreate(link, UriKind.Absolute, out Uri? address) && address.Host.Length > 0;
    }
}
