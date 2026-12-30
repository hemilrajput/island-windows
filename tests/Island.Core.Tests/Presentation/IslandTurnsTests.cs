using Island.Core.Presentation;
using Island.Core.Settings;
using static Island.Core.Presentation.IslandSignal;

namespace Island.Core.Tests.Presentation;

public class IslandTurnsTests
{
    private static readonly DateTimeOffset Start = new(2026, 5, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Task_song_and_time_take_turns_and_start_again()
    {
        var turns = new IslandTurns();
        turns.Set([Running, Music, Idle], true, Start);
        Assert.Equal([Running, Running, Music, Music, Idle, Running], new[] { 0, 7.9, 8, 15.9, 16, 20 }.Select(At));
        Assert.Equal(TimeSpan.FromSeconds(8), turns.Remaining(Start.AddSeconds(20)));

        IslandSignal At(double seconds)
        {
            turns.Advance(Start.AddSeconds(seconds));
            return turns.Current;
        }
    }

    [Fact]
    public void Long_time_out_of_sight_ends_in_the_right_place()
    {
        var turns = new IslandTurns();
        turns.Set([Running, Music, Idle], true, Start);
        turns.Advance(Start.AddDays(3).AddSeconds(9)); // 12,960 whole rounds of 20 seconds.
        Assert.Equal(Music, turns.Current);
        Assert.Equal(7, turns.Remaining(Start.AddDays(3).AddSeconds(9))!.Value.TotalSeconds, 0.01);
    }

    [Fact]
    public void Something_new_is_shown_at_once_and_other_changes_cut_nothing_short()
    {
        var turns = new IslandTurns();
        turns.Set([Running, Idle], true, Start);
        turns.Set([Running, Music, Idle], true, Start.AddSeconds(3));
        Assert.Equal((Music, 8), (turns.Current, turns.Remaining(Start.AddSeconds(3))!.Value.TotalSeconds));

        turns.Set([Music, Idle], true, Start.AddSeconds(5)); // The task ended.
        Assert.Equal((Music, 6), (turns.Current, turns.Remaining(Start.AddSeconds(5))!.Value.TotalSeconds));

        turns.Set([Running, Idle], true, Start.AddSeconds(6)); // Another one started as the song ended.
        Assert.Equal(Running, turns.Current);
        turns.Set([Idle], true, Start.AddSeconds(7));
        Assert.Equal((Idle, null), (turns.Current, turns.Remaining(Start.AddSeconds(7))));
    }

    [Fact]
    public void Switched_off_only_the_most_important_is_shown()
    {
        var turns = new IslandTurns();
        turns.Set([Running, Music, Idle], false, Start);
        turns.Advance(Start.AddSeconds(9));
        Assert.Equal((Running, null), (turns.Current, turns.Remaining(Start.AddSeconds(9))));
        Assert.True(IslandSettings.Default.TakeTurns);
        Assert.DoesNotContain("takeTurns", System.Text.Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        Assert.False(SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { TakeTurns = false })).Settings!.TakeTurns);
    }

    [Fact]
    public void Clock_that_is_set_back_does_not_stop_the_turns()
    {
        var turns = new IslandTurns();
        turns.Set([Running, Music], true, Start);
        turns.Advance(Start.AddHours(-2));
        Assert.Equal(TimeSpan.FromSeconds(8), turns.Remaining(Start.AddHours(-2)));
        turns.Advance(Start.AddHours(-2).AddSeconds(8));
        Assert.Equal(Music, turns.Current);
    }
}
