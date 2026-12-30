using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Desktop;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

[Collection("Windows")]
public class TimelineTests
{
    [Fact]
    public void Tasks_window_opens_the_timeline_of_a_row_and_sums_up() => Run(() =>
    {
        var clock = new ManualClock();
        using var hub = new TaskHub(clock, Dispatcher.CurrentDispatcher);
        Guid run = Guid.NewGuid();
        long sequence = 0;
        Go(TaskState.Running, 2);
        Go(TaskState.Waiting, 5);
        var window = new TaskWindow(hub) { ShowActivated = false, ShowInTaskbar = false, Left = -9000, Top = -9000, Width = 480, Height = 400 };
        hub.Changed += _ => window.Refresh(PrivacyReason.None);
        window.Refresh(PrivacyReason.None);
        window.Show();
        TaskRow row = window.Tasks.List.Items.Cast<TaskRow>().Single();
        Assert.Equal("Unread · Unassigned · 7 min, 5 min waiting", row.Note);
        Assert.Equal((Visibility.Visible, Visibility.Collapsed), (row.TimelineVisibility, row.StepsVisibility));
        Assert.False(window.Totals.IsVisible); // Nothing ended yet.

        Button toggle = Find(window.Tasks).OfType<Button>().Single(b => Equals(b.Tag, "Timeline"));
        Click(toggle);
        Assert.Equal([("Worked", "2 min"), ("Needs your answer", "5 min")], row.Steps.Select(s => (s.Text, s.Length)));
        Go(TaskState.Running, 3);
        Go(TaskState.Finished, 0);
        Assert.Equal(
            [("Worked", "2 min"), ("Waited for you", "5 min"), ("Worked", "3 min"), ("Done", "")],
            row.Steps.Select(s => (s.Text, s.Length)));
        window.UpdateLayout();
        Assert.Equal(4, row.Spans.Count);
        Assert.EndsWith(": 1 ended · 5 min working · 5 min waiting for you", window.Totals.Text);
        Assert.True(window.Totals.IsVisible);
        Click(toggle);
        Assert.Empty(row.Steps);

        window.Refresh(PrivacyReason.CountsOnly);
        Assert.Equal((0, string.Empty), (window.Tasks.RowCount, window.Totals.Text));
        window.Close();

        void Go(TaskState state, int minutes)
        {
            Assert.Equal(ReduceResult.Accepted, hub.Report(new TaskReport(
                Guid.NewGuid(), run, ++sequence, TaskSource.ClaudeCode, "web", TaskActivity.AgentTurn, state, hub.Now)));
            clock.Now += TimeSpan.FromMinutes(minutes);
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

    });

    [Fact]
    public void Card_opens_the_timeline_on_a_narrow_display() => Run(() =>
    {
        using var desk = new Desk(296, styled: true, IslandShape.Attached);
        CardPageTests.Report(desk.Tasks, "web", TaskState.Waiting);
        desk.Expand(true);
        TaskRow row = desk.Open.Tasks.List.Items.Cast<TaskRow>().Single();
        Fits(desk.Details);
        Click(Find(desk.Open.Tasks).OfType<Button>().Single(b => Equals(b.Tag, "Timeline")));
        Assert.NotEmpty(row.Steps);
        Settle(desk);
        Fits(desk.Details);
    });

    [Fact]
    public void Bar_fills_its_width_and_keeps_short_parts_in_sight()
    {
        TaskSpan[] spans =
        [
            new(TaskState.Running, default, TimeSpan.FromMinutes(60)), new(TaskState.Waiting, default, TimeSpan.FromSeconds(1)),
            new(TaskState.Running, default, TimeSpan.Zero), new(TaskState.Finished, default, null),
        ];
        IReadOnlyList<(TaskState State, double Left, double Width)> parts = TimelineBar.Lay(spans, 200);
        Assert.Equal(3, parts.Count);
        Assert.All(parts, p => Assert.True(p.Width >= 3));
        Assert.All(parts.Zip(parts.Skip(1)), p => Assert.Equal(p.First.Left + p.First.Width + 2, p.Second.Left, 0.001));
        Assert.Equal(200, parts[^1].Left + parts[^1].Width, 0.001);
        Assert.Empty(TimelineBar.Lay(spans, 5));
        Assert.Empty(TimelineBar.Lay([], 200));
        Assert.Equal(200, Assert.Single(TimelineBar.Lay([spans[2]], 200)).Width, 0.001);
    }
}
