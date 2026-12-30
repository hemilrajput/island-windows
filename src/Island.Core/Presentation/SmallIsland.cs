namespace Island.Core.Presentation;

/// <summary>What the small island can say. Idle is the time, battery and network.</summary>
public enum IslandSignal { Idle, Waiting, Due, Running, Countdown, Music }

public static class SmallIsland
{
    /// <summary>
    /// Everything it has to say, the most important first. What needs an answer is said alone, until it has one. The rest
    /// can take turns, with the time as the last where the island shows it.
    /// </summary>
    public static IReadOnlyList<IslandSignal> Choose(IslandStatus status, bool isDue, bool isCounting, bool isPlaying, bool showsTime)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (status.Waiting > 0 || isDue)
        {
            return [status.Waiting > 0 ? IslandSignal.Waiting : IslandSignal.Due];
        }

        List<IslandSignal> all = [];
        if (status.Active > 0)
        {
            all.Add(IslandSignal.Running);
        }

        if (isCounting)
        {
            all.Add(IslandSignal.Countdown);
        }

        if (isPlaying)
        {
            all.Add(IslandSignal.Music);
        }

        if (showsTime || all.Count == 0)
        {
            all.Add(IslandSignal.Idle);
        }

        return all;
    }
}

/// <summary>
/// Whose turn it is on one small island. Something new is shown at once, and a change elsewhere does not cut a turn short.
/// </summary>
public sealed class IslandTurns
{
    /// <summary>Long enough to read a title. The time needs only a glance.</summary>
    public static readonly TimeSpan Turn = TimeSpan.FromSeconds(8), Glance = TimeSpan.FromSeconds(4);

    private IReadOnlyList<IslandSignal> _all = [];
    private int _at;
    private DateTimeOffset _since;

    public IslandSignal Current => _all.Count == 0 ? IslandSignal.Idle : _all[_at];

    /// <summary>Says what there is now. Without turns, only the first is ever shown.</summary>
    public void Set(IReadOnlyList<IslandSignal> all, bool takeTurns, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(all);
        IReadOnlyList<IslandSignal> next = takeTurns ? all : [.. all.Take(1)];
        if (_all.SequenceEqual(next))
        {
            Advance(now);
            return;
        }

        IslandSignal before = Current;
        int fresh = _all.Count == 0 ? 0 : next.TakeWhile(s => s == IslandSignal.Idle || _all.Contains(s)).Count();
        int kept = next.TakeWhile(s => s != before).Count();
        bool goesOn = fresh == next.Count && kept < next.Count;
        _all = next;
        _at = goesOn ? kept : fresh < next.Count ? fresh : 0;
        if (!goesOn)
        {
            _since = now;
        }

        Advance(now);
    }

    /// <summary>Moves on when the turn is over. After a long time out of sight it skips whole rounds.</summary>
    public void Advance(DateTimeOffset now)
    {
        if (_all.Count < 2 || now < _since) // The clock of the PC can be set back.
        {
            _since = now;
            return;
        }

        TimeSpan round = _all.Aggregate(TimeSpan.Zero, (sum, s) => sum + Length(s));
        _since += round * Math.Floor((now - _since) / round);
        while (now - _since >= Length(Current))
        {
            _since += Length(Current);
            _at = (_at + 1) % _all.Count;
        }
    }

    /// <summary>How long the current turn still takes. Null when nothing takes turns.</summary>
    public TimeSpan? Remaining(DateTimeOffset now)
    {
        if (_all.Count < 2)
        {
            return null;
        }

        TimeSpan left = Length(Current) - (now - _since);
        return left < TimeSpan.Zero ? TimeSpan.Zero : left > Length(Current) ? Length(Current) : left;
    }

    private static TimeSpan Length(IslandSignal signal) => signal == IslandSignal.Idle ? Glance : Turn;
}
