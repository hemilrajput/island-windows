using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Island.Core.Settings;
using Island.Core.Time;

namespace Island.Desktop;

/// <summary>
/// Timer, reminders and calendar. A timer says nothing about anyone, so every display shows it. Without details the
/// reminders are only counted, and the calendar is left out altogether.
/// </summary>
internal partial class TimeView : UserControl
{
    private const int FirstRows = 3, MoreRows = 10, LaterRows = 3;
    private static readonly TimeSpan Extra = TimeSpan.FromMinutes(5), Snooze = TimeSpan.FromMinutes(10);

    private readonly ObservableCollection<ReminderRow> _rows = [];
    private readonly Ticker _digits, _words;
    private TimeHub? _time;
    private CalendarHub? _calendar;
    private bool _details;
    private int _limit = FirstRows;

    public TimeView()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
        foreach (int minutes in (int[])[5, 15, 25, 45])
        {
            var preset = new Button { Content = $"{minutes} min", Width = 54, Padding = new Thickness(0, 0, 0, 1), Margin = new Thickness(0, 0, 6, 0), Tag = TimeSpan.FromMinutes(minutes) };
            preset.SetResourceReference(StyleProperty, "Island.SmallButton");
            AutomationProperties.SetName(preset, $"Start a {minutes} minute timer");
            preset.Click += (_, _) => _time?.StartTimer((TimeSpan)preset.Tag);
            Presets.Children.Add(preset);
        }

        _digits = new Ticker(this, () => _time is { IsTimerOver: false, Timer: { } timer } ? timer.NextChangeAt(_time.Now) : null, ShowDigits);
        _words = new Ticker(this, NextWords, ShowWords);
        IsVisibleChanged += (_, _) => _limit = FirstRows;
        Form.Grown += () => Grown?.Invoke();
        Form.Finished += () =>
        {
            NewButton.Visibility = Visibility.Visible;
            ShowWords();
            WritingFinished?.Invoke();
        };
    }

    /// <summary>Someone wants to write a reminder, so the card needs the keyboard.</summary>
    public event Action? WritingRequested;

    public event Action? WritingFinished;

    /// <summary>More rows are shown, so the card may need more room.</summary>
    public event Action? Grown;

    internal bool IsTicking => _digits.IsRunning || _words.IsRunning;

    internal int RowCount => _rows.Count;

    public static readonly DependencyProperty WorldColumnsProperty =
        DependencyProperty.Register(nameof(WorldColumns), typeof(int), typeof(TimeView), new PropertyMetadata(2));

    /// <summary>One below the other on a narrow card.</summary>
    public int WorldColumns
    {
        get => (int)GetValue(WorldColumnsProperty);
        set => SetValue(WorldColumnsProperty, value);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        bool narrow = constraint.Width < 360; // As in the task list.
        SetValue(TaskListView.IsNarrowProperty, narrow);
        WorldColumns = narrow ? 1 : 2;
        return base.MeasureOverride(constraint);
    }

    /// <summary>Call only while the page is open.</summary>
    public void Update(TimeHub time, CalendarHub calendar, PrivacyLevel privacy)
    {
        bool details = privacy == PrivacyLevel.Details;
        if (details != _details || !time.IsEnabled)
        {
            PutFormAway(); // Others may see this display now.
        }

        (_time, _calendar, _details) = (time, calendar, details);
        ReminderPart.Visibility = Show(time.IsEnabled);
        Idle.Visibility = Show(time.Timer is null);
        Running.Visibility = Show(time.Timer is not null && !time.IsTimerOver);
        Over.Visibility = Show(time.IsTimerOver);
        TimerBox.SetResourceReference(Border.BackgroundProperty, time.IsTimerOver ? "Island.WaitingTint" : "Island.Tile");
        if (time.Timer is { } timer)
        {
            (RunningMark.Glyph, RunningMark.Tone) = timer.IsPaused ? ("\uE769", Tone.Neutral) : ("\uE916", Tone.Active);
            PauseButton.Content = timer.IsPaused ? "\uE768" : "\uE769";
            PauseButton.ToolTip = timer.IsPaused ? "Resume timer" : "Pause timer";
            AutomationProperties.SetName(PauseButton, (string)PauseButton.ToolTip);
            EndsText.Text = timer.EndsAt is { } end ? $"Ends {TimeText.Clock(end, time.Zone)}" : "Paused";
        }

        Problem.Visibility = Show(time.HasProblem);
        ShowDigits();
        ShowWords();
        _digits.Restart();
        _words.Restart();
    }

    /// <summary>Nothing personal stays behind when the page is left.</summary>
    public void Clear()
    {
        PutFormAway();
        _time = null;
        _calendar = null;
        _details = false;
        _rows.Clear();
        ClearEvents();
        _digits.Restart();
        _words.Restart();
    }

    private void PutFormAway()
    {
        if (Form.IsOpen)
        {
            Form.PutAway();
            NewButton.Visibility = Visibility.Visible;
            WritingFinished?.Invoke();
        }
    }

    private void ShowDigits()
    {
        if (_time?.Timer is { } timer)
        {
            Digits.Text = timer.TextAt(_time.Now);
        }
    }

    /// <summary>Everything that says when. It is right for a minute at least.</summary>
    private void ShowWords()
    {
        if (_time is not null)
        {
            ShowReminders(_time);
            ShowCalendar(_time);
            ShowWorld(_time);
        }
    }

    private void ShowReminders(TimeHub time)
    {
        (Reminder Reminder, DateTimeOffset Due, bool IsDue)[] all = [.. time.Upcoming.OrderByDescending(r => r.IsDue)]; // Stable, so still soonest first.
        int due = all.Count(r => r.IsDue), later = all.Length - due;
        var shown = _details ? all.Take(due + _limit).ToArray() : all[..due];
        Rows.Synchronise(
            _rows, shown, r => r.Id, r => r.Reminder.Id, r => new ReminderRow(r.Reminder.Id),
            (row, r, _) => row.Update(r.Reminder, r.IsDue, TimeText.When(r.Due, time.Now, time.Zone), _details));
        int hidden = _details ? all.Length - shown.Length : 0;
        MoreButton.Visibility = Show(hidden > 0);
        MoreButton.Content = $"Show {Math.Min(hidden, MoreRows)} more";
        bool counted = !_details && later > 0;
        string more = due > 0 ? "more " : string.Empty;
        NoReminders.Text = counted ? $"{later} {more}{(later == 1 ? "reminder" : "reminders")}" : "Nothing to remind you of.";
        NoReminders.Margin = new Thickness(0, due > 0 ? 8 : 2, 0, 0);
        NoReminders.Visibility = Show(counted || (all.Length == 0 && !Form.IsOpen));
    }

    private void ShowCalendar(TimeHub time)
    {
        bool shown = _details && _calendar!.IsEnabled;
        CalendarPart.Visibility = Show(shown);
        if (!shown)
        {
            ClearEvents();
            return;
        }

        DateTimeOffset now = time.Now;
        DateOnly today = TimeText.Day(now, time.Zone);
        CalendarHub calendar = _calendar!;
        CalendarEvent? next = calendar.Next;
        CalendarEvent[] rest = [.. calendar.Events.Where(e => e != next && e.End > now && TimeText.Day(e.Start, time.Zone) <= today)];
        CalendarHeading.Margin = new Thickness(0, time.IsEnabled ? 14 : 0, 0, 8);
        NextRow.Visibility = Show(next is not null);
        if (next is not null)
        {
            NextTitle.Text = next.Title;
            NextTitle.ToolTip = next.Title;
            bool soon = TimeText.Day(next.Start, time.Zone) == today;
            NextTime.Text = $"{(soon ? TimeText.Clock(next.Start, time.Zone) : TimeText.When(next.Start, now, time.Zone))} to {TimeText.Clock(next.End, time.Zone)}";
            NextUntil.Text = soon ? TimeText.Until(next.Start - now) : string.Empty;
        }
        else
        {
            ClearNext();
        }

        (string Time, string Title)[] later = [.. rest.Take(LaterRows)
            .Select(e => (e.IsAllDay ? "All day" : e.Start <= now ? "Now" : TimeText.Clock(e.Start, time.Zone), e.Title))];
        double width = later.Length == 0 ? 0 : later.Max(e => WidthOf(e.Time));
        Later.ItemsSource = later.Select(e => new EventRow(e.Time, e.Title, width)).ToArray();
        EventBox.Visibility = Show(next is not null || rest.Length > 0);
        CalendarNote.Text = CalendarText.OnCard(calendar.State, EventBox.Visibility == Visibility.Visible)
            ?? (rest.Length > LaterRows ? $"{rest.Length - LaterRows} more today" : string.Empty);
        CalendarNote.Visibility = Show(CalendarNote.Text.Length > 0);
        CalendarNote.Margin = new Thickness(0, EventBox.Visibility == Visibility.Visible ? 8 : 0, 0, 0);
    }

    /// <summary>A place on Earth is nothing personal, so every display shows them.</summary>
    private void ShowWorld(TimeHub time)
    {
        WorldPart.Visibility = Show(time.Clocks.Count > 0);
        WorldHeading.Margin = new Thickness(0, time.IsEnabled || CalendarPart.Visibility == Visibility.Visible ? 14 : 0, 0, 8);
        WorldRow[] rows = [.. time.Clocks.Select(c => new WorldRow(c.City, TimeText.Clock(time.Now, c.Zone), c.Describe(time.Now, time.Zone)))];
        if (World.ItemsSource is not WorldRow[] old || !old.SequenceEqual(rows))
        {
            World.ItemsSource = rows;
        }
    }

    /// <summary>The titles start at the same place, whichever way this PC writes the time.</summary>
    private double WidthOf(string text)
    {
        var block = new TextBlock { Text = text, FontFamily = FontFamily, FontSize = 12 };
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(block.DesiredSize.Width);
    }

    private void ClearEvents()
    {
        ClearNext();
        Later.ItemsSource = null;
        CalendarNote.Text = string.Empty;
        CalendarPart.Visibility = Visibility.Collapsed;
    }

    private void ClearNext()
    {
        NextTitle.Text = NextTime.Text = NextUntil.Text = string.Empty;
        NextTitle.ToolTip = null;
    }

    /// <summary>Until "in 25 min" is wrong, an event starts or ends, or tomorrow becomes today.</summary>
    private TimeSpan? NextWords()
    {
        if (_time is not { } time || (_rows.Count == 0 && time.Clocks.Count == 0 && CalendarPart.Visibility != Visibility.Visible))
        {
            return null;
        }

        DateTimeOffset now = time.Now;
        DateTime local = TimeZoneInfo.ConvertTime(now, time.Zone).DateTime;
        TimeSpan wait = time.Clocks.Count > 0 ? TimeText.UntilNextMinute(now) : local.Date.AddDays(1) - local;
        if (CalendarPart.Visibility == Visibility.Visible)
        {
            CalendarEvent? next = NextUntil.Text.Length > 0 ? _calendar!.Next : null;
            foreach (CalendarEvent e in _calendar!.Events)
            {
                TimeSpan change = e.Start > now ? e == next ? TimeText.NextChange(e.Start - now)!.Value : e.Start - now
                    : e.End > now ? e.End - now : wait;
                wait = change < wait ? change : wait;
            }
        }

        return wait;
    }

    private void OnAddTime(object sender, RoutedEventArgs e) => _time?.AddTime(Extra);

    private void OnPause(object sender, RoutedEventArgs e) => _time?.TogglePause();

    private void OnStop(object sender, RoutedEventArgs e) => _time?.StopTimer();

    private void OnNew(object sender, RoutedEventArgs e)
    {
        if (_time is not null)
        {
            NewButton.Visibility = Visibility.Hidden; // Its line keeps the height.
            Form.Open(_time, _details);
            ShowWords();
            Grown?.Invoke();
            WritingRequested?.Invoke();
            Form.WhatInput.Focus();
        }
    }

    private void OnMore(object sender, RoutedEventArgs e)
    {
        _limit += MoreRows;
        ShowWords();
        Grown?.Invoke();
    }

    private void OnAction(object sender, RoutedEventArgs e)
    {
        if (_time is not null && sender is Button { DataContext: ReminderRow row, Tag: string action })
        {
            switch (action)
            {
                case "Done":
                    _time.Complete(row.Id);
                    break;
                case "Snooze":
                    _time.Snooze(row.Id, Snooze);
                    break;
                case "Remove":
                    _time.Remove(row.Id);
                    break;
            }
        }
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}

internal sealed record WorldRow(string City, string Time, string Note)
{
    public string Name => $"{City} {Time}, {Note}";
}

internal sealed record EventRow(string Time, string Title, double TimeWidth);

internal sealed class ReminderRow(Guid id) : INotifyPropertyChanged
{
    private (string Text, string Note, bool IsDue)? _state;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; } = id;

    public string Text { get; private set; } = string.Empty;

    public string Note { get; private set; } = string.Empty;

    /// <summary>The whole text, because a long one is cut.</summary>
    public string? Tip { get; private set; }

    public string Name => Note.Length == 0 ? Text : $"{Text}, {Note}";

    public string Glyph { get; private set; } = string.Empty;

    public string Symbol { get; private set; } = string.Empty;

    public Tone Tone { get; private set; }

    public string DoneName => $"Done: {Text}";

    public string SnoozeName => $"Snooze {Text} for 10 minutes";

    public string RemoveName => $"Remove {Text}";

    public Visibility DueVisibility { get; private set; }

    public Visibility RemoveVisibility { get; private set; }

    public Visibility NoteVisibility { get; private set; }

    /// <summary>Without details the row says only that there is a reminder.</summary>
    public void Update(Reminder reminder, bool isDue, string when, bool details)
    {
        string repeat = TimeText.Describe(reminder.Repeat);
        (string, string, bool) state = details
            ? (reminder.Text, repeat.Length == 0 ? when : $"{when} · {repeat}", isDue) : ("Reminder", string.Empty, isDue);
        if (_state == state)
        {
            return;
        }

        _state = state;
        (Text, Note, _) = state;
        Tip = details ? Text : null;
        (Glyph, Symbol, Tone) = isDue ? ("\uEA8F", "!", Tone.Waiting) : ("\uEA8F", string.Empty, Tone.Neutral);
        DueVisibility = isDue ? Visibility.Visible : Visibility.Collapsed;
        RemoveVisibility = isDue ? Visibility.Collapsed : Visibility.Visible;
        NoteVisibility = Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }
}
