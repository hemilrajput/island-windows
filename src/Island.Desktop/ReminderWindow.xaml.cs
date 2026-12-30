using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Time;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>A small ordinary window to write a reminder, because the card never takes the keyboard.</summary>
internal partial class ReminderWindow : Window
{
    private static readonly Dip PreferredWidth = new(420), PreferredHeight = new(388);

    private readonly TimeHub _time;

    public ReminderWindow(TimeHub time)
    {
        _time = time;
        InitializeComponent();
        DateTime next = TimeZoneInfo.ConvertTime(time.Now, time.Zone).DateTime.AddHours(1); // The next full hour, at least half an hour away.
        next = next.Minute > 30 ? next.AddHours(1) : next;
        DateInput.Text = next.Date == Today.ToDateTime(default) ? "Today" : "Tomorrow";
        TimeInput.Text = next.Date.AddHours(next.Hour).ToString("t", CultureInfo.CurrentCulture);
    }

    private DateOnly Today => TimeText.Day(_time.Now, _time.Zone);

    /// <summary>Shows and activates the window, centred in the chosen work area.</summary>
    public void Open(Surface screen)
    {
        if (!IsVisible)
        {
            long width = Math.Min(PreferredWidth.ToPixels(screen.Dpi), screen.Work.Width);
            long height = Math.Min(PreferredHeight.ToPixels(screen.Dpi), screen.Work.Height);
            int left = (int)(screen.Work.Left + (screen.Work.Width - width) / 2);
            int top = (int)(screen.Work.Top + (screen.Work.Height - height) / 2);
            var bounds = new PixelRect(left, top, (int)(left + width), (int)(top + height));
            nint handle = new WindowInteropHelper(this).EnsureHandle();
            OverlayWindow.Move(handle, bounds);
            OverlayWindow.Move(handle, bounds); // Undo any resize suggested while crossing DPI boundaries.
            Show();
        }

        Activate(); // Asked for twice: keep what is written.
    }

    /// <summary>Saves and returns null, or says why not.</summary>
    internal string? Save()
    {
        if (!_time.IsEnabled)
        {
            return "Reminders are turned off in Settings.";
        }

        if (_time.IsFull)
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

        var repeat = (ReminderRepeat)RepeatInput.SelectedIndex;
        if (_time.AddReminder(WhatInput.Text, date.ToDateTime(time), repeat))
        {
            return null;
        }

        return ClockTime.At(date.ToDateTime(time), _time.Zone) <= _time.Now
            ? Refuse(TimeInput, "This moment has passed. Choose a later one.")
            : Refuse(WhatInput, "Write what to remind you of."); // Only characters that cannot be shown.
    }

    private string Refuse(TextBox where, string why)
    {
        where.Focus();
        where.SelectAll();
        return why;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Save() is { } why)
        {
            Refusal.Text = why;
            Meaning.Text = string.Empty;
            Refusal.BringIntoView();
            IslandWindow.Announce(Refusal);
        }
        else
        {
            Close();
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private void OnRepeat(object sender, SelectionChangedEventArgs e) => Explain();

    private void OnTyped(object sender, TextChangedEventArgs e) => Explain();

    private void Explain()
    {
        if (!IsInitialized)
        {
            return; // The first texts arrive while the window is still being built.
        }

        Refusal.Text = string.Empty;
        if (TimeText.ReadDate(DateInput.Text, Today) is not { } date || TimeText.ReadTime(TimeInput.Text) is not { } time)
        {
            Meaning.Text = string.Empty;
            return;
        }

        var repeat = (ReminderRepeat)RepeatInput.SelectedIndex;
        if (Reminder.Create("-", date.ToDateTime(time), repeat, _time.Now)?.DueIn(_time.Zone) is not { } due)
        {
            Meaning.Text = "This moment has passed.";
            return;
        }

        string moment = $"{TimeZoneInfo.ConvertTime(due, _time.Zone).ToString("ddd d MMM yyyy", CultureInfo.InvariantCulture)}, {TimeText.Clock(due, _time.Zone)}";
        Meaning.Text = repeat == ReminderRepeat.None ? moment : $"{TimeText.Describe(repeat)}, first on {moment}";
    }
}
