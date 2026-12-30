using System.Globalization;
using System.Text.RegularExpressions;

namespace Island.Core.Time;

/// <summary>
/// Short wording for moments, and reading what someone typed. Clock times follow the user's region, the words are
/// English like the rest of Island.
/// </summary>
public static partial class TimeText
{
    /// <summary>"14:30", or "2:30 PM" where that is usual.</summary>
    public static string Clock(DateTimeOffset at, TimeZoneInfo zone, CultureInfo? culture = null) =>
        TimeZoneInfo.ConvertTime(at, zone).ToString("t", culture ?? CultureInfo.CurrentCulture);

    /// <summary>"14:30" or "2:30". The half of the day is left out, because this stands for now.</summary>
    public static string ShortClock(DateTimeOffset now, TimeZoneInfo zone, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        string pattern = culture.DateTimeFormat.ShortTimePattern.Replace("t", string.Empty, StringComparison.Ordinal).Trim();
        return TimeZoneInfo.ConvertTime(now, zone).ToString(pattern.Length < 2 ? "HH:mm" : pattern, culture);
    }

    /// <summary>How long a clock without seconds stays right.</summary>
    public static TimeSpan UntilNextMinute(DateTimeOffset now) =>
        TimeSpan.FromTicks(TimeSpan.TicksPerMinute - now.Ticks % TimeSpan.TicksPerMinute);

    /// <summary>"Today 14:30", "Tomorrow 09:00", "Fri 09:00" within a week, otherwise "12 Mar 09:00".</summary>
    public static string When(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone, CultureInfo? culture = null)
    {
        DateOnly day = Day(at, zone), today = Day(now, zone);
        string name = (day.DayNumber - today.DayNumber) switch
        {
            0 => "Today",
            1 => "Tomorrow",
            -1 => "Yesterday",
            > 1 and < 7 => day.ToString("ddd", CultureInfo.InvariantCulture),
            _ => day.ToString(day.Year == today.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture),
        };
        return $"{name} {Clock(at, zone, culture)}";
    }

    public static DateOnly Day(DateTimeOffset at, TimeZoneInfo zone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);

    /// <summary>"in 25 min". Rounded up, so it says "now" only when the moment has come.</summary>
    public static string Until(TimeSpan left)
    {
        int minutes = (int)Math.Ceiling(left.TotalMinutes);
        return minutes <= 0 ? "now"
            : minutes < 60 ? $"in {minutes} min"
            : minutes % 60 == 0 ? $"in {minutes / 60} h"
            : $"in {minutes / 60} h {minutes % 60} min";
    }

    /// <summary>How long <see cref="Until"/> stays right. Null when the moment has passed.</summary>
    public static TimeSpan? NextChange(TimeSpan left)
    {
        long part = left.Ticks % TimeSpan.TicksPerMinute;
        return left <= TimeSpan.Zero ? null : TimeSpan.FromTicks(part == 0 ? TimeSpan.TicksPerMinute : part);
    }

    /// <summary>Empty for a reminder that comes once.</summary>
    public static string Describe(ReminderRepeat repeat) => repeat switch
    {
        ReminderRepeat.Daily => "Every day",
        ReminderRepeat.Weekdays => "Weekdays",
        ReminderRepeat.Weekly => "Every week",
        ReminderRepeat.Monthly => "Every month",
        _ => string.Empty,
    };

    /// <summary>Reads "14:30", "14.30", "1430", "9", "9:30 pm" or "9pm".</summary>
    public static TimeOnly? ReadTime(string? text)
    {
        Match match = TimePattern().Match(text ?? string.Empty);
        if (!match.Success)
        {
            return null;
        }

        int hour = int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
        int minute = match.Groups[2].Success ? int.Parse(match.Groups[2].ValueSpan, CultureInfo.InvariantCulture) : 0;
        if (match.Groups[3].Success)
        {
            if (hour is < 1 or > 12)
            {
                return null;
            }

            hour = hour % 12 + (match.Groups[3].Value[0] is 'p' or 'P' ? 12 : 0);
        }

        return hour > 23 || minute > 59 ? null : new TimeOnly(hour, minute);
    }

    /// <summary>
    /// Reads "today", "tomorrow", a weekday, or a date in the user's own order. A date without a year is the next one.
    /// </summary>
    public static DateOnly? ReadDate(string? text, DateOnly today, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        text = text?.Trim() ?? string.Empty;
        if (text.Equals("today", StringComparison.OrdinalIgnoreCase))
        {
            return today;
        }

        if (text.Equals("tomorrow", StringComparison.OrdinalIgnoreCase))
        {
            return today.AddDays(1);
        }

        for (int i = 1; i <= 7; i++)
        {
            string name = today.AddDays(i).DayOfWeek.ToString();
            if (text.Equals(name, StringComparison.OrdinalIgnoreCase) || text.Equals(name[..3], StringComparison.OrdinalIgnoreCase))
            {
                return today.AddDays(i);
            }
        }

        bool dayFirst = culture.DateTimeFormat.ShortDatePattern.IndexOf('d') < culture.DateTimeFormat.ShortDatePattern.IndexOf('M');
        string[] yearless = ["d MMM", "d MMMM", "MMM d", "MMMM d", .. dayFirst ? new[] { "d/M", "d.M", "d-M" } : ["M/d", "M.d", "M-d"]];
        foreach (CultureInfo names in (CultureInfo[])[CultureInfo.InvariantCulture, culture])
        {
            // Reads it in a leap year, because 29 February exists only there.
            if (DateTime.TryParseExact($"{text} 2000", [.. yearless.Select(f => f + " yyyy")], names, DateTimeStyles.None, out DateTime found))
            {
                return NextYearly(found.Month, found.Day, today);
            }
        }

        return DateOnly.TryParse(text, culture, out DateOnly date) || DateOnly.TryParseExact(text, ["d MMM yyyy", "d MMMM yyyy"], out date)
            ? date : null;
    }

    private static DateOnly NextYearly(int month, int day, DateOnly today)
    {
        for (int year = today.Year; ; year++)
        {
            if (day <= DateTime.DaysInMonth(year, month) && new DateOnly(year, month, day) is var date && date >= today)
            {
                return date;
            }
        }
    }

    [GeneratedRegex(@"^\s*([0-9]{1,2})(?:\s*[:.]?\s*([0-9]{2}))?\s*([ap]\.?m\.?)?\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TimePattern();
}
