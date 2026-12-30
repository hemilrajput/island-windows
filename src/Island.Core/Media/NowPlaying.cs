using System.Globalization;
using System.Text;

namespace Island.Core.Media;

public enum MediaCommand { Previous, Toggle, Next, Seek }

/// <summary>What one media app reports. Title and artist are personal and come from outside.</summary>
public sealed record NowPlaying(
    string Title, string Artist, bool Playing, bool CanToggle, bool CanPrevious, bool CanNext, bool CanSeek,
    TimeSpan Position, TimeSpan Duration, DateTimeOffset At)
{
    public const int MaximumText = 200;

    /// <summary>Apps report a position now and then, so work out the rest.</summary>
    public TimeSpan PositionAt(DateTimeOffset now)
    {
        TimeSpan position = Playing && now > At ? Position + (now - At) : Position;
        return position < TimeSpan.Zero ? TimeSpan.Zero : position > Duration ? Duration : position;
    }

    /// <summary>One bounded line without control or direction characters.</summary>
    public static string Clean(string? text)
    {
        var clean = new StringBuilder();
        foreach (Rune rune in (text ?? string.Empty).EnumerateRunes())
        {
            if (clean.Length + rune.Utf16SequenceLength > MaximumText)
            {
                break;
            }

            switch (Rune.GetUnicodeCategory(rune))
            {
                case UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator:
                    clean.Append(' ');
                    break;
                case UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned:
                    break;
                default:
                    clean.Append(rune);
                    break;
            }
        }

        return clean.ToString().Trim();
    }

    public static string Clock(TimeSpan time) => time.TotalHours >= 1
        ? time.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
        : time.ToString(@"m\:ss", CultureInfo.InvariantCulture);
}
