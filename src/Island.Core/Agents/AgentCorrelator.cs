using Island.Core.Tasks;

namespace Island.Core.Agents;

/// <summary>Reports to apply in order, and runs whose outcome can no longer be known.</summary>
public sealed record AgentUpdate(IReadOnlyList<TaskReport> Reports, IReadOnlyList<TaskKey> Uncertain)
{
    public static AgentUpdate None { get; } = new([], []);
}

/// <summary>
/// Turns lifecycle signals into runs with increasing sequence numbers. Signals may arrive late or out
/// of order because hooks run in the background. Single-threaded; dispatcher-owned.
/// </summary>
public sealed class AgentCorrelator(TimeProvider clock)
{
    public const int MaximumSessions = 64;
    public const int MaximumTurns = 8;
    public const int MaximumEnded = 2048;

    private sealed class Run
    {
        public Guid Id { get; } = Guid.NewGuid();

        public long Sequence { get; set; }

        public bool Waiting { get; set; }
    }

    private sealed class Session
    {
        // The empty key holds the only turn that may lack an identifier.
        public Dictionary<string, Run> Turns { get; } = [];

        public bool Uncertain { get; set; }

        public long Used { get; set; }
    }

    private readonly Dictionary<(TaskSource, string), Session> _sessions = [];
    private readonly ExpiringSet<(TaskSource, string, string)> _ended = new(clock, TaskReducer.Retention);

    public AgentUpdate Apply(AgentSignal signal)
    {
        ArgumentNullException.ThrowIfNull(signal);
        _ended.RemoveExpired();
        var id = (signal.Provider, signal.Session);
        IReadOnlyList<TaskKey> evicted = [];
        if (!_sessions.TryGetValue(id, out Session? session))
        {
            if (signal.Event is AgentEvent.SessionEnded or AgentEvent.Resumed or AgentEvent.Cancelled)
            {
                return AgentUpdate.None;
            }

            if (_sessions.Count >= MaximumSessions)
            {
                evicted = Evict();
            }

            _sessions.Add(id, session = new Session());
        }

        session.Used = clock.GetTimestamp();
        AgentUpdate update;
        if (signal.Event == AgentEvent.SessionEnded)
        {
            RememberEnded(id, session.Turns.Keys);
            update = new AgentUpdate([.. session.Turns.Values.Select(r => Report(r, TaskState.Cancelled))], []);
        }
        else
        {
            update = ApplyTurn(session);
        }

        if (signal.Event == AgentEvent.SessionEnded || (session.Turns.Count == 0 && !session.Uncertain))
        {
            _sessions.Remove(id);
        }

        return evicted.Count == 0 ? update : update with { Uncertain = [.. evicted, .. update.Uncertain] };

        AgentUpdate ApplyTurn(Session s)
        {
            string turn = signal.Turn ?? string.Empty;
            if (signal.Turn is not null && _ended.Contains((signal.Provider, signal.Session, turn)))
            {
                return AgentUpdate.None; // A late signal for a turn that is already over.
            }

            // Without an identifier, a signal can only belong to the one turn that is open.
            Run? run = s.Turns.GetValueOrDefault(turn)
                ?? (signal.Turn is null && signal.Event != AgentEvent.Started && s.Turns.Count == 1
                    ? s.Turns.Values.Single() : null);
            if (run is null && signal.Turn is not null && signal.Event != AgentEvent.Started
                && s.Turns.Count == 1 && s.Turns.Remove(string.Empty, out run))
            {
                s.Turns.Add(turn, run); // The only open turn started without the identifier it has now.
            }

            switch (signal.Event)
            {
                case AgentEvent.Started when signal.Turn is null && (run is not null || s.Uncertain):
                    // Two turns that cannot be told apart: claim nothing about either.
                    s.Uncertain = true;
                    s.Turns.Remove(turn);
                    return run is null ? AgentUpdate.None : new AgentUpdate([], [new(signal.Provider, run.Id)]);
                case AgentEvent.Started:
                    return run is null ? Open(TaskState.Running) : AgentUpdate.None;
                case AgentEvent.Waiting when run is null:
                    return s.Uncertain || (signal.Turn is null && s.Turns.Count > 0)
                        ? AgentUpdate.None : Open(TaskState.Waiting);
                case AgentEvent.Waiting:
                    return run.Waiting ? AgentUpdate.None : Change(run, TaskState.Waiting);
                case AgentEvent.Resumed:
                    return run is { Waiting: true } ? Change(run, TaskState.Running) : AgentUpdate.None;
                default:
                    return Close(run);
            }

            AgentUpdate Open(TaskState state)
            {
                if (s.Turns.Count >= MaximumTurns)
                {
                    return AgentUpdate.None;
                }

                s.Turns.Add(turn, run = new Run());
                return Change(run, state);
            }

            AgentUpdate Close(Run? closing)
            {
                if (signal.Turn is null && s.Uncertain)
                {
                    s.Uncertain = false; // Suppress this completion, then start afresh.
                    return AgentUpdate.None;
                }

                if (signal.Turn is not null)
                {
                    RememberEnded(id, [turn]);
                }

                if (closing is null)
                {
                    // Known turn, start never seen: its result is still true. Otherwise do not guess.
                    if (signal.Turn is null || signal.Event == AgentEvent.Cancelled)
                    {
                        return AgentUpdate.None;
                    }

                    closing = new Run();
                }

                // The closing signal may lack an identifier that a later copy of it carries.
                string[] keys = [.. s.Turns.Where(t => t.Value == closing).Select(t => t.Key)];
                RememberEnded(id, keys);
                foreach (string key in keys)
                {
                    s.Turns.Remove(key);
                }

                return Change(closing, signal.Event switch
                {
                    AgentEvent.Finished => TaskState.Finished,
                    AgentEvent.Failed => TaskState.Failed,
                    _ => TaskState.Cancelled,
                });
            }
        }

        AgentUpdate Change(Run run, TaskState state)
        {
            run.Waiting = state == TaskState.Waiting;
            return new AgentUpdate([Report(run, state)], []);
        }

        TaskReport Report(Run run, TaskState state) => new(
            Guid.NewGuid(), run.Id, ++run.Sequence, signal.Provider,
            signal.Provider == TaskSource.Codex ? "Codex" : "Claude-Code", // Never a guessed project.
            TaskActivity.AgentTurn, state, clock.GetUtcNow());
    }

    /// <summary>Every way of closing a turn comes through here, so a late signal cannot reopen it.</summary>
    private void RememberEnded((TaskSource Provider, string Session) id, IEnumerable<string> turns)
    {
        foreach (string turn in turns.Where(t => t.Length > 0))
        {
            _ended.Add((id.Provider, id.Session, turn));
            if (_ended.Count > MaximumEnded)
            {
                _ended.RemoveOldest();
            }
        }
    }

    /// <summary>Forgets the least recently used session. Its open turns can no longer be followed.</summary>
    private TaskKey[] Evict()
    {
        ((TaskSource Provider, string Session) id, Session oldest) = _sessions.MinBy(s => s.Value.Used);
        _sessions.Remove(id);
        RememberEnded(id, oldest.Turns.Keys);
        return [.. oldest.Turns.Values.Select(r => new TaskKey(id.Provider, r.Id))];
    }
}
