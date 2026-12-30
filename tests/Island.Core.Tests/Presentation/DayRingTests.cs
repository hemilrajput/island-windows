using Island.Core.Presentation;

namespace Island.Core.Tests.Presentation;

public class DayRingTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 1, 14, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(3, 0, 90)]
    [InlineData(12, 0, 0)]
    [InlineData(14, 30, 75)]
    [InlineData(23, 59, 359.5)]
    public void Hand_points_where_the_one_of_a_clock_does(int hour, int minute, double angle)
    {
        Assert.Equal(angle, DayRing.HandAt(new DateTimeOffset(2026, 7, 1, hour, minute, 0, TimeSpan.Zero), TimeZoneInfo.Utc), 6);
        var east = TimeZoneInfo.CreateCustomTimeZone("east", TimeSpan.FromHours(3), "east", "east");
        Assert.Equal((angle + 90) % 360, DayRing.HandAt(new DateTimeOffset(2026, 7, 1, hour, minute, 0, TimeSpan.Zero), east), 6);
    }

    [Fact]
    public void Marks_sit_at_their_time_and_end_with_the_ring()
    {
        IReadOnlyList<DayArc> arcs = Lay(
            Mark(DayKind.Event, 1, 2), Mark(DayKind.Working, -1, 0), Mark(DayKind.Working, -9, -3.5), Mark(DayKind.Event, 7, 20), Mark(DayKind.Reminder, 3, 3));
        Assert.Equal(
            [(DayKind.Working, 300, 15), (DayKind.Working, 30, 30), (DayKind.Event, 90, 30), (DayKind.Event, 270, 15), (DayKind.Reminder, 150, 0)],
            arcs.Select(a => (a.Mark.Kind, Math.Round(a.Start, 6), Math.Round(a.Sweep, 6))));
        Assert.True((DayRing.Behind + DayRing.Ahead).TotalHours < 12); // So no place on the ring means two times.
        Assert.Empty(Lay(Mark(DayKind.Working, -9, -5), Mark(DayKind.Event, 8, 9), Mark(DayKind.Event, 2, 1))); // Over, too far away, and nonsense.
    }

    [Fact]
    public void Pointer_finds_the_mark_on_top_and_short_ones_easily()
    {
        IReadOnlyList<DayArc> arcs = Lay(Mark(DayKind.Working, -2, 0), Mark(DayKind.Waiting, -1, -0.9), Mark(DayKind.Reminder, 3, 3));
        Assert.Equal(DayKind.Waiting, DayRing.At(arcs, 31)!.Kind);
        Assert.Equal(DayKind.Working, DayRing.At(arcs, 10)!.Kind);
        Assert.Equal(DayKind.Reminder, DayRing.At(arcs, 147)!.Kind);
        Assert.Null(DayRing.At(arcs, 200));
        Assert.Null(DayRing.At([], 0));
        Assert.Equal(DayKind.Event, DayRing.At(DayRing.Lay([Mark(DayKind.Event, -2.1, -1.9)], Now, TimeZoneInfo.Utc), 359)!.Kind); // Across the top.
    }

    [Fact]
    public void Pull_goes_once_around_and_stops_at_both_ends()
    {
        Assert.Equal((15, 30, 0), (DayRing.Pull(null, 90), DayRing.Pull(20, 180), DayRing.Pull(null, 0)));
        Assert.Equal((60, 60), (DayRing.Pull(58, 3), DayRing.Pull(60, 40))); // Too far.
        Assert.Equal(0, DayRing.Pull(2, 350)); // Back over the start.
        Assert.Equal(50, DayRing.Pull(60, 300)); // And back again.
        Assert.Equal([0, 90, 180, 270], new[] { (0, -1), (1, 0), (0, 1), (-1, 0) }.Select(p => Math.Round(DayRing.AngleOf(p.Item1, p.Item2), 6)));
    }

    private static DayMark Mark(DayKind kind, double from, double to) => new(kind, Now.AddHours(from), Now.AddHours(to), "x");

    private static IReadOnlyList<DayArc> Lay(params DayMark[] marks) => DayRing.Lay(marks, Now, TimeZoneInfo.Utc);
}
