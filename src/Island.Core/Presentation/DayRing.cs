namespace Island.Core.Presentation;

/// <summary>The more urgent ones come later and are drawn on top.</summary>
public enum DayKind { Working, Event, Reminder, Timer, Failed, Waiting }

/// <summary>Something that took or will take time today. A moment has the same start and end.</summary>
public sealed record DayMark(DayKind Kind, DateTimeOffset From, DateTimeOffset To, string Text);

/// <summary>Where a mark sits on the ring, in degrees clockwise from twelve.</summary>
public readonly record struct DayArc(DayMark Mark, double Start, double Sweep);

/// <summary>
/// The day around a clock face. The last hours lie behind the hand and the next ones ahead of it, less than one turn
/// together, so every place has one meaning and an event sits where the hand of a clock would point.
/// </summary>
public static class DayRing
{
    public const double Turn = 360, PerHour = Turn / 12;

    /// <summary>The timer goes once around in an hour.</summary>
    public const int LongestPull = 60;

    public static readonly TimeSpan Behind = TimeSpan.FromHours(4), Ahead = TimeSpan.FromHours(7.5);

    public static double HandAt(DateTimeOffset now, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(now, zone).TimeOfDay.TotalHours % 12 * PerHour;

    /// <summary>What can be seen now, cut at the ends of the ring.</summary>
    public static IReadOnlyList<DayArc> Lay(IEnumerable<DayMark> marks, DateTimeOffset now, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(marks);
        double hand = HandAt(now, zone);
        return
        [
            .. marks.Where(m => m.To >= now - Behind && m.From <= now + Ahead && m.To >= m.From)
                .OrderBy(m => m.Kind).ThenBy(m => m.From)
                .Select(m =>
                {
                    double from = Math.Max((m.From - now).TotalHours, -Behind.TotalHours), to = Math.Min((m.To - now).TotalHours, Ahead.TotalHours);
                    return new DayArc(m, Within(hand + (from * PerHour)), (to - from) * PerHour);
                }),
        ];
    }

    /// <summary>The mark at a place on the ring, the topmost first. Short ones are easier to hit than they look.</summary>
    public static DayMark? At(IReadOnlyList<DayArc> arcs, double angle, double slack = 4)
    {
        ArgumentNullException.ThrowIfNull(arcs);
        return arcs.Reverse().FirstOrDefault(a => Within(angle - a.Start + slack) <= a.Sweep + (2 * slack)).Mark;
    }

    /// <summary>
    /// Minutes for a pull around the ring. Going past the top in either direction stops there, so one step too far does
    /// not turn an hour into a minute. Pass null for the first touch.
    /// </summary>
    public static int Pull(int? before, double angle)
    {
        int minutes = (int)Math.Round(Within(angle) / Turn * LongestPull);
        return before switch
        {
            > 45 when minutes < 15 => LongestPull,
            < 15 when minutes > 45 => 0,
            _ => minutes,
        };
    }

    /// <summary>The angle of a point around the centre, clockwise from twelve.</summary>
    public static double AngleOf(double x, double y) => Within(Math.Atan2(x, -y) * 180 / Math.PI);

    private static double Within(double angle) => ((angle % Turn) + Turn) % Turn;
}
