using System.IO;
using System.Text;
using System.Windows.Threading;
using Island.Core.Time;
using Island.Desktop;
using Island.Windows.Shell;

namespace Island.Windows.Tests;

public sealed class TimeTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "IslandTests-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_folder, "reminders.bin");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Saved_text_is_unreadable_on_disk_and_comes_back()
    {
        var file = new ProtectedFile(FilePath);
        Assert.Equal(ProtectedFileState.Missing, file.TryRead(out _));
        Assert.True(file.TryWrite("secret-reminder"u8));
        Assert.DoesNotContain("secret", Encoding.Latin1.GetString(File.ReadAllBytes(FilePath)));
        Assert.Equal(ProtectedFileState.Read, file.TryRead(out byte[] content));
        Assert.Equal("secret-reminder", Encoding.UTF8.GetString(content));
        Assert.True(file.TryWrite([]));
        Assert.Equal(ProtectedFileState.Read, file.TryRead(out content));
        Assert.Empty(content);
        Assert.Single(Directory.GetFiles(_folder)); // No temporary files left.
    }

    [Fact]
    public void Damaged_file_is_kept_aside_and_the_list_still_works()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(FilePath, "not encrypted");
        var clock = new Clock();
        using TimeHub hub = Hub(clock);
        Assert.True(hub.HasProblem);
        Assert.Equal("not encrypted", File.ReadAllText(FilePath + ".unreadable"));
        Assert.True(hub.AddReminder("call", clock.Local.AddHours(1), ReminderRepeat.None));
        Assert.False(hub.HasProblem);
    }

    [Fact]
    public void Reminder_is_announced_once_survives_a_restart_and_can_be_snoozed()
    {
        var clock = new Clock();
        TimeHub hub = Hub(clock);
        var news = new List<Reminder?>();
        hub.Announced += news.Add;
        Assert.False(hub.AddReminder("late", clock.Local.AddMinutes(-1), ReminderRepeat.None)); // Already past.
        Assert.True(hub.AddReminder("call", clock.Local.AddMinutes(30), ReminderRepeat.Daily));
        Assert.True(hub.HasTimer);
        clock.Advance(TimeSpan.FromMinutes(29));
        hub.Refresh();
        Assert.Empty(news);
        clock.Advance(TimeSpan.FromMinutes(2));
        hub.Refresh();
        hub.Refresh();
        Assert.Equal("call", Assert.Single(news)!.Text);
        Assert.True(Assert.Single(hub.Upcoming).IsDue);
        hub.Dispose();

        using TimeHub again = Hub(clock); // Closed before it was dismissed, so it must not be lost.
        news.Clear();
        again.Announced += news.Add;
        again.Apply(false);
        again.Apply(true);
        Guid id = Assert.Single(news)!.Id;
        again.Snooze(id, TimeSpan.FromMinutes(10));
        Assert.False(Assert.Single(again.Upcoming).IsDue);
        clock.Advance(TimeSpan.FromMinutes(11));
        again.Refresh();
        Assert.Equal(2, news.Count);
        again.Complete(id);
        Assert.Equal(clock.Local.Date.AddDays(1), Assert.Single(again.Upcoming).Due.UtcDateTime.Date);
        again.Remove(id);
        Assert.Empty(again.Upcoming);
        Assert.False(again.HasTimer); // Nothing left to wait for.
    }

    [Fact]
    public void Timer_ends_once_can_be_extended_and_costs_nothing_while_paused()
    {
        var clock = new Clock();
        using TimeHub hub = Hub(clock);
        int ended = 0;
        hub.Announced += r => ended += r is null ? 1 : 0;
        Assert.False(hub.HasTimer);
        hub.StartTimer(TimeSpan.FromMinutes(5));
        Assert.True(hub.HasTimer);
        hub.TogglePause();
        Assert.False(hub.HasTimer);
        clock.Advance(TimeSpan.FromHours(3)); // Asleep while paused.
        hub.TogglePause();
        Assert.Equal("5:00", hub.Timer!.TextAt(hub.Now));
        clock.Advance(TimeSpan.FromMinutes(6));
        hub.Refresh();
        hub.Refresh();
        Assert.Equal((1, true, false), (ended, hub.IsTimerOver, hub.HasTimer));
        hub.AddTime(TimeSpan.FromMinutes(1));
        Assert.Equal((false, "1:00"), (hub.IsTimerOver, hub.Timer!.TextAt(hub.Now)));
        hub.StopTimer();
        Assert.Null(hub.Timer);
        hub.Apply(false);
        hub.StartTimer(TimeSpan.FromMinutes(5));
        Assert.Null(hub.Timer);
    }

    private TimeHub Hub(Clock clock)
    {
        var hub = new TimeHub(clock, Dispatcher.CurrentDispatcher, new ProtectedFile(FilePath));
        hub.Apply(true);
        return hub;
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 5, 4, 9, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public DateTime Local => _now.DateTime;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan time) => _now += time;
    }
}
