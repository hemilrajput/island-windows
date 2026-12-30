using System.Globalization;
using System.Text;
using System.Xml;
using Island.Core.Media;

namespace Island.Core.Time;

/// <summary>Title is personal and cleaned for display. The end is exclusive.</summary>
public sealed record CalendarEvent(string Title, DateTimeOffset Start, DateTimeOffset End, bool IsAllDay);

/// <summary><see cref="Skipped"/> counts entries this reader does not fully understand and therefore leaves out.</summary>
public sealed record CalendarRead(IReadOnlyList<CalendarEvent> Events, int Skipped);

/// <summary>Reads the events of an .ics feed that touch a period. Links, notes, places and people in it are ignored.</summary>
public static class CalendarFeed
{
    public const int MaximumCharacters = 8 * 1024 * 1024;
    public const int MaximumEvents = 200;

    private sealed record Moment(DateTime Local, TimeZoneInfo Zone, bool IsDate)
    {
        public DateTimeOffset Instant => ClockTime.At(Local, Zone);
    }

    private sealed class Entry
    {
        public string Id = "", Title = "";
        public string? Rule;
        public Moment? Start, End, Replaces;
        public TimeSpan? Duration;
        public List<Moment> Except = [];
        public bool IsCancelled, IsDamaged;
    }

    /// <summary>The address to read, or null when it is not an https or webcal link. Never log or show the result.</summary>
    public static Uri? ParseLink(string? link)
    {
        link = link?.Trim() ?? "";
        const string Subscribe = "webcal://", Secure = "https://";
        if (link.StartsWith(Subscribe, StringComparison.OrdinalIgnoreCase))
        {
            link = Secure + link[Subscribe.Length..];
        }

        return link.Length <= 2048 && link.StartsWith(Secure, StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(link, UriKind.Absolute, out Uri? address) && address.UserInfo.Length == 0 && address.Host.Length > 0
            ? address : null;
    }

    /// <summary>Null when the text is not a calendar.</summary>
    public static CalendarRead? Read(
        string text, DateTimeOffset from, DateTimeOffset to, TimeZoneInfo local, CancellationToken stop = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(local);
        if (text.Length > MaximumCharacters
            || !text.AsSpan().TrimStart('\uFEFF').TrimStart().StartsWith("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        List<Entry> entries = Entries(text, local);

        // A moved or cancelled occurrence is its own entry and takes the place of the original.
        HashSet<(string, DateTimeOffset)> replaced =
            [.. entries.Where(e => e.Replaces is not null).Select(e => (e.Id, e.Replaces!.Instant))];
        var events = new List<CalendarEvent>();
        int skipped = 0;
        foreach (Entry e in entries)
        {
            stop.ThrowIfCancellationRequested();
            RepeatRule? rule = e.Rule is null ? null : RepeatRule.Parse(e.Rule);
            if (e.IsDamaged || e.Start is not { } start || (e.Rule is not null && rule is null))
            {
                skipped++;
                continue;
            }

            if (e.IsCancelled)
            {
                continue;
            }

            TimeSpan length = e.End is { } end ? start.IsDate ? end.Local - start.Local : end.Instant - start.Instant
                : e.Duration ?? (start.IsDate ? TimeSpan.FromDays(1) : TimeSpan.Zero);
            length = length < TimeSpan.Zero ? TimeSpan.Zero : length;
            DateTime Here(DateTimeOffset time) => TimeZoneInfo.ConvertTime(time, start.Zone).DateTime;
            HashSet<DateTimeOffset> except = [.. e.Except.Select(x => x.Instant)];
            foreach (DateTime begin in rule?.Starts(start.Local, Here(from) - length, Here(to), d => ClockTime.At(d, start.Zone)) ?? [start.Local])
            {
                DateTimeOffset at = ClockTime.At(begin, start.Zone);
                DateTimeOffset until = start.IsDate ? ClockTime.At(begin + length, start.Zone) : at + length;
                bool original = e.Replaces is null && (except.Contains(at) || replaced.Contains((e.Id, at)));
                if (!original && at < to && (until > from || (until == at && at >= from)))
                {
                    events.Add(new CalendarEvent(e.Title, at, until, start.IsDate));
                }
            }
        }

        return new CalendarRead([.. events.OrderBy(x => x.Start).ThenBy(x => x.End).Take(MaximumEvents)], skipped);
    }

    private static List<Entry> Entries(string text, TimeZoneInfo local)
    {
        var entries = new List<Entry>();
        Entry? entry = null;
        int inner = 0; // Alarms sit inside an event and have times of their own.
        foreach (string line in Lines(text))
        {
            (string name, Dictionary<string, string> options, string value) = Split(line);
            if (entry is null)
            {
                entry = name == "BEGIN" && value.Equals("VEVENT", StringComparison.OrdinalIgnoreCase) ? new Entry() : null;
                inner = 0;
                continue;
            }

            switch (name)
            {
                case "BEGIN":
                    inner++;
                    break;
                case "END" when inner > 0:
                    inner--;
                    break;
                case "END":
                    entries.Add(entry);
                    entry = null;
                    break;
                case var _ when inner > 0:
                    break;
                case "UID":
                    entry.Id = value;
                    break;
                case "SUMMARY":
                    string title = NowPlaying.Clean(Unescape(value));
                    entry.Title = title.Length == 0 ? "Untitled" : title;
                    break;
                case "STATUS":
                    entry.IsCancelled = value.Trim().Equals("CANCELLED", StringComparison.OrdinalIgnoreCase);
                    break;
                case "RRULE":
                    entry.IsDamaged |= entry.Rule is not null; // Two rules together are outside what we read.
                    entry.Rule = value;
                    break;
                case "RDATE" or "EXRULE":
                    entry.IsDamaged = true;
                    break;
                case "DTSTART":
                    entry.IsDamaged |= (entry.Start = Time(value, options, local)) is null;
                    break;
                case "DTEND":
                    entry.IsDamaged |= (entry.End = Time(value, options, local)) is null;
                    break;
                case "RECURRENCE-ID":
                    entry.IsDamaged |= (entry.Replaces = Time(value, options, local)) is null;
                    break;
                case "DURATION":
                    entry.IsDamaged |= (entry.Duration = Length(value)) is null;
                    break;
                case "EXDATE":
                    foreach (string date in value.Split(','))
                    {
                        if (Time(date, options, local) is { } moment)
                        {
                            entry.Except.Add(moment);
                        }
                        else
                        {
                            entry.IsDamaged = true;
                        }
                    }

                    break;
            }
        }

        foreach (Entry e in entries.Where(e => e.Title.Length == 0))
        {
            e.Title = "Untitled";
        }

        return entries;
    }

    /// <summary>Long lines are folded: a line that starts with a space continues the one before it.</summary>
    private static IEnumerable<string> Lines(string text)
    {
        using var reader = new StringReader(text);
        var line = new StringBuilder();
        while (reader.ReadLine() is { } next)
        {
            if (next.Length > 0 && next[0] is ' ' or '\t')
            {
                line.Append(next, 1, next.Length - 1);
                continue;
            }

            if (line.Length > 0)
            {
                yield return line.ToString();
            }

            line.Clear().Append(next);
        }

        if (line.Length > 0)
        {
            yield return line.ToString();
        }
    }

    /// <summary>NAME;OPTION="a:b";OPTION=c:VALUE. A colon inside quotes does not end the options.</summary>
    private static (string Name, Dictionary<string, string> Options, string Value) Split(string line)
    {
        var parts = new List<string>();
        int start = 0, i = 0;
        for (bool quoted = false; i < line.Length && (quoted || line[i] != ':'); i++)
        {
            quoted ^= line[i] == '"';
            if (line[i] == ';' && !quoted)
            {
                parts.Add(line[start..i]);
                start = i + 1;
            }
        }

        parts.Add(line[start..i]);
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string[] option in parts.Skip(1).Select(p => p.Split('=', 2)).Where(o => o.Length == 2))
        {
            options[option[0].Trim()] = option[1].Trim('"', ' ');
        }

        return (parts[0].Trim().ToUpperInvariant(), options, i < line.Length ? line[(i + 1)..] : "");
    }

    private static Moment? Time(string value, Dictionary<string, string> options, TimeZoneInfo local)
    {
        value = value.Trim();
        if (DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time))
        {
            return new Moment(time, local, true);
        }

        if (DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
        {
            return new Moment(time, TimeZoneInfo.Utc, false);
        }

        if (!DateTime.TryParseExact(value, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out time))
        {
            return null;
        }

        // Google writes IANA names and Outlook writes Windows names. .NET knows both. An unknown one is not guessed.
        return !options.TryGetValue("TZID", out string? id) ? new Moment(time, local, false)
            : TimeZoneInfo.TryFindSystemTimeZoneById(id.TrimStart('/'), out TimeZoneInfo? zone) ? new Moment(time, zone, false)
            : null;
    }

    private static TimeSpan? Length(string value)
    {
        value = value.Trim().ToUpperInvariant();
        try
        {
            return value.EndsWith('W') && value.StartsWith('P') && int.TryParse(value[1..^1], out int weeks) && weeks is >= 0 and < 5000
                ? TimeSpan.FromDays(7 * weeks) : XmlConvert.ToTimeSpan(value.TrimStart('+'));
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return null;
        }
    }

    private static string Unescape(string value)
    {
        var text = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            text.Append(value[i] != '\\' || i + 1 == value.Length ? value[i] : value[++i] is 'n' or 'N' ? ' ' : value[i]);
        }

        return text.ToString();
    }
}
