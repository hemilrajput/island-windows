using Island.Core.Tasks;

namespace Island.Core.Tests.Tasks;

public class TaskTimelineTests
{
    private readonly ManualClock _clock = new();
    private readonly TaskReducer _reducer;
    private readonly Guid _run = Guid.NewGuid();
    private long _sequence;

    public TaskTimelineTests() => _reducer = new TaskReducer(_clock);

    private TaskItem Item => _reducer.Snapshot.Items.Single();

    [Fact]
    public void Working_and_waiting_are_told_apart()
    {
        Go(TaskState.Running, 2);
        Go(TaskState.Waiting, 5);
        Go(TaskState.Running, 3);
        Assert.Equal("10 min, 5 min waiting", TaskTimeline.Spent(Item, _clock.GetUtcNow()));
        Go(TaskState.Finished, 60);
        Assert.Equal("10 min, 5 min waiting", TaskTimeline.Spent(Item, _clock.GetUtcNow())); // It ended an hour ago.
        Assert.Equal(
            [(TaskState.Running, 2), (TaskState.Waiting, 5), (TaskState.Running, 3), (TaskState.Finished, null)],
            TaskTimeline.Spans(Item, _clock.GetUtcNow()).Select(s => (s.State, (int?)s.Length?.TotalMinutes)));
        TaskTotals totals = _reducer.Snapshot.Totals!;
        Assert.Equal((1, 5, 5), (totals.Ended, totals.Worked.TotalMinutes, totals.Waited.TotalMinutes));
    }

    [Fact]
    public void Repeated_states_are_one_step_and_totals_wait_for_an_end()
    {
        Go(TaskState.Running, 1);
        IReadOnlyList<TaskStep> steps = Item.Steps;
        Go(TaskState.Running, 1);
        Assert.Same(steps, Item.Steps);
        Assert.Null(_reducer.Snapshot.Totals);
        Assert.Equal("2 min", TaskTimeline.Spent(Item, _clock.GetUtcNow()));
        Go(TaskState.Failed, 0);
        Assert.True(_reducer.Dismiss(Item.Key));
        Assert.Equal(1, _reducer.Snapshot.Totals!.Ended); // Still true after the row is gone.
    }

    [Fact]
    public void Short_ones_say_seconds_only_when_they_are_over()
    {
        Go(TaskState.Running, 0.5);
        Assert.Equal(string.Empty, TaskTimeline.Spent(Item, _clock.GetUtcNow()));
        Go(TaskState.Cancelled, 0);
        Assert.Equal("30 s", TaskTimeline.Spent(Item, _clock.GetUtcNow()));
    }

    [Fact]
    public void Clock_set_back_counts_as_no_time()
    {
        Go(TaskState.Running, 1);
        Assert.Equal(TimeSpan.Zero, TaskTimeline.Time(Item, TaskState.Running, _clock.GetUtcNow().AddHours(-3)));
        Assert.Equal(string.Empty, TaskTimeline.Spent(Item with { Steps = [] }, _clock.GetUtcNow()));
    }

    [Fact]
    public void Endless_changes_have_a_limit_and_the_end_is_kept()
    {
        IReadOnlyList<TaskStep> steps = [];
        for (int i = 0; i < 2 * TaskTimeline.Maximum; i++)
        {
            steps = TaskTimeline.Append(steps, i % 2 == 0 ? TaskState.Running : TaskState.Waiting, _clock.GetUtcNow());
        }

        Assert.Equal(TaskTimeline.Maximum, steps.Count);
        Assert.Equal(TaskState.Finished, TaskTimeline.Append(steps, TaskState.Finished, _clock.GetUtcNow())[^1].State);
    }

    [Theory]
    [InlineData(59, "59 s")]
    [InlineData(60, "1 min")]
    [InlineData(3_599, "59 min")]
    [InlineData(7_200, "2 h")]
    [InlineData(100_000, "27 h 46 min")]
    public void Lengths_are_short(int seconds, string expected) => Assert.Equal(expected, TaskTimeline.Length(TimeSpan.FromSeconds(seconds)));

    private void Go(TaskState state, double minutes)
    {
        var report = new TaskReport(
            Guid.NewGuid(), _run, ++_sequence, TaskSource.ClaudeCode, "web", TaskActivity.AgentTurn, state, _clock.GetUtcNow());
        Assert.Equal(ReduceResult.Accepted, _reducer.Apply(report, out _));
        _clock.Advance(TimeSpan.FromMinutes(minutes));
    }
}
