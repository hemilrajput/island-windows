using Island.Core.Geometry;
using Island.Core.Presentation;

namespace Island.Core.Tests.Presentation;

public class CardPagesTests
{
    /// <summary>Playing or not, because the page also starts music.</summary>
    [Theory]
    [InlineData(0, 0, 0, CardPage.Music)]
    [InlineData(2, 0, 3, CardPage.Music)]
    [InlineData(0, 1, 0, CardPage.Tasks)]
    public void Music_opens_first_unless_a_task_waits(int active, int waiting, int unread, CardPage expected) =>
        Assert.Equal(expected, CardPages.Opening(new IslandStatus(active, waiting, unread), new CardContent { Home = true, Music = true, Time = true }, false));

    [Theory]
    [InlineData(0, 0, true, CardPage.Time)]
    [InlineData(3, 0, true, CardPage.Time)]
    [InlineData(0, 1, true, CardPage.Tasks)]
    [InlineData(0, 0, false, CardPage.Music)]
    public void Something_due_opens_first_unless_a_task_waits(int active, int waiting, bool time, CardPage expected) =>
        Assert.Equal(expected, CardPages.Opening(new IslandStatus(active, waiting, 2 * active), new CardContent { Music = true, Time = time }, true));

    [Theory]
    [InlineData(true, 0, CardPage.Home)]
    [InlineData(true, 1, CardPage.Tasks)]
    [InlineData(false, 0, CardPage.Tasks)]
    public void Overview_opens_where_there_is_no_music(bool home, int waiting, CardPage expected) =>
        Assert.Equal(expected, CardPages.Opening(new IslandStatus(2, waiting, 1), new CardContent { Home = home, Time = true }, false));

    [Fact]
    public void Music_is_the_first_tab() => Assert.Equal(CardPage.Music, Enum.GetValues<CardPage>()[0]);

    [Fact]
    public void Page_falls_back_to_tasks_when_its_content_is_gone()
    {
        Assert.Equal(CardPage.Home, CardPages.Keep(CardPage.Music, new CardContent { Home = true }));
        var all = new CardContent { Home = true, Music = true, Time = true, Notes = true, Shelf = true, Clipboard = true, Controls = true };
        foreach (CardPage page in Enum.GetValues<CardPage>())
        {
            Assert.Equal(page, CardPages.Keep(page, all));
            Assert.Equal(CardPage.Tasks, CardPages.Keep(page, new CardContent()));
        }

        Assert.Equal(CardPage.Tasks, CardPages.Keep(CardPage.Clipboard, all with { Music = false, Home = false, Clipboard = false }));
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
