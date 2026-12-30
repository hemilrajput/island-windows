using System.Windows.Threading;
using Island.Core.Time;
using Island.Windows.Shell;

namespace Island.Desktop;

/// <summary>
/// The timer and reminders shared by every display. It wakes only when something is due. Views that show a
/// running countdown tick for themselves while they are visible. Dispatcher-owned.
/// </summary>
internal sealed class TimeHub : IDisposable
{
    /// <summary>A long wait can be wrong after the clock is changed or the PC sleeps, so look again in between.</summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(15);

    private readonly TimeProvider _clock;
    private readonly DispatcherTimer _wake;
    private readonly ProtectedFile _file;
    private readonly HashSet<Guid> _due = [];
    private ReminderList _reminders = ReminderList.Empty;

    public TimeHub(TimeProvider clock, Dispatcher dispatcher, ProtectedFile file)
    {
        _clock = clock;
        _file = file;
        _wake = new DispatcherTimer(DispatcherPriority.Normal, dispatcher);
        _wake.Tick += (_, _) => Refresh();
    }

    public event Action? Changed;

    /// <summary>Something is due now. Null means the timer ended.</summary>
    public event Action<Reminder?>? Announced;

    public bool IsEnabled { get; private set; }

    /// <summary>The last change to the reminders could not be saved.</summary>
    public bool HasProblem { get; private set; }

    public Countdown? Timer { get; private set; }

    /// <summary>The timer reached zero and nobody has dismissed it yet.</summary>
    public bool IsTimerOver { get; private set; }

    /// <summary>Other places on the Time page. They need no timer or reminders.</summary>
    public IReadOnlyList<WorldClock> Clocks { get; private set; } = [];

    public DateTimeOffset Now => _clock.GetUtcNow();

    public TimeZoneInfo Zone => _clock.LocalTimeZone;

    public bool IsFull => _reminders.IsFull;

    /// <summary>Soonest first, with whether each one is waiting to be dismissed.</summary>
    public IReadOnlyList<(Reminder Reminder, DateTimeOffset Due, bool IsDue)> Upcoming =>
        [.. _reminders.Upcoming(Zone).Select(x => (x.Reminder, x.Due, _due.Contains(x.Reminder.Id)))];

    /// <summary>The timer or any reminder waits to be dismissed.</summary>
    public bool HasDue => IsTimerOver || _due.Count > 0;

    /// <summary>Whether it still waits to be dismissed. Null asks about the timer.</summary>
    public bool IsDue(Reminder? reminder) => reminder is null ? IsTimerOver : _due.Contains(reminder.Id);

    internal bool HasTimer => _wake.IsEnabled;

    public void Apply(bool enabled)
    {
        if (IsEnabled == enabled)
        {
            return;
        }

        IsEnabled = enabled;
        _due.Clear();
        (Timer, IsTimerOver) = (null, false);
        _reminders = enabled ? Load() : ReminderList.Empty; // The file stays for next time.
        Refresh();
        Changed?.Invoke();
    }

    /// <summary>Zones this PC does not know are left out.</summary>
    public void SetClocks(IReadOnlyList<string> zones)
    {
        if (!Clocks.Select(c => c.Id).SequenceEqual(zones))
        {
            Clocks = [.. zones.Select(WorldClock.Find).OfType<WorldClock>()];
            Changed?.Invoke();
        }
    }

    public void StartTimer(TimeSpan duration) => SetTimer(Countdown.Start(duration, Now));

    public void StopTimer() => SetTimer(null);

    public void TogglePause()
    {
        if (Timer is { } timer && !IsTimerOver)
        {
            SetTimer(timer.IsPaused ? timer.Resume(Now) : timer.Pause(Now));
        }
    }

    /// <summary>Also restarts a timer that just ended.</summary>
    public void AddTime(TimeSpan extra)
    {
        if (Timer is { } timer)
        {
            SetTimer(timer.Add(extra, Now));
        }
    }

    /// <summary>False when the text is empty, the moment has passed or the list is full.</summary>
    public bool AddReminder(string text, DateTime start, ReminderRepeat repeat)
    {
        if (!IsEnabled || IsFull || Reminder.Create(text, start, repeat, Now) is not { } reminder || reminder.DueIn(Zone) is null)
        {
            return false;
        }

        Save(_reminders.Add(reminder));
        return true;
    }

    public void Remove(Guid id) => Settle(id, _reminders.Remove(id));

    public void Complete(Guid id) => Settle(id, _reminders.Complete(id, Now, Zone));

    public void Snooze(Guid id, TimeSpan time) => Settle(id, _reminders.Snooze(id, time, Now));

    /// <summary>Call when the clock or time zone changed, or the PC woke up.</summary>
    public void Refresh()
    {
        _wake.Stop();
        if (!IsEnabled)
        {
            return;
        }

        var news = new List<Reminder?>();
        DateTimeOffset now = Now;
        if (Timer is { IsPaused: false } timer && !IsTimerOver && timer.IsOverAt(now))
        {
            IsTimerOver = true;
            news.Add(null);
        }

        DateTimeOffset? next = Timer is { IsPaused: false } && !IsTimerOver ? Timer.EndsAt : null;
        foreach ((Reminder reminder, DateTimeOffset due) in _reminders.Upcoming(Zone))
        {
            if (due > now)
            {
                next = next is null || due < next ? due : next;
                break; // Soonest first, so the rest are later still.
            }

            if (_due.Add(reminder.Id))
            {
                news.Add(reminder);
            }
        }

        if (next is { } at)
        {
            TimeSpan wait = at - now;
            _wake.Interval = wait > LongestWait ? LongestWait : wait + TimeSpan.FromMilliseconds(1); // Never early.
            _wake.Start();
        }

        if (news.Count > 0)
        {
            Changed?.Invoke();
            news.ForEach(n => Announced?.Invoke(n));
        }
    }

    public void Dispose() => _wake.Stop();

    private void SetTimer(Countdown? timer)
    {
        if (IsEnabled)
        {
            (Timer, IsTimerOver) = (timer, false);
            Refresh();
            Changed?.Invoke();
        }
    }

    private void Settle(Guid id, ReminderList reminders)
    {
        _due.Remove(id);
        Save(reminders);
    }

    private void Save(ReminderList reminders)
    {
        _reminders = reminders;
        HasProblem = !_file.TryWrite(reminders.Write());
        Refresh();
        Changed?.Invoke();
    }

    private ReminderList Load()
    {
        ProtectedFileState state = _file.TryRead(out byte[] content);
        ReminderList? list = state == ProtectedFileState.Read ? ReminderList.Read(content) : null;
        HasProblem = list is null && state != ProtectedFileState.Missing;
        if (HasProblem)
        {
            _file.SetAside();
        }

        return list ?? ReminderList.Empty;
    }
}
