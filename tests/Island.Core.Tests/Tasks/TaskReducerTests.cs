using Island.Core.Presentation;
using Island.Core.Tasks;

namespace Island.Core.Tests.Tasks;

public class TaskReducerTests
{
    private readonly ManualClock _clock = new();
    private readonly TaskReducer _reducer;

    public TaskReducerTests() => _reducer = new TaskReducer(_clock);

    [Fact]
    public void Tasks_are_grouped_by_what_someone_should_do()
    {
        static TaskItem Item(string name, TaskState state, bool unread = false, bool stale = false) =>
            new(new(TaskSource.Synthetic, Guid.NewGuid()), name, TaskActivity.Build, state, null, unread, stale, default);

        TaskItem[] items =
        [
            Item("asks", TaskState.Waiting), Item("runs", TaskState.Running), Item("quiet", TaskState.Waiting, stale: true),
            Item("passed", TaskState.Succeeded, unread: true), Item("broke", TaskState.Failed, unread: true),
            Item("seen", TaskState.Failed), Item("stopped", TaskState.Cancelled),
        ];
        Assert.Equal(
            ["asks", "broke", "runs", "quiet", "passed", "seen", "stopped"],
            TaskGroups.Arrange(items).Select(i => i.Project));
        Assert.Equal(2, items.Count(i => TaskGroups.Of(i) == TaskGroup.NeedsReview));
        Assert.Equal(1, items.Count(i => TaskGroups.Of(i) == TaskGroup.Running));
        var snapshot = new TaskSnapshot(1, items);
        Assert.Equal((1, 2, 2), (snapshot.Status.Active, snapshot.ReviewCount, snapshot.Status.Unread));
        TaskSnapshot updated = new(2, [items[0] with { Unread = true }, items[4] with { Unread = false }, items[2]]);
        Assert.Equal((0, 1, 1), (updated.Status.Active, updated.ReviewCount, updated.Status.Unread));
    }

    [Fact]
    public void Two_unread_successes_do_not_ask_for_review()
    {
        TaskItem Task(TaskState state, bool unread) =>
            new(new(TaskSource.Synthetic, Guid.NewGuid()), "sample", TaskActivity.Build, state, null, unread, false, default);
        var snapshot = new TaskSnapshot(1,
            [Task(TaskState.Running, false), Task(TaskState.Succeeded, true), Task(TaskState.Succeeded, true)]);
        Assert.Equal((1, 0, 2), (snapshot.Status.Active, snapshot.ReviewCount, snapshot.Status.Unread));
    }

    [Fact]
    public void Next_stale_deadline_follows_only_silent_active_runs()
    {
        var run = new TaskReport(
            Guid.NewGuid(), Guid.NewGuid(), 1, TaskSource.Synthetic, "web", TaskActivity.Build, TaskState.Running, _clock.GetUtcNow());
        Assert.Null(_reducer.NextStale);
        _reducer.Apply(run, out _);
        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(TimeSpan.FromMinutes(10), _reducer.NextStale);
        _clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal(TimeSpan.Zero, _reducer.NextStale);
        Assert.True(_reducer.MarkStale());
        Assert.Null(_reducer.NextStale);

        // A late update revives the run and its deadline. A result ends both.
        _reducer.Apply(run with { EventId = Guid.NewGuid(), Sequence = 2, OccurredAt = _clock.GetUtcNow() }, out _);
        Assert.Equal(TaskReducer.StaleAfter, _reducer.NextStale);
        _reducer.Apply(
            run with { EventId = Guid.NewGuid(), Sequence = 3, State = TaskState.Succeeded, ExitCode = 0, OccurredAt = _clock.GetUtcNow() }, out _);
        Assert.Null(_reducer.NextStale);
    }

    [Fact]
    public void Build_runs_then_fails_once()
    {
        TaskReport start = Report(TaskState.Running, 1);
        Assert.Equal(ReduceResult.Accepted, _reducer.Apply(start, out TaskTransition? running));
        Assert.False(running!.Alerts);
        TaskReport failed = Next(start, TaskState.Failed, 2);
        Assert.Equal(ReduceResult.Accepted, _reducer.Apply(failed, out TaskTransition? transition));
        Assert.True(transition!.Alerts);
        Assert.Equal(ReduceResult.Duplicate, _reducer.Apply(failed, out _));
        Assert.Equal(ReduceResult.Ignored, Apply(Next(start, TaskState.Succeeded, 3)));

        TaskItem item = Assert.Single(_reducer.Snapshot.Items);
        Assert.Equal(TaskState.Failed, item.State);
        Assert.Equal(new IslandStatus(0, 0, 1), _reducer.Snapshot.Status);
    }

    [Fact]
    public void Old_or_conflicting_updates_never_rewind()
    {
        TaskReport start = Report(TaskState.Running, 5);
        Apply(start);
        long version = _reducer.Snapshot.Version;
        Assert.Equal(ReduceResult.Ignored, Apply(Next(start, TaskState.Failed, 5)));
        Assert.Equal(ReduceResult.Ignored, Apply(Next(start, TaskState.Failed, 4)));
        Assert.Equal(ReduceResult.Ignored, Apply(Next(start, TaskState.Failed, 6) with { Project = "other" }));
        Assert.Equal(ReduceResult.Ignored, Apply(Next(start, TaskState.Running, 6) with { Activity = TaskActivity.Test }));
        Assert.Equal(version, _reducer.Snapshot.Version);
    }

    [Fact]
    public void Waiting_alerts_once_until_the_run_leaves_waiting()
    {
        TaskReport start = Report(TaskState.Waiting, 1);
        Assert.True(Alerts(start));
        Assert.False(Alerts(Next(start, TaskState.Waiting, 2)));
        Assert.False(Alerts(Next(start, TaskState.Running, 3)));
        Assert.True(Alerts(Next(start, TaskState.Waiting, 4)));
        Assert.False(Alerts(Next(start, TaskState.Cancelled, 5)));
    }

    [Fact]
    public void Silent_run_becomes_stale_and_can_resume()
    {
        TaskReport start = Report(TaskState.Running, 1);
        Apply(start);
        _clock.Advance(TaskReducer.StaleAfter - TimeSpan.FromSeconds(1));
        Assert.False(_reducer.MarkStale());
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(_reducer.MarkStale());
        Assert.True(_reducer.Snapshot.Items[0].Stale);
        Assert.Equal(IslandStatus.Empty, _reducer.Snapshot.Status);
        Assert.Equal(ReduceResult.Accepted, Apply(Next(start, TaskState.Succeeded, 2)));
        Assert.Equal(TaskState.Succeeded, Assert.Single(_reducer.Snapshot.Items).State);
    }

    [Fact]
    public void Read_and_dismiss_edit_only_the_inbox()
    {
        TaskReport live = Report(TaskState.Running, 1), done = Report(TaskState.Succeeded, 1);
        Apply(live);
        Apply(done);
        Assert.True(_reducer.MarkRead(done.Key));
        Assert.False(_reducer.Dismiss(live.Key));
        Assert.True(_reducer.Dismiss(done.Key));
        Assert.Equal(live.Key, Assert.Single(_reducer.Snapshot.Items).Key);
        Assert.Equal(ReduceResult.Ignored, Apply(Next(done, TaskState.Failed, 2)));
    }

    [Fact]
    public void Limits_report_busy_and_recover()
    {
        TaskReport[] active = [.. Enumerable.Range(0, TaskReducer.MaximumActive).Select(_ => Report(TaskState.Running, 1))];
        Assert.All(active, r => Assert.Equal(ReduceResult.Accepted, Apply(r)));
        Assert.Equal(ReduceResult.Busy, Apply(Report(TaskState.Running, 1)));

        int accepted = 0;
        while (Apply(Report(TaskState.Succeeded, 1)) == ReduceResult.Accepted)
        {
            accepted++;
        }

        Assert.Equal(TaskReducer.MaximumRuns - TaskReducer.MaximumActive, accepted);
        Assert.All(active, r => Assert.Equal(ReduceResult.Accepted, Apply(Next(r, TaskState.Failed, 2))));
        Assert.Equal(TaskReducer.MaximumOutcomes, _reducer.Snapshot.Items.Count);
        _clock.Advance(TaskReducer.Retention);
        Assert.Equal(ReduceResult.Accepted, Apply(Report(TaskState.Running, 1)));
    }

    [Fact]
    public void Abandoned_stale_run_gives_way_to_new_work()
    {
        for (int i = 0; i < TaskReducer.MaximumActive; i++)
        {
            Apply(Report(TaskState.Running, 1));
        }

        _clock.Advance(TaskReducer.StaleAfter);
        _reducer.MarkStale();
        Assert.Equal(ReduceResult.Accepted, Apply(Report(TaskState.Running, 1)));
        Assert.Equal(TaskReducer.MaximumActive, _reducer.Snapshot.Items.Count);
    }

    [Fact]
    public void Order_is_waiting_then_active_then_recent()
    {
        TaskReport done = Report(TaskState.Succeeded, 1), running = Report(TaskState.Running, 1), waiting = Report(TaskState.Waiting, 1);
        Apply(done);
        Apply(waiting);
        Apply(running);
        Assert.Equal([waiting.Key, running.Key, done.Key], _reducer.Snapshot.Items.Select(i => i.Key));
    }

    [Fact]
    public void Reports_are_validated()
    {
        TaskReport build = Report(TaskState.Running, 1);
        TaskReport agent = build with { Activity = TaskActivity.AgentTurn };
        DateTimeOffset now = _clock.GetUtcNow();
        Assert.True((build with { Progress = 100 }).IsValid(now));
        Assert.True((agent with { State = TaskState.Finished }).IsValid(now));
        Assert.True((agent with { State = TaskState.Failed }).IsValid(now));
        TaskReport[] invalid =
        [
            build with { EventId = Guid.Empty }, build with { Sequence = 0 },
            build with { Project = "" }, build with { Project = "a/b" }, build with { Project = "web\n" },
            build with { Project = new string('a', 33) }, build with { Progress = 101 }, build with { ExitCode = 0 },
            build with { State = TaskState.Succeeded }, build with { State = TaskState.Succeeded, ExitCode = 1 },
            build with { State = TaskState.Failed, ExitCode = 0 }, build with { State = TaskState.Finished },
            agent with { State = TaskState.Succeeded, ExitCode = 0 }, agent with { Progress = 5 },
            agent with { Source = TaskSource.BuildCli }, build with { Source = TaskSource.Codex },
            build with { OccurredAt = now.AddSeconds(31) }, build with { OccurredAt = now.AddSeconds(-301) },
        ];
        Assert.All(invalid, r => Assert.Equal(ReduceResult.Invalid, Apply(r)));
        Assert.Empty(_reducer.Snapshot.Items);
    }

    [Fact]
    public void Generic_text_never_contains_the_project_or_tool()
    {
        foreach (TaskState state in Enum.GetValues<TaskState>())
        {
            foreach (TaskActivity activity in Enum.GetValues<TaskActivity>())
            {
                var item = new TaskItem(new(TaskSource.Codex, Guid.NewGuid()), "secret", activity, state, 5, true, false, default);
                Assert.DoesNotContain("secret", TaskText.Generic(item));
                Assert.DoesNotContain("Codex", TaskText.Generic(item));
                Assert.StartsWith("Codex · ", TaskText.Detailed(item)); // A coding tool goes by its own name.
            }
        }
    }

    private bool Alerts(TaskReport report)
    {
        Assert.Equal(ReduceResult.Accepted, _reducer.Apply(report, out TaskTransition? transition));
        return transition!.Alerts;
    }

    private ReduceResult Apply(TaskReport report) => _reducer.Apply(report, out _);

    private TaskReport Report(TaskState state, long sequence) => new(
        Guid.NewGuid(), Guid.NewGuid(), sequence, TaskSource.Synthetic, "web", TaskActivity.Build, state,
        _clock.GetUtcNow(), Exit(state));

    private TaskReport Next(TaskReport run, TaskState state, long sequence) => run with
    {
        EventId = Guid.NewGuid(), Sequence = sequence, State = state, ExitCode = Exit(state), OccurredAt = _clock.GetUtcNow(),
    };

    private static int? Exit(TaskState state) => state switch
    {
        TaskState.Succeeded => 0,
        TaskState.Failed => 1,
        _ => null,
    };

    [Theory]
    [InlineData(TaskSource.ClaudeCode, TaskState.Waiting, TaskWording.States, "Needs your answer", "It waits until you reply")]
    [InlineData(TaskSource.ClaudeCode, TaskState.Finished, TaskWording.Names, "Done", "The answer is ready")]
    [InlineData(TaskSource.ClaudeCode, TaskState.Failed, TaskWording.States, "Stopped with an error", "")]
    [InlineData(TaskSource.BuildCli, TaskState.Failed, TaskWording.Names, "Build failed", "secret")]
    [InlineData(TaskSource.BuildCli, TaskState.Failed, TaskWording.States, "Build failed", "")]
    [InlineData(TaskSource.ClaudeCode, TaskState.Waiting, TaskWording.Neutral, "Task needs attention", "")]
    public void Notice_says_the_news_and_one_thing_more(TaskSource source, TaskState state, TaskWording wording, string title, string note)
    {
        DateTimeOffset now = DateTimeOffset.UnixEpoch;
        var task = new TaskItem(
            new TaskKey(source, Guid.NewGuid()), "secret", source == TaskSource.BuildCli ? TaskActivity.Build : TaskActivity.AgentTurn, state, null, true, false, now);
        Assert.Equal((title, note), TaskText.Notice(task, wording));
        string text = TaskText.Detailed(task, wording);
        Assert.Equal(source == TaskSource.BuildCli && wording == TaskWording.Names, text.Contains("secret", StringComparison.Ordinal));
        Assert.Equal(wording != TaskWording.Neutral && source == TaskSource.ClaudeCode, text.StartsWith("Claude Code · ", StringComparison.Ordinal));
    }
}
