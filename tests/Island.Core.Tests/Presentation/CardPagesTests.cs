using Island.Core.Geometry;
using Island.Core.Presentation;

namespace Island.Core.Tests.Presentation;

public class CardPagesTests
{
    [Theory]
    [InlineData(0, 0, false, true, CardPage.Music)]
    [InlineData(3, 0, false, true, CardPage.Music)]
    [InlineData(2, 1, false, true, CardPage.Main)]
    [InlineData(3, 0, true, true, CardPage.Time)]
    [InlineData(0, 1, true, true, CardPage.Main)] // Someone waiting comes first.
    [InlineData(0, 0, true, false, CardPage.Music)] // Nothing to show there.
    public void Card_opens_on_the_music_unless_something_needs_attention(int active, int waiting, bool due, bool time, CardPage expected) =>
        Assert.Equal(expected, CardPages.Opening(new IslandStatus(active, waiting, 2 * active), new CardContent { Home = true, Music = true, Time = time }, due));

    [Fact]
    public void Page_falls_back_to_the_main_one_when_its_content_is_gone()
    {
        var all = new CardContent { Home = true, Music = true, Time = true, Notes = true, Shelf = true, Clipboard = true, Controls = true };
        foreach (CardPage page in Enum.GetValues<CardPage>())
        {
            Assert.Equal(page, CardPages.Keep(page, all));
            Assert.Equal(CardPage.Main, CardPages.Keep(page, new CardContent()));
        }

        Assert.Equal(CardPage.Music, CardPages.Keep(CardPage.Shelf, all with { Shelf = false }));
        Assert.Equal(CardPage.Shelf, CardPages.Keep(CardPage.Shelf, all with { Clipboard = false }));
    }

    [Theory]
    [InlineData(1, 1, true, true, true, true, IslandSignal.Waiting)]
    [InlineData(1, 0, true, true, true, true, IslandSignal.Due)]
    [InlineData(1, 0, false, true, true, true, IslandSignal.Running, IslandSignal.Countdown, IslandSignal.Music, IslandSignal.Idle)]
    [InlineData(1, 0, false, false, true, false, IslandSignal.Running, IslandSignal.Music)]
    [InlineData(0, 0, false, true, true, true, IslandSignal.Countdown, IslandSignal.Music, IslandSignal.Idle)]
    [InlineData(0, 0, false, false, true, false, IslandSignal.Music)]
    [InlineData(0, 0, false, false, false, false, IslandSignal.Idle)]
    [InlineData(0, 0, false, false, false, true, IslandSignal.Idle)]
    public void Small_island_says_the_most_urgent_thing_alone_and_the_rest_in_order(
        int active, int waiting, bool due, bool counting, bool playing, bool showsTime, params IslandSignal[] expected) =>
        Assert.Equal(expected, SmallIsland.Choose(new IslandStatus(active, waiting, 0), due, counting, playing, showsTime));
}
