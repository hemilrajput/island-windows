using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Island.Core.Time;

namespace Island.Desktop;

/// <summary>Writes a reminder on the card. What was typed stays in memory when the card closes, until it is saved or cancelled.</summary>
internal partial class ReminderForm : UserControl
{
    private TimeHub? _time;
    private (string What, string Date, string Time, ReminderRepeat Repeat)? _draft;
    private bool _filling;

    public ReminderForm()
    {
        InitializeComponent();
        Visibility = Visibility.Collapsed;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && e.OriginalSource is TextBox)
            {
                e.Handled = true;
                TrySave();
            }
        };
        SizeChanged += (_, _) => Grown?.Invoke();
    }

    /// <summary>The reminder is saved, or nobody wants it any more.</summary>
    public event Action? Finished;

    /// <summary>The card may need more room.</summary>
    public event Action? Grown;

    public bool IsOpen => Visibility == Visibility.Visible;

    private DateOnly Today => TimeText.Day(_time!.Now, _time.Zone);

    internal ReminderRepeat Repeat
    {
        get => (ReminderRepeat)Math.Max(0, Array.FindIndex(Choices, c => c.IsChecked == true));
        set => Choices[(int)value].IsChecked = true;
    }

    internal RadioButton[] Choices => [.. Repeats.Children.OfType<RadioButton>()];

    /// <summary>
    /// Goes on with what was written before, or suggests the next full hour. A display that shows no details starts anew,
    /// because the words may be from a time when nobody else could see them.
    /// </summary>
    public void Open(TimeHub time, bool details)
    {
        _draft = details ? _draft : null;
        _time = time;
        _filling = true;
        DateTime next = TimeZoneInfo.ConvertTime(time.Now, time.Zone).DateTime.AddHours(1); // At least half an hour away.
        next = next.Minute > 30 ? next.AddHours(1) : next;
        (WhatInput.Text, DateInput.Text, TimeInput.Text, Repeat) = _draft ?? (
            string.Empty, next.Date == Today.ToDateTime(default) ? "Today" : "Tomorrow",
            next.Date.AddHours(next.Hour).ToString("t", CultureInfo.CurrentCulture), ReminderRepeat.None);
        _filling = false;
        Visibility = Visibility.Visible;
        Explain();
    }

    /// <summary>The page is left. Nothing personal stays in the window.</summary>
    public void PutAway()
    {
        if (IsOpen)
        {
            _draft = (WhatInput.Text, DateInput.Text, TimeInput.Text, Repeat);
            Empty();
        }
    }

    /// <summary>Saves and returns null, or says why not.</summary>
    internal string? Save()
    {
        if (_time is not { IsEnabled: true } hub)
        {
            return "Reminders are turned off in Settings.";
        }

        if (hub.IsFull)
        {
            return $"You already have {ReminderList.Maximum} reminders. Remove one first.";
        }

        if (string.IsNullOrWhiteSpace(WhatInput.Text))
        {
            return Refuse(WhatInput, "Write what to remind you of.");
        }

        if (TimeText.ReadDate(DateInput.Text, Today) is not { } date)
        {
            return Refuse(DateInput, "Island can't read this date. Try “tomorrow”, “Friday” or “12 March”.");
        }

        if (TimeText.ReadTime(TimeInput.Text) is not { } time)
        {
            return Refuse(TimeInput, "Island can't read this time. Write it like 14:30 or 2:30 pm.");
        }

        if (hub.AddReminder(WhatInput.Text, date.ToDateTime(time), Repeat))
        {
            return null;
        }

        return ClockTime.At(date.ToDateTime(time), hub.Zone) <= hub.Now
            ? Refuse(TimeInput, "This moment has passed. Choose a later one.")
            : Refuse(WhatInput, "Write what to remind you of."); // Only characters that cannot be shown.
    }

    private static string Refuse(TextBox where, string why)
    {
        where.Focus();
        where.SelectAll();
        return why;
    }

    private void TrySave()
    {
        if (Save() is { } why)
        {
            (Refusal.Text, Meaning.Text) = (why, string.Empty);
            IslandWindow.Announce(Refusal);
        }
        else
        {
            Finish();
        }
    }

    private void Finish()
    {
        Empty();
        _draft = null;
        Finished?.Invoke();
    }

    private void Empty()
    {
        Visibility = Visibility.Collapsed;
        _filling = true;
        WhatInput.Text = DateInput.Text = TimeInput.Text = Meaning.Text = Refusal.Text = string.Empty;
        WhatInput.IsUndoEnabled = false; // Forgets what could be brought back.
        WhatInput.IsUndoEnabled = true;
        _filling = false;
    }

    private void OnSave(object sender, RoutedEventArgs e) => TrySave();

    private void OnCancel(object sender, RoutedEventArgs e) => Finish();

    private void OnRepeat(object sender, RoutedEventArgs e) => Explain();

    private void OnTyped(object sender, TextChangedEventArgs e) => Explain();

    private void Explain()
    {
        if (_filling || !IsInitialized || _time is not { } hub)
        {
            return;
        }

        Refusal.Text = string.Empty;
        if (TimeText.ReadDate(DateInput.Text, Today) is not { } date || TimeText.ReadTime(TimeInput.Text) is not { } time)
        {
            Meaning.Text = string.Empty;
            return;
        }

        if (Reminder.Create("-", date.ToDateTime(time), Repeat, hub.Now)?.DueIn(hub.Zone) is not { } due)
        {
            Meaning.Text = "This moment has passed.";
            return;
        }

        string moment = $"{TimeZoneInfo.ConvertTime(due, hub.Zone).ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture)}, {TimeText.Clock(due, hub.Zone)}";
        Meaning.Text = Repeat == ReminderRepeat.None ? moment : $"{TimeText.Describe(Repeat)}, first on {moment}";
    }
}
