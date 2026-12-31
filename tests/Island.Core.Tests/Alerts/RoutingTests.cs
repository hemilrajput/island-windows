using Island.Core.Alerts;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Core.Tests.Displays;
using Island.Core.Time;

namespace Island.Core.Tests.Alerts;

/// <summary>R01-R16 from TEST_PLAN.md section 2, driven through the reducer and coordinator.</summary>
public class RoutingTests
{
    private static readonly SurfaceId A = FakeDisplayFeed.Laptop.Id, B = FakeDisplayFeed.Left.Id, C = FakeDisplayFeed.Portrait.Id;
    private readonly ManualClock _clock = new();
    private readonly TaskReducer _reducer;
    private readonly AlertCoordinator _alerts;
    private readonly List<RouteDecision> _presented = [];
    private readonly List<Guid> _events = [];
    private readonly List<SurfaceId> _withdrawn = [];
    private bool _confirm = true;
    private bool _due = true;
    private int _sounds;

    private RoutingSnapshot _screens = new(
        [Screen(FakeDisplayFeed.Laptop), Screen(FakeDisplayFeed.Left), Screen(FakeDisplayFeed.Portrait)],
        RoutingMode.SourceFirst, null, null, null, false);

    public RoutingTests()
    {
        _reducer = new TaskReducer(_clock);
        _alerts = new AlertCoordinator(_clock, () => _screens, a => a is TaskAlert t ? _reducer.Snapshot.IsCurrent(t.Transition) : _due);
        _alerts.Delivered += () => _sounds++;
        _alerts.Withdraw += _withdrawn.Add;
        _alerts.Present += (alert, route) =>
        {
            _presented.Add(route);
            _events.Add(alert.EventId);
            if (_confirm)
            {
                _alerts.Confirm(alert.EventId);
            }
        };
    }

    [Fact]
    public void R01_source_display_wins()
    {
        _screens = _screens with { Foreground = A, Pointer = C };
        Fail(B);
        Expect(B);
    }

    [Fact]
    public void R02_fullscreen_source_is_skipped()
    {
        _screens = _screens with { Foreground = A };
        Suppress(B);
        Fail(B);
        Expect(A);
    }

    [Fact]
    public void R03_pointer_is_used_without_source_or_foreground()
    {
        _screens = _screens with { Pointer = C };
        Fail(null);
        Expect(C);
    }

    [Fact]
    public void R04_primary_is_the_next_fallback()
    {
        Fail(new SurfaceId(Guid.NewGuid()));
        Expect(A);
    }

    [Fact]
    public void R05_foreground_first_swaps_the_order()
    {
        _screens = _screens with { Foreground = A, Mode = RoutingMode.ForegroundFirst };
        Fail(B);
        Expect(A);
    }

    [Fact]
    public void R06_primary_only_stays_silent_without_its_primary()
    {
        _screens = _screens with { Mode = RoutingMode.PrimaryOnly };
        Suppress(A);
        Fail(B);
        ExpectSilentUnread();
    }

    [Fact]
    public void R07_clone_group_is_generic_even_when_details_are_configured()
    {
        Replace(B, s => s with { Surface = s.Surface with { IsClone = true } });
        Fail(B);
        Expect(B, PrivacyLevel.Generic);
    }

    [Fact]
    public void R08_hidden_or_locked_never_bursts_later()
    {
        _screens = _screens with { Suppressed = true };
        Fail(B);
        ExpectSilentUnread();
        _screens = _screens with { Suppressed = false };
        _alerts.Advance();
        Assert.Empty(_presented);

        // Alerts already showing or queued are dropped as well.
        Fail(B);
        Fail(B);
        _alerts.Clear();
        _clock.Advance(TimeSpan.FromSeconds(1));
        _alerts.Advance();
        Assert.Single(_presented);
        Assert.Equal([B], _withdrawn);
    }

    [Fact]
    public void R09_target_lost_before_first_frame_retries_once()
    {
        _confirm = false;
        _screens = _screens with { Foreground = A };
        Fail(B);
        Suppress(B);
        _alerts.TargetLost(B);
        Assert.Equal([B, A], _presented.Select(p => p.Target));
        Assert.Single(_events.Distinct());
        _alerts.Confirm(_events[0]);
        _alerts.Confirm(_events[0]);
        Assert.Equal(1, _sounds);
    }

    [Fact]
    public void R09_second_loss_or_expired_event_is_not_retried()
    {
        _confirm = false;
        Fail(B);
        _alerts.TargetLost(B);
        _alerts.TargetLost(_presented[1].Target);
        Assert.Equal(2, _presented.Count);

        Fail(B);
        _clock.Advance(TimeSpan.FromSeconds(6));
        _alerts.TargetLost(B);
        Assert.Equal(3, _presented.Count);
        Assert.Equal(0, _sounds);
    }

    [Fact]
    public void R10_target_lost_after_first_frame_is_not_replayed()
    {
        Fail(B);
        Suppress(B);
        _alerts.TargetLost(B);
        Expect(B);
        Assert.Null(_alerts.NextDeadline);
    }

    [Fact]
    public void R11_duplicate_and_late_events_alert_once()
    {
        TaskReport failure = Report(TaskState.Failed) with { Sequence = 3 };
        Send(failure, B);
        Send(failure, B);
        Send(failure with { EventId = Guid.NewGuid(), Sequence = 2, State = TaskState.Running, ExitCode = null }, B);
        _alerts.Advance();
        Expect(B);
        Assert.Equal(1, _reducer.Snapshot.Status.Unread);
    }

    [Fact]
    public void R12_progress_is_quiet()
    {
        TaskReport start = Report(TaskState.Running);
        for (int i = 1; i <= 50; i++)
        {
            Send(start with { EventId = Guid.NewGuid(), Sequence = i, Progress = i }, B);
        }

        Assert.Empty(_presented);
        Assert.Equal(0, _sounds);
    }

    [Fact]
    public void R13_open_card_gets_an_inline_indicator()
    {
        _screens = _screens with { Expanded = B };
        Fail(B);
        Assert.True(Assert.Single(_presented).Inline);
    }

    [Fact]
    public void R14_disabled_source_falls_back_to_foreground()
    {
        _screens = _screens with { Foreground = C };
        Suppress(B);
        Fail(B);
        Expect(C);
    }

    [Fact]
    public void R15_leftmost_wins_without_primary_or_context()
    {
        Replace(A, s => s with { Surface = s.Surface with { Primary = false } });
        Fail(null);
        Expect(B);
    }

    [Fact]
    public void R16_old_event_updates_the_inbox_only()
    {
        Send(Report(TaskState.Failed) with { OccurredAt = _clock.GetUtcNow().AddSeconds(-20) }, B);
        ExpectSilentUnread();
    }

    [Fact]
    public void Queued_wait_is_replaced_by_the_final_result()
    {
        Fail(A);
        TaskReport run = Next(Report(TaskState.Waiting), 1, TaskState.Waiting);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Send(run with { OccurredAt = _clock.GetUtcNow() }, B);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Send(Next(run, 2, TaskState.Running), B);
        _clock.Advance(TimeSpan.FromSeconds(1));
        TaskReport result = Next(run, 3, TaskState.Failed);
        Send(result, B);
        _clock.Advance(TimeSpan.FromSeconds(1));
        _alerts.Advance();
        Assert.Equal(result.EventId, _events[^1]);
        Assert.Equal(2, _presented.Count);
        Assert.Equal(2, _sounds);
    }

    [Fact]
    public void Visible_wait_is_withdrawn_when_answered_and_a_second_wait_alerts_again()
    {
        TaskReport run = Report(TaskState.Waiting);
        Send(run, B);
        Send(Next(run, 2, TaskState.Running), B);
        Assert.Equal([B], _withdrawn);
        Assert.Null(_alerts.NextDeadline);
        TaskReport second = Next(run, 3, TaskState.Waiting);
        Send(second, B);
        Assert.Equal([run.EventId, second.EventId], _events);
        Assert.Equal(2, _sounds);
    }

    [Fact]
    public void Queued_first_wait_never_stands_in_for_the_second()
    {
        Fail(A);
        TaskReport run = Report(TaskState.Waiting);
        Send(run, B);
        Send(Next(run, 2, TaskState.Running), B);
        TaskReport second = Next(run, 3, TaskState.Waiting);
        Send(second, B);
        _clock.Advance(AlertCoordinator.BannerDuration);
        _alerts.Advance();
        _clock.Advance(AlertCoordinator.BannerDuration);
        _alerts.Advance();
        Assert.Equal(2, _events.Count);
        Assert.Equal(second.EventId, _events[1]);
    }

    [Fact]
    public void Obsolete_wait_is_not_retried_on_another_display()
    {
        _confirm = false;
        TaskReport run = Report(TaskState.Waiting);
        Send(run, B);
        _reducer.Apply(Next(run, 2, TaskState.Running), out _); // The owner has not reacted yet.
        _alerts.TargetLost(B);
        Assert.Single(_presented);
        Assert.Equal(0, _sounds);
    }

    [Fact]
    public void Time_before_receipt_counts_towards_freshness()
    {
        Fail(A);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Send(Report(TaskState.Failed) with { OccurredAt = _clock.GetUtcNow().AddSeconds(-4) }, B);
        _clock.Advance(TimeSpan.FromSeconds(2));
        _alerts.Advance();
        Assert.Single(_presented);
        Assert.Equal(2, _reducer.Snapshot.Status.Unread);
    }

    [Fact]
    public void Burst_shows_one_at_a_time_and_expires_the_rest()
    {
        for (int i = 0; i < 20; i++)
        {
            Fail(B);
        }

        Assert.Single(_presented);
        Assert.Equal(20, _reducer.Snapshot.Status.Unread);
        _clock.Advance(AlertCoordinator.BannerDuration);
        Assert.Equal(TimeSpan.Zero, _alerts.NextDeadline);
        _alerts.Advance();
        Assert.Equal(2, _presented.Count);
        _clock.Advance(AlertCoordinator.BannerDuration);
        _alerts.Advance(); // The two still queued have now waited longer than five seconds.
        Assert.Equal(2, _presented.Count);
        Assert.Equal(2, _sounds);
        Assert.Null(_alerts.NextDeadline);
    }

    [Fact]
    public void Reminders_follow_the_same_rules_as_tasks()
    {
        var reminder = new DueAlert(Reminder.Create("private words", _clock.GetUtcNow().DateTime, ReminderRepeat.None, _clock.GetUtcNow()), _clock.GetUtcNow());
        Assert.Equal("private words", reminder.Text(PrivacyLevel.Details));
        Assert.Equal("Reminder", reminder.Text(PrivacyLevel.Generic));
        _screens = _screens with { Pointer = C };
        Fail(B);
        _alerts.Submit(reminder);
        Assert.Single(_presented); // Waits for the task's banner.
        _clock.Advance(AlertCoordinator.BannerDuration);
        _alerts.Advance();
        Assert.Equal([B, C], _presented.Select(p => p.Target)); // It has no source window.
        Assert.Equal(2, _sounds);

        _due = false; // Dismissed on the card.
        _alerts.Revalidate();
        Assert.Equal([B, C], _withdrawn);
        Assert.Null(_alerts.NextDeadline);
        _alerts.Submit(new DueAlert(null, _clock.GetUtcNow()));
        Assert.Equal(2, _presented.Count);

        _due = true;
        _screens = _screens with { Suppressed = true };
        _alerts.Submit(new DueAlert(null, _clock.GetUtcNow()));
        _screens = _screens with { Suppressed = false };
        _alerts.Advance();
        Assert.Equal(2, _presented.Count); // Locked: nothing bursts out later.
    }

    [Fact]
    public void Notifications_of_apps_wait_longer_and_let_tasks_go_first()
    {
        AppAlert[] apps = [.. Enumerable.Range(0, 5).Select(i => new AppAlert(AppNotice.Create($"app{i}", null, ["words"]), false, _clock.GetUtcNow()))];
        foreach (AppAlert app in apps)
        {
            _alerts.Submit(app);
        }

        Fail(B);
        Assert.Equal([apps[0].EventId], _events);
        _clock.Advance(apps[0].Duration);
        _alerts.Advance();
        Assert.Equal(2, _presented.Count);
        Assert.DoesNotContain(_events[1], apps.Select(a => a.EventId)); // The task, although it came last.
        for (int i = 0; i < 5; i++)
        {
            _clock.Advance(apps[0].Duration);
            _alerts.Advance();
        }

        Assert.Equal([apps[1].EventId, apps[2].EventId], _events.Skip(2)); // Three fit in the queue, and the task took a place.
    }

    [Fact]
    public void Notification_text_is_short_plain_and_kept_back_for_chosen_apps()
    {
        AppNotice notice = AppNotice.Create(" Team\tChat ", null, ["Anna\r\nB", "", "\u202Eabc\u200B", new string('x', 500), "4", "5"]);
        Assert.Equal(("Team Chat", 4), (notice.App, notice.Lines.Count));
        Assert.Equal(["Anna B", "abc", new string('x', 200) + "…", "4"], notice.Lines);
        Assert.Equal("Another app", AppNotice.Create(null, null, []).App);

        Assert.True(AppNotice.Create("slack", null, ["words"]).IsFrom(["Slack"]));
        Assert.True(AppNotice.Create("Chrome", null, ["Anna", "words", "app.slack.com"]).IsFrom(["Slack"]));
        Assert.False(AppNotice.Create("Chrome", null, ["Anna", "see app.slack.com please", "example.org"]).IsFrom(["Slack"]));
        Assert.False(AppNotice.Create("Mail", null, ["Slack"]).IsFrom(["Slack"]));

        var hidden = new AppAlert(AppNotice.Create("Slack", null, ["private words"]), true, _clock.GetUtcNow());
        Assert.Equal("Slack: New message", hidden.Text(PrivacyLevel.Details));
        Assert.Equal("New notification", hidden.Text(PrivacyLevel.Generic));
        Assert.Equal("Mail: a · b", new AppAlert(AppNotice.Create("Mail", null, ["a", "b"]), false, _clock.GetUtcNow()).Text(PrivacyLevel.Details));
    }

    /// <summary>I-16: random events, topology loss and time. No event may alert or sound twice.</summary>
    [Fact]
    public void Stress_never_repeats_an_alert()
    {
        var random = new Random(3);
        var original = _screens;
        for (int i = 0; i < 20_000; i++)
        {
            _confirm = random.Next(4) != 0;
            switch (random.Next(7))
            {
                case 0:
                    _screens = original;
                    break;
                case 1:
                    SurfaceId lost = new[] { A, B, C }[random.Next(3)];
                    Suppress(lost);
                    _alerts.TargetLost(lost);
                    break;
                case 2:
                    _alerts.Advance();
                    break;
                case 3 when random.Next(10) == 0:
                    _alerts.Clear();
                    break;
                default:
                    Fail(new[] { A, B, C }[random.Next(3)]);
                    break;
            }

            _clock.Advance(TimeSpan.FromMilliseconds(random.Next(3000)));
            if (_alerts.NextDeadline == TimeSpan.Zero)
            {
                _alerts.Advance();
            }
        }

        Assert.All(_events.GroupBy(e => e), g => Assert.InRange(g.Count(), 1, 2)); // Two only for one retry.
        Assert.InRange(_sounds, 100, _events.Distinct().Count());
    }

    private void Expect(SurfaceId target, PrivacyLevel privacy = PrivacyLevel.Details)
    {
        Assert.Equal(new RouteDecision(target, privacy, false), Assert.Single(_presented));
        Assert.Equal(1, _sounds);
    }

    private void ExpectSilentUnread()
    {
        Assert.Empty(_presented);
        Assert.Equal(0, _sounds);
        Assert.Equal(1, _reducer.Snapshot.Status.Unread);
    }

    private void Fail(SurfaceId? source) => Send(Report(TaskState.Failed), source);

    private void Send(TaskReport report, SurfaceId? source)
    {
        if (_reducer.Apply(report, out TaskTransition? transition) == ReduceResult.Accepted)
        {
            _alerts.Revalidate();
            _alerts.Submit(new TaskAlert(transition!), () => source);
        }
    }

    private TaskReport Report(TaskState state) => new(
        Guid.NewGuid(), Guid.NewGuid(), 1, TaskSource.Synthetic, "web", TaskActivity.Build, state,
        _clock.GetUtcNow(), state == TaskState.Failed ? 1 : null);

    private TaskReport Next(TaskReport run, long sequence, TaskState state) => run with
    {
        EventId = Guid.NewGuid(), Sequence = sequence, State = state, OccurredAt = _clock.GetUtcNow(),
        ExitCode = state == TaskState.Failed ? 1 : null,
    };

    private void Suppress(SurfaceId id) => Replace(id, s => s with { Eligible = false });

    private void Replace(SurfaceId id, Func<RoutingScreen, RoutingScreen> edit) =>
        _screens = _screens with { Screens = [.. _screens.Screens.Select(s => s.Surface.Id == id ? edit(s) : s)] };

    private static RoutingScreen Screen(Surface surface) => new(surface, true, PrivacyLevel.Details);
}
