using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Alerts;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Core.Time;
using Island.Desktop;
using Island.Windows.Displays;
using Island.Windows.Shell;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

/// <summary>The pages for time, files and copied items. Everything is made up, and the real clipboard is never used.</summary>
[Collection("Windows")]
public class TimeFilesClipsTests
{
    private static readonly CardPage[] NewPages = [CardPage.Time, CardPage.Shelf, CardPage.Clipboard];

    /// <summary>With the real styles, on the widest and on the narrowest card.</summary>
    [Theory]
    [InlineData(1920, IslandShape.Floating)]
    [InlineData(296, IslandShape.Floating)]
    [InlineData(1920, IslandShape.Attached)]
    [InlineData(296, IslandShape.Attached)]
    public void New_pages_fit_and_every_tab_can_be_hit(int width, IslandShape shape) => Run(() =>
    {
        using var desk = new Desk(width, styled: true, shape);
        desk.Time.Apply(true);
        desk.Shelf.Apply(true);
        desk.Clips.Apply(true);
        desk.Notes.Apply(true);
        desk.Windows.Refresh(); // Switching an empty feed on is a change of settings, not of the feed.
        desk.Expand(true);
        FitAll(); // Empty.

        desk.Time.StartTimer(TimeSpan.FromMinutes(25));
        desk.Keep("a.txt", "b.txt");
        desk.Copy(new ClipboardContent(Text: "one"));
        desk.Copy(new ClipboardContent(Text: "https://example.org"));
        desk.Clips.Pin(desk.Clips.History.Items[0].Id, true);
        FitAll();

        desk.FillPersonal(); // Reminders, one of them due, and a calendar.
        desk.Clock.Now += TimeSpan.FromMinutes(30);
        desk.Time.Refresh();
        Assert.True(desk.Time.IsTimerOver);
        desk.Play(Cover());
        desk.Controls.Apply(true);
        if (width == 1920)
        {
            FitAll();
        }

        foreach (CardPage page in Enum.GetValues<CardPage>())
        {
            Click(Tab(desk.Open, page));
            Settle(desk);
            Button[] tools = [desk.Open.SettingsButton];
            Rect[] targets = [.. Enum.GetValues<CardPage>().Select(p => (Button)Tab(desk.Open, p)).Concat(tools).Select(b => Bounds(b, desk.Open))];
            Assert.All(targets, t => Assert.True(t.Width >= (width == 1920 ? 28 : 24) && t.Height >= 28, $"{t} on {page} at {width}"));
            Assert.All(targets.Zip(targets.Skip(1)), pair => Assert.True(pair.First.Right <= pair.Second.Left + 0.5, $"{pair} on {page} at {width}"));
            Assert.True(targets[^1].Right <= desk.Open.ShapeBounds.Width);
        }

        void FitAll()
        {
            foreach (CardPage page in NewPages)
            {
                Click(Tab(desk.Open, page));
                Settle(desk);
                Fits(desk.Details);
                if (page != CardPage.Clipboard)
                {
                    Click(Tab(desk.Closed, page));
                    Settle(desk);
                    Fits(desk.Counts);
                }
            }
        }
    });

    [Fact]
    public void Strip_on_a_trusted_display_still_shows_counts_only() => Run(() =>
    {
        using var desk = new Desk(shape: IslandShape.TaskStrip);
        desk.FillPersonal();
        desk.Time.StartTimer(TimeSpan.FromMinutes(25));
        desk.Play(Cover());
        desk.Windows.Refresh();
        Assert.Equal("Island. Active 0. Review 0. 0 unread.", AutomationProperties.GetName(desk.Open));
        Assert.False(desk.Open.AllowDrop || desk.Open.IsCounting || desk.Open.Time.IsTicking);
        Assert.Null(desk.Open.MiniCover.Background);
        Assert.Null(desk.Open.Media.Cover.Background);
        Assert.False(desk.Open.Pages.Children.Contains(desk.Open.Clips));
        foreach (TextBlock text in Find(desk.Open).OfType<TextBlock>())
        {
            Assert.DoesNotContain("secret", text.Text + text.ToolTip + AutomationProperties.GetName(text));
        }
    });

    [Fact]
    public void Digits_tick_only_where_they_can_be_seen() => Run(() =>
    {
        using var desk = new Desk();
        Assert.False(desk.Open.IsCounting || desk.Open.Time.IsTicking);
        desk.Time.Apply(true);
        desk.Time.StartTimer(TimeSpan.FromMinutes(25));
        Assert.True(desk.Open.IsCounting);
        Assert.Equal("25:00", desk.Open.Summary.Text);

        desk.Clock.Now += TimeSpan.FromSeconds(17);
        Until(() => desk.Open.Summary.Text == "24:43"); // By itself.

        desk.Expand(true);
        Click(desk.Open.TimeButton);
        Assert.True(desk.Open.Time.IsTicking);
        Assert.False(desk.Open.IsCounting); // The small island is out of sight.
        Assert.Equal("24:43", desk.Open.Time.Digits.Text);
        desk.Clock.Now += TimeSpan.FromSeconds(3);
        Until(() => desk.Open.Time.Digits.Text == "24:40");

        desk.Time.TogglePause();
        Assert.False(desk.Open.Time.IsTicking);
        desk.Time.TogglePause();
        Assert.True(desk.Open.Time.IsTicking);
        Click(desk.Open.MainButton);
        Assert.False(desk.Open.IsCounting || desk.Open.Time.IsTicking);

        desk.Expand(false);
        Assert.True(desk.Open.IsCounting);
        desk.Report("one"); // Tasks that only finished do not take the place of the digits.
        Assert.True(desk.Open.IsCounting);

        foreach (IslandHost host in desk.Windows.Hosts)
        {
            host.SetVisible(false);
        }

        Assert.False(desk.Open.IsCounting || desk.Closed.IsCounting || desk.Open.Time.IsTicking);
        desk.Clock.Now += TimeSpan.FromMinutes(1);
        desk.Details.SetVisible(true);
        Assert.StartsWith("23:", desk.Open.Summary.Text); // Right from the first frame.
        Report(desk.Tasks, "two", TaskState.Waiting);
        Assert.False(desk.Open.IsCounting);
        Assert.Equal("1", desk.Open.Summary.Text);
    });

    [Fact]
    public void Something_due_opens_the_time_page_and_can_be_settled_there() => Run(() =>
    {
        using var desk = new Desk();
        desk.FillPersonal();
        Assert.Equal("secret-reminder one", desk.Open.Summary.Text);
        Assert.Equal("Reminder", desk.Closed.Summary.Text);
        desk.Expand(true);
        Assert.Equal((CardPage.Time, CardPage.Time), (desk.Details.Page, desk.Counts.Page));
        Assert.Equal((2, 1), (desk.Open.Time.RowCount, desk.Closed.Time.RowCount));
        Assert.Equal("1 more reminder", desk.Closed.Time.NoReminders.Text);
        Assert.False(desk.Closed.Time.CalendarPart.IsVisible);
        Assert.Equal("secret-event one", desk.Open.Time.NextTitle.Text);
        Assert.Equal("in 28 min", desk.Open.Time.NextUntil.Text);

        Assert.Equal("1 due now", desk.Open.Time.NoReminders.Text);

        Click(Named(desk.Closed.Time, "Snooze Reminder for 10 minutes"));
        Assert.False(desk.Time.HasDue);
        Assert.Equal("2 reminders", desk.Closed.Time.NoReminders.Text);
        desk.Clock.Now += TimeSpan.FromMinutes(11);
        desk.Time.Refresh();
        Assert.True(desk.Time.HasDue);
        Click(Named(desk.Open.Time, "Done: secret-reminder one"));
        Click(Named(desk.Open.Time, "Remove secret-reminder two"));
        Assert.Empty(desk.Time.Upcoming);

        Click(Named(desk.Open.Time, "Start a 5 minute timer"));
        desk.Clock.Now += TimeSpan.FromMinutes(6);
        desk.Time.Refresh();
        Assert.True(desk.Open.Time.Over.IsVisible);
        Click(Named(desk.Open.Time.Over, "Add 5 minutes"));
        Assert.True(desk.Open.Time.Running.IsVisible);
        Click(Named(desk.Open.Time.Running, "Stop timer"));
        Assert.True(desk.Open.Time.Idle.IsVisible);

        desk.Expand(false);
        desk.Time.StartTimer(TimeSpan.FromMinutes(5));
        desk.Clock.Now += TimeSpan.FromMinutes(6);
        desk.Time.Refresh();
        Assert.Equal(("Timer finished", "Timer finished"), (desk.Open.Summary.Text, desk.Closed.Summary.Text));
        Report(desk.Tasks, "one", TaskState.Waiting);
        desk.Expand(true);
        Assert.Equal(CardPage.Main, desk.Details.Page); // Someone waiting comes first.
    });

    [Fact]
    public void Without_details_a_calendar_alone_has_no_page() => Run(() =>
    {
        using var desk = new Desk();
        desk.Subscribe();
        desk.Expand(true);
        Assert.True(desk.Open.TimeButton.IsVisible);
        Assert.False(desk.Closed.TimeButton.IsVisible);
        Click(desk.Open.TimeButton);
        Assert.False(desk.Open.Time.ReminderPart.IsVisible);
        Fits(desk.Details);
        desk.Windows.SetRedacted(true); // For example while a display change is not confirmed.
        Assert.Equal(CardPage.Main, desk.Details.Page);
        Assert.DoesNotContain("secret", Words(desk.Open));
    });

    [Fact]
    public void Files_are_refused_while_the_shelf_is_off() => Run(() =>
    {
        using var desk = new Desk();
        string file = Path.GetTempFileName();
        try
        {
            Assert.False(desk.Open.AllowDrop);
            Assert.Equal(DragDropEffects.None, Raise(desk.Open, DragDrop.DragEnterEvent, file));
            Assert.Equal(DragDropEffects.None, Raise(desk.Open, DragDrop.DropEvent, file));
            Wait(400);
            Assert.False(desk.Open.IsExpanded);
            Assert.Empty(desk.Shelf.Shelf.Items);

            desk.Shelf.Apply(true);
            desk.Windows.Refresh();
            Assert.True(desk.Open.AllowDrop);
            Assert.Equal(DragDropEffects.Copy, Raise(desk.Open, DragDrop.DragOverEvent, file));
            Assert.Equal(DragDropEffects.Link, Raise(desk.Open, DragDrop.DragOverEvent, file, DragDropEffects.Link | DragDropEffects.Move));
            Assert.Equal(DragDropEffects.None, Raise(desk.Open, DragDrop.DragOverEvent, file, DragDropEffects.Move)); // Never a move.
            Assert.Equal(DragDropEffects.None, Raise(desk.Open, DragDrop.DragOverEvent, null)); // Text, for example.

            desk.Shelf.Apply(false);
            desk.Windows.Refresh();
            Assert.False(desk.Open.AllowDrop);
        }
        finally
        {
            File.Delete(file);
        }
    });

    [Fact]
    public void Files_held_over_an_island_open_the_shelf_and_stay_nameless_without_details() => Run(() =>
    {
        using var desk = new Desk();
        desk.Shelf.Apply(true);
        desk.Windows.Refresh();
        string folder = Directory.CreateTempSubdirectory("IslandTests-").FullName, file = Path.Combine(folder, "secret-file.txt");
        File.WriteAllText(file, "x");
        try
        {
            Raise(desk.Closed, DragDrop.DragEnterEvent, file);
            Until(() => desk.Closed.IsExpanded);
            Assert.Equal(CardPage.Shelf, desk.Counts.Page);
            Raise(desk.Closed, DragDrop.DropEvent, file);
            Until(() => desk.Shelf.Shelf.Items.Count == 1);
            Assert.Equal(0, desk.Closed.Shelf.RowCount);
            Assert.Equal("1 file", desk.Closed.Shelf.Message.Text);
            Assert.DoesNotContain("secret", Words(desk.Closed) + Tree(desk.Closed));
            Assert.True(File.Exists(file));

            Raise(desk.Closed, DragDrop.DragEnterEvent, file);
            Raise(desk.Closed, DragDrop.DragLeaveEvent, file);
            Until(() => !desk.Closed.IsExpanded);
            Assert.Equal("x", File.ReadAllText(file));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public void Dragging_out_offers_a_copy_or_a_link_and_never_a_move() => Run(() =>
    {
        using var desk = new Desk();
        desk.Shelf.Apply(true);
        string file = desk.Keep("a.txt")[0];
        desk.Expand(true);
        Click(desk.Open.ShelfButton);
        Assert.Equal(1, desk.Open.Shelf.RowCount);
        (DataObject Data, DragDropEffects Effects)? given = null;
        DragDropEffects onItself = DragDropEffects.All;
        desk.Open.Shelf.Drag = (data, effects) =>
        {
            given = (data, effects);
            onItself = Raise(desk.Open, DragDrop.DragOverEvent, file);
            return DragDropEffects.Copy;
        };
        Guid id = desk.Shelf.Shelf.Items[0].Id;
        Desk.Finish(desk.Open.Shelf.DragOutAsync(id));
        Assert.Equal(DragDropEffects.Copy | DragDropEffects.Link, given!.Value.Effects);
        Assert.Equal([file], given.Value.Data.GetFileDropList().Cast<string>());
        Assert.False(given.Value.Data.GetDataPresent("Preferred DropEffect"));
        Assert.Equal(DragDropEffects.None, onItself);
        Assert.False(desk.Open.Shelf.IsDragging);
        Assert.True(File.Exists(file));
        Assert.Single(desk.Shelf.Shelf.Items); // It stays until someone removes it.

        File.Delete(file);
        given = null;
        Desk.Finish(desk.Open.Shelf.DragOutAsync(id));
        Assert.Null(given);
        Assert.Equal("Drop files here", Find(desk.Open.Shelf.Empty).OfType<TextBlock>().First(t => t.IsVisible && t.FontWeight == FontWeights.SemiBold).Text);
    });

    [Theory]
    [InlineData(1920)]
    [InlineData(296)]
    public void Selected_files_leave_together_and_another_one_alone(int width) => Run(() =>
    {
        using var desk = new Desk(width, styled: true, IslandShape.Attached);
        desk.Shelf.Apply(true);
        string[] files = desk.Keep("a.txt", "b.txt", "c.txt");
        desk.Expand(true);
        Click(desk.Open.ShelfButton);
        Click(desk.Closed.ShelfButton);
        ShelfView shelf = desk.Open.Shelf;
        string[] taken = [];
        DragDropEffects answer = DragDropEffects.Copy;
        shelf.Drag = (data, _) =>
        {
            taken = [.. data.GetFileDropList().Cast<string>()];
            return answer;
        };
        ShelfRow[] rows = [.. shelf.List.Items.Cast<ShelfRow>()];
        shelf.Toggle(rows[0].Id);
        shelf.Toggle(rows[2].Id);
        Settle(desk);
        Fits(desk.Details);
        Assert.Equal(("2 of 3 selected", "Selected", ""), (shelf.Message.Text, rows[0].Status, rows[1].Status));
        Desk.Finish(shelf.DragOutAsync(rows[1].Id));
        Assert.Equal([files[1]], taken); // Not one of the selected.
        Assert.False(rows[0].IsSelected); // Something arrived, so the selection starts again.

        Click(shelf.SelectButton);
        Assert.Equal(("3 of 3 selected", "Select none"), (shelf.Message.Text, shelf.SelectButton.Content));
        answer = DragDropEffects.None; // Let go over a place that takes no files.
        Desk.Finish(shelf.DragOutAsync(rows[1].Id));
        Assert.Equal(files, taken);
        Assert.All(rows, r => Assert.True(r.IsSelected));
        desk.Shelf.Remove(rows[0].Id);
        Assert.Equal("2 of 2 selected", shelf.Message.Text);
        Click(shelf.SelectButton);
        Assert.Equal(("2 files", "Select all"), (shelf.Message.Text, shelf.SelectButton.Content));
        Assert.False(desk.Closed.Shelf.SelectButton.IsVisible); // Counts only, so there is nothing to choose from.

        shelf.Toggle(rows[1].Id);
        Click(desk.Open.MainButton);
        Click(desk.Open.ShelfButton);
        Assert.DoesNotContain(shelf.List.Items.Cast<ShelfRow>(), r => r.IsSelected); // A selection does not outlive the page.
    });

    [Fact]
    public void Chosen_item_is_put_back_and_pinned_ones_come_first() => Run(() =>
    {
        using var desk = new Desk();
        desk.Clips.Apply(true);
        desk.Copy(new ClipboardContent(Text: "one"));
        desk.Copy(new ClipboardContent(Text: "two"));
        desk.Expand(true);
        Click(desk.Open.ClipboardButton);
        Click(Starting(desk.Open.Clips, "Copy one"));
        Assert.Equal("one", Assert.Single(desk.PutBack).GetText());
        Assert.Equal("Copied. Paste it where you want it.", desk.Open.Clips.Message.Text);
        desk.ClipboardIsFree = false;
        Click(Starting(desk.Open.Clips, "Copy two"));
        Assert.StartsWith("Another app", desk.Open.Clips.Message.Text);

        Click(Named(desk.Open.Clips, "Pin one"));
        desk.Open.UpdateLayout();
        ClipRow[] cards = [.. desk.Open.Clips.List.Items.Cast<ClipRow>()];
        Assert.Equal(["one", "two"], cards.Select(c => c.Title));
        Assert.Equal([1.0, 0.0], cards.Select(c => c.ToolsOpacity)); // The pin of the first one can always be seen.
        Assert.True(desk.Clips.History.Items.Single(i => i.Text == "one").IsPinned);
        Click(desk.Open.Clips.ClearButton);
        Assert.Equal("one", Assert.Single(desk.Clips.History.Items).Text);
        Assert.False(desk.Open.Clips.ClearButton.IsEnabled);
        Assert.True(desk.Open.Clips.HasTimer); // For the ages.
        desk.Expand(false);
        Assert.False(desk.Open.Clips.HasTimer);
        Assert.Equal(0, desk.Open.Clips.RowCount);
    });

    [Fact]
    public void Long_history_draws_only_the_rows_in_sight() => Run(() =>
    {
        using var desk = new Desk(styled: true);
        desk.Clips.Apply(true);
        desk.Copy(new ClipboardContent(Png: Png(400, 10)));
        desk.Copy(new ClipboardContent(Text: new string('x', 100_000)));
        for (int i = 0; i < 97; i++)
        {
            desk.Copy(new ClipboardContent(Text: $"Item {i}"));
        }

        desk.Copy(new ClipboardContent(Png: Png(600, 300)));
        Assert.Equal(100, desk.Clips.History.Items.Count);
        desk.Expand(true);
        Click(desk.Open.ClipboardButton);
        Settle(desk);
        ClipRow[] rows = [.. desk.Open.Clips.List.Items.Cast<ClipRow>()];
        Assert.Equal(100, rows.Length);
        Assert.InRange(Find(desk.Open.Clips.List).OfType<Button>().Count(b => b.IsVisible), 9, 30); // Three for each card that is drawn.
        Assert.Equal((true, false), (rows[0].IsThumbnailRequested, rows[^1].IsThumbnailRequested));
        Until(() => rows[0].Thumbnail is not null);
        Assert.InRange(((BitmapSource)rows[0].Thumbnail!).PixelWidth, 1, 480);
        Assert.All(rows, r => Assert.True(r.CopyName.Length < 120));
    });

    [Theory]
    [InlineData(1920)]
    [InlineData(296)]
    public void Names_of_the_usual_power_plans_are_never_cut(int width) => Run(() =>
    {
        foreach (string plan in (string[])["Balanced", "High performance", "Power saver", "Ultimate Performance", "A name that someone made far too long for any tile to hold"])
        {
            using var desk = new Desk(width, styled: true) { Plan = plan };
            desk.Controls.Apply(true);
            desk.Expand(true);
            Click(desk.Open.ControlsButton);
            Settle(desk);
            Fits(desk.Details);
            foreach (GlyphButton choice in desk.Open.Controls.Modes.Children)
            {
                Click(choice); // The chosen one is bold, which is wider.
                desk.Open.UpdateLayout();
                Assert.Null(System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(desk.Open.Controls.Modes));
                TextBlock word = Find(choice).OfType<TextBlock>().Single(t => t.Text == choice.Label);
                Assert.True(choice.IsOn && word.TranslatePoint(default, choice).X >= 1 && word.TranslatePoint(new Point(word.ActualWidth, 0), choice).X <= choice.ActualWidth - 1, $"{choice.Label} is cut at {width}.");
            }

            GlyphButton tile = desk.Open.Controls.PlanButton;
            Assert.Equal((plan, $"Power: {plan}"), (tile.ToolTip, AutomationProperties.GetName(tile) is { Length: > 0 } name ? name : tile.Content));
            TextBlock text = Find(tile).OfType<TextBlock>().Single(t => t.Text == plan);
            var free = new TextBlock { Text = plan, FontFamily = text.FontFamily, FontSize = text.FontSize, TextWrapping = TextWrapping.Wrap };
            free.Measure(new Size(text.ActualWidth, double.PositiveInfinity));
            Assert.Equal(!plan.StartsWith("A name"), free.DesiredSize.Height <= text.ActualHeight + 1);
            foreach (string word in plan.Split(' '))
            {
                var one = new TextBlock { Text = word, FontFamily = text.FontFamily, FontSize = text.FontSize };
                one.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(one.DesiredSize.Width <= text.ActualWidth + 1, $"{word} is cut at {width}.");
            }
        }
    });

    [Fact]
    public void New_reminder_says_what_is_wrong_and_what_it_understood() => Run(() =>
    {
        using var desk = new Desk(styled: true);
        desk.Time.Apply(true);
        desk.Expand(true);
        Click(desk.Open.TimeButton);
        ReminderForm form = desk.Open.Time.Form;
        Assert.False(form.IsOpen);
        Click(desk.Open.Time.NewButton);
        Settle(desk);
        Fits(desk.Details);
        Assert.Equal("Write what to remind you of.", form.Save());
        form.WhatInput.Text = "Water the plants";
        form.DateInput.Text = "someday";
        Assert.StartsWith("Island can't read this date.", form.Save());
        form.DateInput.Text = "today";
        form.TimeInput.Text = "late";
        Enter(form.TimeInput);
        Assert.StartsWith("Island can't read this time.", form.Refusal.Text);
        form.TimeInput.Text = "8:00";
        Assert.Equal((string.Empty, "This moment has passed."), (form.Refusal.Text, form.Meaning.Text));
        Assert.StartsWith("This moment has passed.", form.Save());
        Assert.Empty(desk.Time.Upcoming);

        form.DateInput.Text = "fri";
        form.Repeat = ReminderRepeat.Weekly;
        Assert.StartsWith("Every week, first on Fri 8 May 2026", form.Meaning.Text);
        Click(desk.Open.MainButton); // Something else first.
        Assert.Equal((false, ""), (form.IsOpen, form.WhatInput.Text));
        Click(desk.Open.TimeButton);
        Click(desk.Open.Time.NewButton);
        Assert.Equal(("Water the plants", "fri", ReminderRepeat.Weekly), (form.WhatInput.Text, form.DateInput.Text, form.Repeat));
        Enter(form.WhatInput);
        Assert.False(form.IsOpen);
        Reminder saved = Assert.Single(desk.Time.Upcoming).Reminder;
        Assert.Equal(("Water the plants", ReminderRepeat.Weekly), (saved.Text, saved.Repeat));
        Assert.Equal(1, desk.Open.Time.RowCount);
        Assert.Equal(Enum.GetValues<ReminderRepeat>().Length, form.Choices.Length);

        Click(desk.Open.Time.NewButton);
        Assert.Equal(("", ReminderRepeat.None), (form.WhatInput.Text, form.Repeat)); // Not the last one again.
    });

    [Fact]
    public void Settings_never_show_the_calendar_link_again() => Run(() =>
    {
        string folder = Directory.CreateTempSubdirectory("IslandTests-").FullName;
        try
        {
            using var service = new SettingsService(new SettingsStore(folder), Dispatcher.CurrentDispatcher);
            List<string> links = [];
            bool good = false;
            var window = new SettingsWindow(service)
            {
                SaveCalendarLink = link =>
                {
                    links.Add(link);
                    return Task.FromResult(good);
                },
            };
            var surface = new Surface(new SurfaceId(Guid.NewGuid()), null, new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1032), 96, true, false, false, new DisplayIdentity("f", "m")) { CanConfirm = true };
            service.Update(s => SettingsEditor.AddProfile(s, surface.Identity!, new ProfileId(Guid.NewGuid()), "Laptop"), prompt: true);
            void Show() => window.Update(DisplayPolicy.MatchProfiles(new Topology(1, [surface]), service.Current), null);
            Show();
            Assert.Equal( // The list leads to a section by its place.
                window.Sections.Children.Cast<Panel>().Select(s => ((TextBlock)s.Children[0]).Text),
                window.Nav.Items.Cast<ListBoxItem>().Select(i => (string)i.Content));
            window.CalendarBox.IsChecked = window.RemindersBox.IsChecked = window.ShelfBox.IsChecked = window.ClipsBox.IsChecked = true;
            Assert.Equal((true, true, true, true), (service.Current.Calendar, service.Current.Reminders, service.Current.Shelf, service.Current.ClipboardHistory));
            Show();
            Assert.Equal(Visibility.Visible, window.CalendarPanel.Visibility);
            window.ShowCalendar(CalendarState.NoLink, null, false, 0);
            Assert.Equal(Visibility.Collapsed, window.RemoveCalendar.Visibility);

            Click(window.SaveCalendar);
            Assert.Empty(links); // Nothing written, so nothing to save, and nothing is removed.
            window.CalendarLink.Password = "http://calendar.example/secret";
            Click(window.SaveCalendar);
            Assert.StartsWith("That isn't a secure calendar link.", window.CalendarProblem.Text);
            good = true;
            window.CalendarLink.Password = "https://calendar.example/secret";
            Click(window.SaveCalendar);
            window.ShowCalendar(CalendarState.Ready, "calendar.example", false, 1);
            Assert.Equal(["http://calendar.example/secret", "https://calendar.example/secret"], links);
            Assert.Equal(string.Empty, window.CalendarLink.Password);
            Assert.Equal("Connected to calendar.example.", window.CalendarStatus.Text);
            Assert.StartsWith("1 event is left out", window.CalendarSkipped.Text);
            Assert.DoesNotContain("secret", Words(window));
            Click(window.RemoveCalendar);
            Assert.Equal(string.Empty, links[^1]);

            int cleared = 0;
            window.ClearClipsRequested += () => cleared++;
            Click(window.ClearClips);
            Assert.Equal(1, cleared);

            Assert.True(window.Gap.IsEnabled);
            window.ShapeChoice.SelectedIndex = (int)IslandShape.Attached;
            window.SurfaceChoice.SelectedIndex = (int)IslandSurface.Frosted;
            Assert.Equal((IslandShape.Attached, IslandSurface.Frosted), (service.Current.Shape, service.Current.Surface));
            Show();
            Assert.False(window.Gap.IsEnabled);
            Assert.NotEmpty(window.GapNote.Text);

            Assert.Equal((0, 1), (window.CornerChoice.SelectedIndex, window.HoverChoice.SelectedIndex));
            window.CornerChoice.SelectedIndex = 2;
            window.HoverChoice.SelectedIndex = 2;
            Assert.Equal((0, 600, 700), (service.Current.CornerRadiusDip, service.Current.HoverOpenMs, service.Current.HoverCloseMs));
            service.Update(s => s with { CornerRadiusDip = 7, HoverOpenMs = 333 });
            Show();
            Assert.Equal((-1, -1), (window.CornerChoice.SelectedIndex, window.HoverChoice.SelectedIndex));
            window.CornerChoice.SelectedIndex = 1;
            Assert.Equal((10, 333, 700), (service.Current.CornerRadiusDip, service.Current.HoverOpenMs, service.Current.HoverCloseMs)); // Values written by hand stay.
            window.Close();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    });

    private static Rect Bounds(FrameworkElement element, IslandWindow window) =>
        element.TransformToAncestor(window.Shape).TransformBounds(new Rect(element.RenderSize));

    private static Button Named(DependencyObject root, string name) => Buttons(root).Single(b => AutomationProperties.GetName(b) == name);

    private static Button Starting(DependencyObject root, string name) => Buttons(root).Single(b => AutomationProperties.GetName(b).StartsWith(name));

    private static IEnumerable<Button> Buttons(DependencyObject root)
    {
        ((UIElement)root).UpdateLayout();
        return Find(root).OfType<Button>().Where(b => b.IsVisible);
    }

    /// <summary>What Windows tells a window during a drag, without a drag. Returns the answer given to the other app.</summary>
    private static DragDropEffects Raise(IslandWindow window, RoutedEvent what, string? file, DragDropEffects allowed = DragDropEffects.Copy | DragDropEffects.Link | DragDropEffects.Move)
    {
        var data = file is null ? new DataObject(DataFormats.UnicodeText, "text") : new DataObject(DataFormats.FileDrop, new[] { file });
        ConstructorInfo create = typeof(DragEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Single();
        var args = (DragEventArgs)create.Invoke([data, DragDropKeyStates.LeftMouseButton, allowed, window, new Point(5, 5)]);
        args.RoutedEvent = what;
        window.RaiseEvent(args);
        Assert.True(args.Handled);
        return args.Effects;
    }

    private static void Until(Func<bool> done)
    {
        long until = Environment.TickCount64 + 5000;
        while (!done())
        {
            Assert.True(Environment.TickCount64 < until, "It never happened.");
            Wait(10);
        }
    }

    private static void Wait(int milliseconds)
    {
        Thread.Sleep(milliseconds);
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static byte[] Png(int width, int height)
    {
        var picture = BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null, new byte[width * height], width);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
