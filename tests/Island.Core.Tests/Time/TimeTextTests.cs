using System.Globalization;
using Island.Core.Time;

namespace Island.Core.Tests.Time;

public class TimeTextTests
{
    private static readonly CultureInfo British = CultureInfo.GetCultureInfo("en-GB"), American = CultureInfo.GetCultureInfo("en-US");
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("Test", TimeSpan.FromHours(2), "Test", "Test");
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 22, 30, 0, TimeSpan.Zero); // 31 December, 00:30 in the zone.
    private static readonly DateOnly Today = new(2026, 12, 31);

    [Theory]
    [InlineData(9, "Today 09:30")]
    [InlineData(-3, "Yesterday 21:30")]
    [InlineData(24 + 9, "Tomorrow 09:30")]
    [InlineData(24 * 3, "Sun 00:30")]
    [InlineData(24 * 7, "7 Jan 2027 00:30")]
    [InlineData(-24 * 30, "1 Dec 00:30")]
    public void Days_are_named_in_the_users_own_time_zone(int hours, string expected) =>
        Assert.Equal(expected, TimeText.When(Now.AddHours(hours), Now, Zone, British));

    [Theory]
    [InlineData(0, "now")]
    [InlineData(1, "in 1 min")]
    [InlineData(25 * 60, "in 25 min")]
    [InlineData(24 * 60 + 1, "in 25 min")]
    [InlineData(3600, "in 1 h")]
    [InlineData(3601, "in 1 h 1 min")]
    public void Time_left_is_rounded_up(int seconds, string expected) =>
        Assert.Equal(expected, TimeText.Until(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Next_change_is_when_the_words_change()
    {
        TimeSpan left = TimeSpan.FromSeconds(150);
        TimeSpan wait = TimeText.NextChange(left)!.Value;
        Assert.Equal(TimeSpan.FromSeconds(30), wait);
        Assert.Equal("in 3 min", TimeText.Until(left - wait + TimeSpan.FromTicks(1)));
        Assert.Equal("in 2 min", TimeText.Until(left - wait));
        Assert.Equal(TimeSpan.FromMinutes(1), TimeText.NextChange(left - wait));
        Assert.Null(TimeText.NextChange(TimeSpan.Zero));
    }

    [Theory]
    [InlineData("14:30", "14:30")]
    [InlineData(" 14.30 ", "14:30")]
    [InlineData("1430", "14:30")]
    [InlineData("930", "09:30")]
    [InlineData("9", "09:00")]
    [InlineData("9 pm", "21:00")]
    [InlineData("12:15 AM", "00:15")]
    [InlineData("12pm", "12:00")]
    [InlineData("24:00", null)]
    [InlineData("9:75", null)]
    [InlineData("13 pm", null)]
    [InlineData("soon", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Reads_the_ways_people_type_a_time(string? text, string? expected) =>
        Assert.Equal(expected, TimeText.ReadTime(text)?.ToString("HH:mm", CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("today", "2026-12-31")]
    [InlineData("Tomorrow", "2027-01-01")]
    [InlineData("fri", "2027-01-01")]
    [InlineData("Thursday", "2027-01-07")] // Today is a Thursday.
    [InlineData("2 Jan", "2027-01-02")]
    [InlineData("31 December", "2026-12-31")]
    [InlineData("29 feb", "2028-02-29")]
    [InlineData("5/3", "2027-03-05")]
    [InlineData("05/03/2027", "2027-03-05")]
    [InlineData("2027-03-05", "2027-03-05")]
    [InlineData("5 Mar 2025", "2025-03-05")] // Past dates are refused later, with a better reason.
    [InlineData("30 feb", null)]
    [InlineData("someday", null)]
    [InlineData("14:30", null)]
    [InlineData("", null)]
    public void Reads_a_date_in_the_users_order(string text, string? expected) =>
        Assert.Equal(expected, TimeText.ReadDate(text, Today, British)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    [Fact]
    public void Month_comes_first_where_that_is_usual() =>
        Assert.Equal(new DateOnly(2027, 5, 3), TimeText.ReadDate("5/3", Today, American));
}
