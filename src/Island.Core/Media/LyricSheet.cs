using System.Globalization;
using System.Text.RegularExpressions;

namespace Island.Core.Media;

public sealed record LyricLine(TimeSpan At, string Text);

/// <summary>The words of one song with the moment each line starts. They come from outside, so they are bounded and cleaned.</summary>
public sealed partial class LyricSheet
{
    public const int MaximumLines = 1000;

    private LyricSheet(IReadOnlyList<LyricLine> lines) => Lines = lines;

    /// <summary>In order of time. An empty text is a pause.</summary>
    public IReadOnlyList<LyricLine> Lines { get; }

    /// <summary>Reads the LRC format. Null when no line has a time.</summary>
    public static LyricSheet? Parse(string? text)
    {
        var lines = new List<LyricLine>();
        TimeSpan offset = TimeSpan.Zero;
        foreach (string line in (text ?? string.Empty).Split('\n').Take(MaximumLines))
        {
            if (Offset().Match(line) is { Success: true } shift
                && int.TryParse(shift.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int milliseconds))
            {
                offset = TimeSpan.FromMilliseconds(milliseconds);
                continue;
            }

            // A repeated line can carry several times. Times of single words are left out.
            Match times = Times().Match(line);
            string words = NowPlaying.Clean(Word().Replace(line[times.Length..], string.Empty));
            foreach (System.Text.RegularExpressions.Capture time in times.Groups[1].Captures)
            {
                string[] parts = time.Value.Split(':');
                double seconds = double.Parse(parts[1].Replace(',', '.'), CultureInfo.InvariantCulture);
                lines.Add(new LyricLine(TimeSpan.FromSeconds((60 * int.Parse(parts[0], CultureInfo.InvariantCulture)) + seconds), words));
            }
        }

        if (lines.Count == 0)
        {
            return null;
        }

        // A positive offset shows the words earlier.
        return new LyricSheet([.. lines.Select(l => l with { At = l.At > offset ? l.At - offset : TimeSpan.Zero }).OrderBy(l => l.At).Take(MaximumLines)]);
    }

    /// <summary>The line that is being sung, or -1 before the first.</summary>
    public int IndexAt(TimeSpan position)
    {
        int low = 0, high = Lines.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            (low, high) = Lines[middle].At <= position ? (middle + 1, high) : (low, middle);
        }

        return low - 1;
    }

    /// <summary>How long the line at a position stays. Null on the last one.</summary>
    public TimeSpan? UntilNext(TimeSpan position)
    {
        int next = IndexAt(position) + 1;
        return next < Lines.Count ? Lines[next].At - position : null;
    }

    [GeneratedRegex(@"^\s*\[offset:\s*([+-]?\d{1,6})\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex Offset();

    [GeneratedRegex(@"^\s*(?:\[(\d{1,3}:\d{1,2}(?:[.,]\d{1,3})?)\]\s*)*")]
    private static partial Regex Times();

    [GeneratedRegex(@"<\d{1,3}:\d{1,2}(?:[.,]\d{1,3})?>")]
    private static partial Regex Word();
}

/// <summary>What to ask a lyrics service for. Only the name of the song and the artist ever leave the PC.</summary>
public sealed partial record LyricsQuery(string Title, string Artist, int? Seconds)
{
    /// <summary>Shorter ones are advertisements and jingles.</summary>
    private static readonly TimeSpan Shortest = TimeSpan.FromSeconds(45);

    /// <summary>Null when there is nothing useful to ask.</summary>
    public static LyricsQuery? For(NowPlaying song)
    {
        ArgumentNullException.ThrowIfNull(song);
        string title = Extra().Replace(song.Title, string.Empty).Trim();
        string artist = Topic().Replace(song.Artist, string.Empty).Trim();
        return title.Length == 0 || artist.Length == 0 || (song.Duration > TimeSpan.Zero && song.Duration < Shortest)
            ? null
            : new LyricsQuery(title, artist, song.Duration > TimeSpan.Zero ? (int)Math.Round(song.Duration.TotalSeconds) : null);
    }

    public string ToQueryString() =>
        $"?track_name={Uri.EscapeDataString(Title)}&artist_name={Uri.EscapeDataString(Artist)}{(Seconds is { } s ? $"&duration={s}" : string.Empty)}";

    /// <summary>What video sites add to a title. "(Live)" and "(Remix)" stay, because those are other songs.</summary>
    [GeneratedRegex(@"\s*[\(\[][^\)\]]*\b(?:official|lyrics?|audio|video|visuali[sz]er|hd|4k)\b[^\)\]]*[\)\]]", RegexOptions.IgnoreCase)]
    private static partial Regex Extra();

    [GeneratedRegex(@"\s+-\s+Topic$")]
    private static partial Regex Topic();
}
