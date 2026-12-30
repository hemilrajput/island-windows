using Island.Core.Displays;
using static Island.Core.Tests.Displays.FakeDisplayFeed;

namespace Island.Core.Tests.Displays;

public class TopologyTests
{
    private readonly TopologyTracker _tracker = new();

    [Fact]
    public void First_snapshot_adds_every_surface_in_deterministic_order()
    {
        TopologyDiff diff = Accept(Portrait, Laptop, Left);

        Assert.Equal([Left, Laptop, Portrait], diff.Added);
        Assert.Empty(diff.Removed);
        Assert.Empty(diff.Retained);
    }

    [Fact]
    public void Reapplying_a_snapshot_in_another_order_is_a_no_op()
    {
        Accept(Laptop, Left, Portrait);

        Assert.True(Accept(Portrait, Left, Laptop).IsEmpty);
        Assert.True(Accept(Left, Portrait, Laptop).IsEmpty);
    }

    [Fact]
    public void Removing_and_returning_a_display_leaves_survivors_untouched()
    {
        Accept(Laptop, Left);

        TopologyDiff removed = Accept(Laptop);
        Assert.Equal([Left], removed.Removed);
        Assert.False(Assert.Single(removed.Retained).Changed);

        TopologyDiff added = Accept(Left, Laptop);
        Assert.Equal([Left], added.Added);
        Assert.False(Assert.Single(added.Retained).Changed);
    }

    [Fact]
    public void Scale_change_and_primary_swap_retain_surfaces()
    {
        Accept(Laptop, Left);

        TopologyDiff diff = Accept(
            Laptop with { Primary = false, Dpi = 120 }, Left with { Primary = true });

        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
        Assert.Equal(2, diff.Retained.Count);
        Assert.All(diff.Retained, r => Assert.True(r.Changed));
    }

    [Fact]
    public void Extend_to_duplicate_and_back_goes_through_one_generic_surface()
    {
        Accept(Laptop, Left);

        TopologyDiff duplicate = Accept(CloneGroup);
        Assert.Equal([Left, Laptop], duplicate.Removed);
        Assert.True(Assert.Single(duplicate.Added).MustBeGeneric);

        TopologyDiff extend = Accept(Laptop, Left);
        Assert.Equal([CloneGroup], extend.Removed);
        Assert.Equal([Left, Laptop], extend.Added);
    }

    [Fact]
    public void Only_a_confirmed_unshared_profile_may_show_details()
    {
        Assert.False(Laptop.MustBeGeneric);
        Assert.True((Laptop with { IdentityConfirmed = false }).MustBeGeneric);
        Assert.True((Laptop with { Profile = null }).MustBeGeneric);
        Assert.True(CloneGroup.MustBeGeneric);
    }

    [Fact]
    public async Task Older_scan_finishing_last_cannot_alter_state()
    {
        var feed = new FakeDisplayFeed();
        long first = _tracker.Invalidate();
        ValueTask<Topology> slow = feed.ReadAsync(first, CancellationToken.None);
        long second = _tracker.Invalidate();
        ValueTask<Topology> fast = feed.ReadAsync(second, CancellationToken.None);

        feed.Complete(second, Laptop);
        Assert.True(_tracker.TryAccept(await fast, out _));
        feed.Complete(first, Laptop, Left);
        Assert.False(_tracker.TryAccept(await slow, out TopologyDiff? stale));

        Assert.Null(stale);
        Assert.Equal([Laptop], _tracker.Current.Screens);
    }

    [Fact]
    public async Task Failed_query_keeps_the_last_snapshot_and_allows_recovery()
    {
        Accept(Laptop, Left);
        var feed = new FakeDisplayFeed();
        long generation = _tracker.Invalidate();
        ValueTask<Topology> read = feed.ReadAsync(generation, CancellationToken.None);
        feed.Fail(generation);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await read);

        Assert.Equal(2, _tracker.Current.Screens.Count);
        Assert.True(Accept(Laptop, Left).IsEmpty);
    }

    [Fact]
    public void Duplicate_surface_ids_are_rejected_without_changing_state()
    {
        Accept(Laptop);
        var bad = new Topology(_tracker.Invalidate(), [Left, Left]);

        Assert.Throws<ArgumentException>(() => _tracker.TryAccept(bad, out _));
        Assert.Equal([Laptop], _tracker.Current.Screens);
    }

    private TopologyDiff Accept(params Surface[] screens)
    {
        Assert.True(_tracker.TryAccept(new Topology(_tracker.Invalidate(), screens), out TopologyDiff? diff));
        return diff!;
    }
}
