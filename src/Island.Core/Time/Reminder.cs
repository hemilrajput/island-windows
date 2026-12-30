using Island.Core.Media;

namespace Island.Core.Time;

public enum ReminderRepeat { None, Daily, Weekdays, Weekly, Monthly }

/// <summary>
/// One reminder. It keeps the clock time the user chose rather than an instant, so 9:00 stays 9:00 when the clocks
/// change or the user travels. The text is personal.
/// </summary>
public sealed record Reminder(Guid Id, string Text, DateTime Start, ReminderRepeat Repeat, DateTimeOffset HandledAt)
{
    public const int MaximumText = 200;

    public DateTimeOffset? SnoozedUntil { get; init; }

    /// <summary>Null when the text is empty.</summary>
    public static Reminder? Create(string text, DateTime start, ReminderRepeat repeat, DateTimeOffset now)
    {
        string clean = NowPlaying.Clean(text);
        clean = clean.Length > MaximumText ? clean[..MaximumText] : clean;
        return clean.Length == 0 ? null
            : new Reminder(Guid.NewGuid(), clean, DateTime.SpecifyKind(start, DateTimeKind.Unspecified), repeat, now);
    }

    /// <summary>Null when it has nothing left to say.</summary>
    public DateTimeOffset? DueIn(TimeZoneInfo zone) => SnoozedUntil ?? NextAfter(HandledAt, zone);

    /// <summary>A repeat missed several times, for example during a holiday, is announced once and then moves on.</summary>
    public Reminder Complete(DateTimeOffset now) => this with { HandledAt = now, SnoozedUntil = null };

    public Reminder Snooze(TimeSpan time, DateTimeOffset now) => this with { HandledAt = now, SnoozedUntil = now + time };

    private DateTimeOffset? NextAfter(DateTimeOffset handled, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (Repeat == ReminderRepeat.None)
        {
            DateTimeOffset only = At(Start, zone);
            return only > handled ? only : null;
        }

        // Jump close to the answer, because a daily reminder can be years old.
        DateTime local = TimeZoneInfo.ConvertTime(handled, zone).DateTime;
        int passed = Repeat switch
        {
            ReminderRepeat.Weekly => (int)((local - Start).TotalDays / 7),
            ReminderRepeat.Monthly => (local.Year - Start.Year) * 12 + local.Month - Start.Month,
            _ => (int)(local - Start).TotalDays,
        };
        for (int i = Math.Max(0, passed - 1); ; i++)
        {
            DateTime next = Repeat switch
            {
                ReminderRepeat.Weekly => Start.AddDays(7.0 * i),
                ReminderRepeat.Monthly => Start.AddMonths(i), // From the first date, so the 31st returns after February.
                _ => Start.AddDays(i),
            };
            if (Repeat == ReminderRepeat.Weekdays && next.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                continue;
            }

            DateTimeOffset at = At(next, zone);
            if (at > handled)
            {
                return at;
            }
        }
    }

    /// <summary>A time the clocks skip moves forward by the skipped amount. A time that happens twice means the first.</summary>
    private static DateTimeOffset At(DateTime local, TimeZoneInfo zone)
    {
        if (zone.IsInvalidTime(local))
        {
            TimeSpan before = zone.GetUtcOffset(local.AddDays(-1));
            return new DateTimeOffset(local, before).ToOffset(zone.GetUtcOffset(local.AddDays(1)));
        }

        return new DateTimeOffset(
            local, zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local));
    }
}
