using System.Globalization;
using Island.Core.Time;

namespace Island.Core.Tests.Time;

public class CalendarFeedTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [Fact]
    public void Reads_one_event_with_folded_escaped_text_and_ignores_its_alarm()
    {
        CalendarRead read = Read("2026-05-01", "2026-06-01", """
            BEGIN:VEVENT
            UID:1
            SUMMARY;LANGUAGE="en:x":Plan\, review
              and\nship
            DTSTART;TZID=Europe/London:20260504T090000
            DTEND;TZID=Europe/London:20260504T093000
            BEGIN:VALARM
            DTSTART:19700101T000000Z
            SUMMARY:Alarm
            END:VALARM
            END:VEVENT
            """);
        CalendarEvent only = Assert.Single(read.Events);
        Assert.Equal(new CalendarEvent("Plan, review and ship", At("2026-05-04 10:00"), At("2026-05-04 10:30"), false), only);
        Assert.Equal(0, read.Skipped);
    }

    [Theory] // Each rule starts on Friday 1 May 2026 at 09:00 in Berlin.
    [InlineData("FREQ=DAILY;COUNT=3", "05-01 05-02 05-03")]
    [InlineData("FREQ=DAILY;INTERVAL=2;UNTIL=20260506", "05-01 05-03 05-05")]
    [InlineData("FREQ=DAILY;UNTIL=20260503T070000Z", "05-01 05-02 05-03")] // Exactly 09:00 in Berlin still counts.
    [InlineData("FREQ=DAILY;UNTIL=20260503T065959Z", "05-01 05-02")]
    [InlineData("FREQ=DAILY;BYDAY=MO,TU;COUNT=3", "05-04 05-05 05-11")]
    [InlineData("FREQ=WEEKLY;COUNT=3", "05-01 05-08 05-15")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,FR;COUNT=4", "05-01 05-04 05-08 05-11")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,FR;COUNT=4", "05-01 05-11 05-15 05-25")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=SU,FR;WKST=SU;COUNT=3", "05-01 05-10 05-15")]
    [InlineData("FREQ=MONTHLY;COUNT=3", "05-01 06-01 07-01")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=31;COUNT=3", "05-31 07-31 08-31")] // June has no 31st.
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=-1;COUNT=3", "05-31 06-30 07-31")]
    [InlineData("FREQ=MONTHLY;BYDAY=2TU;COUNT=3", "05-12 06-09 07-14")]
    [InlineData("FREQ=MONTHLY;BYDAY=-1FR;COUNT=3", "05-29 06-26 07-31")]
    [InlineData("FREQ=MONTHLY;BYDAY=TU;BYSETPOS=2;COUNT=3", "05-12 06-09 07-14")] // How Outlook writes it.
    [InlineData("FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1;COUNT=3", "05-29 06-30 07-31")]
    [InlineData("FREQ=YEARLY;BYMONTH=6,12;BYDAY=1MO;COUNT=2", "06-01 12-07")]
    public void Follows_common_repeats(string rule, string expected)
    {
        CalendarRead read = Read("2026-04-01", "2027-04-01", Event(rule));
        Assert.Equal(expected, string.Join(' ', read.Events.Select(e => e.Start.ToString("MM-dd", CultureInfo.InvariantCulture))));
        Assert.All(read.Events, e => Assert.Equal(new TimeSpan(9, 0, 0), e.Start.TimeOfDay));
    }

    [Theory]
    [InlineData("FREQ=DAILY", "2036-05-01 09:00")]
    [InlineData("FREQ=WEEKLY", "2036-05-02 09:00")]
    [InlineData("FREQ=MONTHLY", "2036-05-01 09:00")]
    [InlineData("FREQ=YEARLY", "2036-05-01 09:00")]
    public void Old_endless_repeat_is_found_years_later(string rule, string first) =>
        Assert.Equal(At(first), Read("2036-05-01", "2037-05-01", Event(rule)).Events[0].Start);

    [Fact]
    public void Meeting_keeps_its_clock_time_when_the_clocks_change()
    {
        CalendarRead read = Read("2026-10-24", "2026-10-27", Event("FREQ=DAILY"));
        Assert.Equal([2, 1, 1], read.Events.Select(e => e.Start.Offset.Hours));
        Assert.All(read.Events, e => Assert.Equal(9, e.Start.Hour));
    }

    [Fact]
    public void Moved_cancelled_and_excluded_occurrences_replace_the_original()
    {
        CalendarRead read = Read("2026-05-01", "2026-05-06", Event("FREQ=DAILY;COUNT=5", "EXDATE;TZID=Europe/Berlin:20260502T090000") + """

            BEGIN:VEVENT
            UID:a
            SUMMARY:Moved
            RECURRENCE-ID;TZID=Europe/Berlin:20260503T090000
            DTSTART;TZID=W. Europe Standard Time:20260503T150000
            DURATION:PT45M
            END:VEVENT
            BEGIN:VEVENT
            UID:a
            STATUS:CANCELLED
            RECURRENCE-ID:20260504T070000Z
            DTSTART:20260504T070000Z
            END:VEVENT
            """);
        Assert.Equal(["Call", "Moved", "Call"], read.Events.Select(e => e.Title));
        Assert.Equal([1, 3, 5], read.Events.Select(e => e.Start.Day));
        Assert.Equal(At("2026-05-03 15:45"), read.Events[1].End);
    }

    [Fact]
    public void All_day_and_running_events_count_until_they_end()
    {
        const string Trip = """
            BEGIN:VEVENT
            UID:t
            SUMMARY:Trip
            DTSTART;VALUE=DATE:20260328
            DTEND;VALUE=DATE:20260330
            END:VEVENT
            """;
        CalendarEvent trip = Assert.Single(Read("2026-03-29", "2026-04-02", Trip).Events);
        Assert.Equal(new CalendarEvent("Trip", At("2026-03-28 00:00"), At("2026-03-30 00:00"), true), trip); // 47 hours long.
        Assert.Empty(Read("2026-03-30", "2026-04-02", Trip).Events);
    }

    [Theory]
    [InlineData("FREQ=HOURLY")]
    [InlineData("FREQ=DAILY;BYHOUR=9,17")]
    [InlineData("FREQ=YEARLY;BYWEEKNO=20")]
    [InlineData("FREQ=YEARLY;BYDAY=20MO")]
    [InlineData("FREQ=WEEKLY;INTERVAL=0")]
    [InlineData("FREQ=2")]
    [InlineData("COUNT=3")]
    [InlineData("nonsense")]
    public void Rule_it_cannot_follow_is_counted_and_never_guessed(string rule)
    {
        CalendarRead read = Read("2026-04-01", "2027-04-01", Event(rule));
        Assert.Empty(read.Events);
        Assert.Equal(1, read.Skipped);
    }

    [Fact]
    public void Unknown_time_zone_is_not_guessed()
    {
        CalendarRead read = Read("2026-04-01", "2027-04-01", Event("FREQ=DAILY").Replace("Europe/Berlin", "My Office"));
        Assert.Equal((0, 1), (read.Events.Count, read.Skipped));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Sign in</html>")]
    [InlineData("BEGIN:VCARD")]
    public void Other_content_is_not_a_calendar(string text) =>
        Assert.Null(CalendarFeed.Read(text, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, Berlin));

    [Theory]
    [InlineData("https://example.com/a.ics?key=1", "https://example.com/a.ics?key=1")]
    [InlineData("  webcal://example.com/a.ics ", "https://example.com/a.ics")]
    [InlineData("http://example.com/a.ics", null)] // The link is a secret, so it never travels in the open.
    [InlineData("file:///C:/a.ics", null)]
    [InlineData("https://name:word@example.com/a.ics", null)]
    [InlineData("https://", null)]
    [InlineData("a.ics", null)]
    [InlineData(null, null)]
    public void Only_a_secure_link_is_accepted(string? link, string? address) =>
        Assert.Equal(address, CalendarFeed.ParseLink(link)?.AbsoluteUri);

    [Fact]
    public void Hostile_repeats_stay_bounded()
    {
        string many = string.Concat(Enumerable.Repeat(Event("FREQ=MONTHLY;BYMONTHDAY=31;BYMONTH=2") + "\n" + Event("FREQ=DAILY;COUNT=2000000000") + "\n", 20));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        CalendarRead read = Read("9990-01-01", "9999-01-01", many);
        Assert.InRange(read.Events.Count, 0, CalendarFeed.MaximumEvents);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"Took {watch.Elapsed}.");
    }

    private static string Event(string rule, string extra = "X-NOTE:none") => $"""
        BEGIN:VEVENT
        UID:a
        SUMMARY:Call
        DTSTART;TZID=Europe/Berlin:20260501T090000
        DTEND;TZID=Europe/Berlin:20260501T093000
        RRULE:{rule}
        {extra}
        END:VEVENT
        """;

    private static CalendarRead Read(string from, string to, string events) => CalendarFeed.Read(
        $"BEGIN:VCALENDAR\nVERSION:2.0\n{events}\nEND:VCALENDAR", At(from), At(to), Berlin)!;

    private static DateTimeOffset At(string time) =>
        ClockTime.At(DateTime.Parse(time, CultureInfo.InvariantCulture), Berlin);
}
