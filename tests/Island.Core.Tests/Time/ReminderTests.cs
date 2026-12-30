using System.Text;
using Island.Core.Time;

namespace Island.Core.Tests.Time;

public class ReminderTests
{
    // Clocks go forward on 29 March 2026 at 02:00 and back on 25 October 2026 at 03:00.
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    [Fact]
    public void One_time_reminder_fires_once()
    {
        Reminder r = Make("2026-05-04 09:00", ReminderRepeat.None, "2026-05-01 08:00");
        Assert.Equal(Local("2026-05-04 09:00"), r.DueIn(Berlin));
        Assert.Null(r.Complete(Local("2026-05-04 09:00")).DueIn(Berlin));
    }

    [Theory]
    [InlineData(ReminderRepeat.Daily, "2026-05-01 09:00", "2026-05-08 09:00", "2026-05-09 09:00")]
    [InlineData(ReminderRepeat.Weekdays, "2026-05-01 09:00", "2026-05-08 09:00", "2026-05-11 09:00")] // Friday to Monday.
    [InlineData(ReminderRepeat.Weekly, "2026-05-01 09:00", "2026-05-08 09:00", "2026-05-15 09:00")]
    [InlineData(ReminderRepeat.Monthly, "2026-01-31 09:00", "2026-02-28 09:00", "2026-03-31 09:00")]
    [InlineData(ReminderRepeat.Monthly, "2026-01-31 09:00", "2026-01-31 09:00", "2026-02-28 09:00")]
    [InlineData(ReminderRepeat.Daily, "2016-05-01 09:00", "2026-05-08 12:00", "2026-05-09 09:00")] // Ten years old.
    [InlineData(ReminderRepeat.Daily, "2026-05-01 09:00", "2026-05-20 08:59", "2026-05-20 09:00")] // Missed while away.
    [InlineData(ReminderRepeat.Daily, "2026-03-01 09:00", "2026-03-28 09:00", "2026-03-29 09:00")] // Clocks changed at night.
    [InlineData(ReminderRepeat.Daily, "2026-10-01 09:00", "2026-10-24 09:00", "2026-10-25 09:00")]
    public void Repeats_keep_the_chosen_clock_time(ReminderRepeat repeat, string start, string handled, string next)
    {
        Reminder r = Make(start, repeat, start) with { HandledAt = Local(start).AddMinutes(-1) };
        Assert.Equal(Local(next), r.Complete(Local(handled)).DueIn(Berlin));
    }

    [Fact]
    public void Time_the_clocks_skip_or_repeat_still_fires_exactly_once()
    {
        Reminder skipped = Make("2026-03-28 02:30", ReminderRepeat.Daily, "2026-03-28 01:00").Complete(Local("2026-03-28 02:30"));
        DateTimeOffset due = skipped.DueIn(Berlin)!.Value;
        Assert.Equal(new DateTimeOffset(2026, 3, 29, 3, 30, 0, TimeSpan.FromHours(2)), due);
        Assert.Equal(Local("2026-03-30 02:30"), skipped.Complete(due).DueIn(Berlin));

        Reminder twice = Make("2026-10-24 02:30", ReminderRepeat.Daily, "2026-10-24 01:00").Complete(Local("2026-10-24 02:30"));
        due = twice.DueIn(Berlin)!.Value;
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 2, 30, 0, TimeSpan.FromHours(2)), due);
        Assert.Equal(new DateTimeOffset(2026, 10, 26, 2, 30, 0, TimeSpan.FromHours(1)), twice.Complete(due).DueIn(Berlin));
    }

    [Fact]
    public void Same_clock_time_after_travelling()
    {
        Reminder r = Make("2026-05-04 09:00", ReminderRepeat.Daily, "2026-05-01 08:00");
        TimeZoneInfo tokyo = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");
        Assert.Equal(new DateTimeOffset(2026, 5, 4, 9, 0, 0, TimeSpan.FromHours(9)), r.DueIn(tokyo));
    }

    [Fact]
    public void Snooze_comes_back_and_then_the_repeat_continues()
    {
        DateTimeOffset now = Local("2026-05-04 09:01");
        Reminder snoozed = Make("2026-05-04 09:00", ReminderRepeat.Daily, "2026-05-01 08:00").Snooze(TimeSpan.FromMinutes(10), now);
        Assert.Equal(now.AddMinutes(10), snoozed.DueIn(Berlin));
        Assert.Equal(Local("2026-05-05 09:00"), snoozed.Complete(now.AddMinutes(10)).DueIn(Berlin));
    }

    [Fact]
    public void List_is_ordered_drops_finished_items_and_survives_its_file()
    {
        DateTimeOffset now = Local("2026-05-01 08:00");
        Reminder later = Make("2026-05-04 09:00", ReminderRepeat.None, "2026-05-01 08:00"),
            sooner = Make("2026-05-02 09:00", ReminderRepeat.Weekly, "2026-05-01 08:00").Snooze(TimeSpan.FromMinutes(5), now);
        ReminderList list = ReminderList.Empty.Add(later).Add(sooner);
        Assert.Equal([sooner.Id, later.Id], list.Upcoming(Berlin).Select(x => x.Reminder.Id));
        Assert.Equal(list.Items, ReminderList.Read(list.Write())!.Items);
        Assert.Equal([sooner.Id], list.Complete(later.Id, Local("2026-05-04 09:00"), Berlin).Items.Select(r => r.Id));

        for (int i = 0; i < ReminderList.Maximum + 5; i++)
        {
            list = list.Add(later with { Id = Guid.NewGuid() });
        }

        Assert.Equal(ReminderList.Maximum, list.Items.Count);
        Assert.NotNull(ReminderList.Read(list.Write()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"version\":2,\"reminders\":[]}")]
    [InlineData("{\"version\":1}")]
    [InlineData("{\"version\":1,\"reminders\":[{\"id\":5}]}")]
    [InlineData("{\"version\":1,\"reminders\":[{\"id\":\"x\",\"text\":\"a\",\"start\":\"b\",\"repeat\":\"Daily\",\"handled\":\"c\"}]}")]
    public void Damaged_file_is_refused_without_an_error(string text) =>
        Assert.Null(ReminderList.Read(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void Text_is_cleaned_and_required()
    {
        Assert.Null(Reminder.Create(" \u200B ", DateTime.Now, ReminderRepeat.None, DateTimeOffset.Now));
        Assert.Equal(Reminder.MaximumText, Reminder.Create(new string('a', 999), DateTime.Now, ReminderRepeat.None, DateTimeOffset.Now)!.Text.Length);
    }

    private static Reminder Make(string start, ReminderRepeat repeat, string created) =>
        Reminder.Create("call", DateTime.Parse(start), repeat, Local(created))!;

    private static DateTimeOffset Local(string time)
    {
        DateTime local = DateTime.Parse(time);
        return new DateTimeOffset(local, Berlin.GetUtcOffset(local));
    }
}
