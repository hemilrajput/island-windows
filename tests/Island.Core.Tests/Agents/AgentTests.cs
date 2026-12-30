using System.Text;
using System.Text.Json.Nodes;
using Island.Core.Agents;
using Island.Core.Tasks;

namespace Island.Core.Tests.Agents;

public class AgentTests
{
    private const TaskSource Claude = TaskSource.ClaudeCode;
    private readonly ManualClock _clock = new();
    private readonly TaskReducer _reducer;
    private readonly AgentCorrelator _agents;
    private int _alerts;

    public AgentTests()
    {
        _reducer = new TaskReducer(_clock);
        _agents = new AgentCorrelator(_clock);
    }

    private TaskState[] States => [.. _reducer.Snapshot.Items.Select(i => i.State)];

    [Fact]
    public void Full_turn_waits_resumes_and_finishes_as_one_task()
    {
        Send(AgentEvent.Started, AgentEvent.Resumed, AgentEvent.Waiting, AgentEvent.Waiting, AgentEvent.Resumed, AgentEvent.Finished);
        Assert.Equal([TaskState.Finished], States);
        Assert.Equal(2, _alerts); // Waiting once and finished once.
        Assert.Equal("Claude-Code · Response ready", TaskText.Detailed(_reducer.Snapshot.Items[0]));
    }

    [Fact]
    public void Late_and_repeated_signals_do_not_reopen_a_turn()
    {
        Send(AgentEvent.Finished, AgentEvent.Started, AgentEvent.Waiting, AgentEvent.Finished);
        Assert.Equal([TaskState.Finished], States);
        Assert.Equal(1, _alerts);
    }

    [Fact]
    public void Identified_turns_overlap_safely()
    {
        Send(AgentEvent.Started, "s", "1");
        Send(AgentEvent.Started, "s", "2");
        Send(AgentEvent.Finished, "s", "2");
        Assert.Equal([TaskState.Running, TaskState.Finished], States);
        Send(AgentEvent.Failed, "s", "1");
        Assert.Equal([TaskState.Failed, TaskState.Finished], States);
    }

    [Fact]
    public void Unidentified_overlap_is_uncertain_and_claims_no_completion()
    {
        Send(AgentEvent.Started, "s", null);
        Send(AgentEvent.Started, "s", null);
        Assert.True(Assert.Single(_reducer.Snapshot.Items).Stale);
        Send(AgentEvent.Waiting, "s", null);
        Send(AgentEvent.Finished, "s", null);
        Assert.Equal(0, _alerts);
        Assert.True(Assert.Single(_reducer.Snapshot.Items).Stale);

        Send(AgentEvent.Started, "s", null);
        Send(AgentEvent.Finished, "s", null);
        Assert.Equal(1, _alerts);
    }

    [Fact]
    public void Unidentified_completion_without_a_start_is_not_guessed()
    {
        Send(AgentEvent.Finished, "s", null);
        Assert.Empty(States);
    }

    [Fact]
    public void Interrupt_and_session_end_cancel_quietly()
    {
        Send(AgentEvent.Started, "s", "1");
        Send(AgentEvent.Cancelled, "s", "1");
        Send(AgentEvent.Started, "s", "2");
        Send(AgentEvent.SessionEnded, "s", null);
        Send(AgentEvent.SessionEnded, "s", null);
        Assert.Equal([TaskState.Cancelled, TaskState.Cancelled], States);
        Assert.Equal(0, _alerts);
    }

    [Fact]
    public void Sessions_and_providers_are_separate_and_bounded()
    {
        for (int i = 0; i < 500; i++)
        {
            Send(AgentEvent.Started, $"s{i}", "same");
        }

        Assert.Equal(TaskReducer.MaximumActive, States.Length);
        Apply(new AgentSignal(TaskSource.Codex, AgentProtocol.Key("s499"), AgentProtocol.Key("same"), AgentEvent.Finished));
        Assert.Equal(TaskReducer.MaximumActive, States.Count(s => s == TaskState.Running));
    }

    [Fact]
    public void Late_stop_cannot_reopen_a_turn_cancelled_by_session_end()
    {
        Send(AgentEvent.Started, "s", "t");
        Send(AgentEvent.Started, "s", "u");
        Send(AgentEvent.SessionEnded, "s", null);
        Send(AgentEvent.Finished, "s", "t");
        Send(AgentEvent.Finished, "s", "u");
        Assert.Equal([TaskState.Cancelled, TaskState.Cancelled], States);
        Assert.Equal(0, _alerts);
        Assert.Equal(0, _reducer.Snapshot.Status.Unread);
    }

    [Fact]
    public void Keyed_replay_after_unkeyed_stop_alerts_once()
    {
        Send(AgentEvent.Started, "s", "t");
        Send(AgentEvent.Finished, "s", null);
        Send(AgentEvent.Finished, "s", "t");
        Assert.Equal([TaskState.Finished], States);
        Assert.Equal(1, _alerts);
        Assert.Equal(1, _reducer.Snapshot.Status.Unread);
    }

    [Fact]
    public void Turn_that_gains_its_key_later_stays_one_task()
    {
        Send(AgentEvent.Started, "s", null);
        Send(AgentEvent.Waiting, "s", "t");
        Send(AgentEvent.Finished, "s", "t");
        Send(AgentEvent.Finished, "s", null);
        Assert.Equal([TaskState.Finished], States);
        Assert.Equal(2, _alerts); // Waiting, then finished.
    }

    [Fact]
    public void Same_turn_key_in_another_session_is_unaffected()
    {
        Send(AgentEvent.Started, "a", "t");
        Send(AgentEvent.Started, "b", "t");
        Send(AgentEvent.Finished, "a", "t");
        Assert.Equal([TaskState.Running, TaskState.Finished], States);
        Assert.Equal(1, _alerts);
    }

    [Fact]
    public void Turn_of_a_forgotten_session_becomes_uncertain_and_is_not_duplicated()
    {
        Send(AgentEvent.Started, "first", "t");
        for (int i = 0; i < AgentCorrelator.MaximumSessions; i++)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(1));
            Send(AgentEvent.Started, $"s{i}", "t");
        }

        int rows = States.Length;
        Send(AgentEvent.Finished, "first", "t");
        Assert.Equal(rows, States.Length);
        Assert.Equal(0, _alerts);
    }

    [Theory]
    [InlineData(Claude, "\"hook_event_name\":\"UserPromptSubmit\"", AgentEvent.Started)]
    [InlineData(Claude, "\"hook_event_name\":\"Notification\",\"notification_type\":\"permission_prompt\"", AgentEvent.Waiting)]
    [InlineData(Claude, "\"hook_event_name\":\"Notification\",\"notification_type\":\"permission_prompt\",\"agent_id\":\"a\"", AgentEvent.Waiting)]
    [InlineData(Claude, "\"hook_event_name\":\"Notification\",\"notification_type\":\"idle_prompt\"", null)]
    [InlineData(Claude, "\"hook_event_name\":\"PostToolUse\",\"tool_response\":{\"a\":[1]}", AgentEvent.Resumed)]
    [InlineData(Claude, "\"hook_event_name\":\"PostToolUse\",\"agent_id\":\"a\"", null)]
    [InlineData(Claude, "\"hook_event_name\":\"Stop\"", AgentEvent.Finished)]
    [InlineData(Claude, "\"hook_event_name\":\"SubagentStop\",\"agent_id\":\"a\"", null)]
    [InlineData(Claude, "\"hook_event_name\":\"StopFailure\"", AgentEvent.Failed)]
    [InlineData(Claude, "\"hook_event_name\":\"Interrupt\"", AgentEvent.Cancelled)]
    [InlineData(Claude, "\"hook_event_name\":\"PreToolUse\"", null)]
    [InlineData(TaskSource.Codex, "\"hook_event_name\":\"PermissionRequest\"", AgentEvent.Waiting)]
    [InlineData(TaskSource.Codex, "\"hook_event_name\":\"Stop\"", AgentEvent.Finished)]
    public void Hook_input_keeps_only_the_contract(TaskSource provider, string fields, AgentEvent? expected)
    {
        string json = $$"""
            {"session_id":"raw-session","prompt_id":"raw-prompt","turn_id":"raw-turn","cwd":"C:\\private\\client",
            "prompt":"fake-secret-123","tool_input":{"command":"fake-secret-123"},{{fields}}}
            """;
        AgentSignal? signal = HookInput.Read(provider, Encoding.UTF8.GetBytes(json));
        Assert.Equal(expected, signal?.Event);
        if (signal is null)
        {
            return;
        }

        Assert.Equal(AgentProtocol.Key(provider == Claude ? "raw-prompt" : "raw-turn"), signal.Turn);
        byte[] wire = AgentProtocol.Write(signal);
        Assert.Equal(signal, AgentProtocol.Read(wire));
        string text = Encoding.UTF8.GetString(wire);
        Assert.All(new[] { "raw-", "private", "secret" }, s => Assert.DoesNotContain(s, text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"hook_event_name\":\"Stop\"}")]
    [InlineData("{\"hook_event_name\":1,\"session_id\":\"s\"}")]
    public void Unusable_hook_input_is_ignored(string json) =>
        Assert.Null(HookInput.Read(Claude, Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void Contract_rejects_raw_keys_and_extra_fields()
    {
        string valid = Encoding.UTF8.GetString(AgentProtocol.Write(
            new AgentSignal(Claude, AgentProtocol.Key("s"), null, AgentEvent.Started)));
        Assert.NotNull(Read(valid));
        Assert.Null(Read(valid.Replace(AgentProtocol.Key("s"), "raw session")));
        Assert.Null(Read(valid.Replace("claudeCode", "buildCli")));
        Assert.Null(Read(valid.Replace("}", ",\"prompt\":\"x\"}")));
        Assert.Null(Read(valid.Replace("}", ",\"turn\":null}")));

        static AgentSignal? Read(string json) => AgentProtocol.Read(Encoding.UTF8.GetBytes(json));
    }

    [Fact]
    public void Connecting_and_disconnecting_preserves_other_settings()
    {
        const string Existing = """
            {"model":"opus","hooks":{"Stop":[{"hooks":[{"type":"command","command":"notify.exe","args":["hook","claude"]}]}],
            "PreToolUse":[{"matcher":"Bash","hooks":[{"type":"command","command":"check.sh"}]}]},"permissions":{"allow":["Read"]}}
            """;
        string connected = HookConfiguration.Connect(Existing, @"C:\Old\island.exe")!;
        Assert.True(HookConfiguration.IsConnected(connected));
        Assert.False(HookConfiguration.IsConnected(Existing));
        string moved = HookConfiguration.Connect(connected, @"C:\New\island.exe")!;
        Assert.DoesNotContain("Old", moved);
        Assert.Equal(HookConfiguration.EventNames.Count(), moved.Split("island.exe").Length - 1);

        // The user edits the same file after connecting.
        JsonObject edited = JsonNode.Parse(moved)!.AsObject();
        edited["hooks"]!["Stop"]!.AsArray().Add(JsonNode.Parse("""{"hooks":[{"type":"command","command":"mine"}]}"""));
        JsonObject expected = JsonNode.Parse(Existing)!.AsObject();
        expected["hooks"]!["Stop"]!.AsArray().Add(JsonNode.Parse("""{"hooks":[{"type":"command","command":"mine"}]}"""));
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(HookConfiguration.Disconnect(edited.ToJsonString())!)));
    }

    [Theory]
    [InlineData("{ // comment\n}")]
    [InlineData("[]")]
    [InlineData("{\"hooks\":[]}")]
    [InlineData("{\"hooks\":{\"Stop\":{}}}")]
    public void Unexpected_configuration_is_left_alone(string json)
    {
        Assert.Null(HookConfiguration.Connect(json, "island.exe"));
        Assert.Null(HookConfiguration.Disconnect(json));
    }

    [Fact]
    public void New_configuration_round_trips_to_empty() =>
        Assert.Equal("{}", HookConfiguration.Disconnect(HookConfiguration.Connect(null, @"C:\a b\island.exe")));

    private void Send(params AgentEvent[] events)
    {
        foreach (AgentEvent e in events)
        {
            Send(e, "session", "turn");
        }
    }

    private void Send(AgentEvent e, string session, string? turn) =>
        Apply(new AgentSignal(Claude, AgentProtocol.Key(session), turn is null ? null : AgentProtocol.Key(turn), e));

    private void Apply(AgentSignal signal)
    {
        AgentUpdate update = _agents.Apply(signal);
        foreach (TaskKey key in update.Uncertain)
        {
            _reducer.MarkUncertain(key);
        }

        foreach (TaskReport report in update.Reports)
        {
            _reducer.Apply(report, out TaskTransition? transition);
            _alerts += transition?.Alerts == true ? 1 : 0;
        }
    }
}
