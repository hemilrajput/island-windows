using Island.Core.Geometry;
using Island.Core.Presentation;

namespace Island.Core.Tests.Presentation;

public class CardPagesTests
{
    [Theory]
    [InlineData(0, 0, 0, true, CardPage.Music)]
    [InlineData(0, 0, 0, false, CardPage.Tasks)]
    [InlineData(1, 0, 0, true, CardPage.Tasks)]
    [InlineData(0, 1, 0, true, CardPage.Tasks)]
    [InlineData(0, 0, 1, true, CardPage.Tasks)]
    public void Music_opens_first_only_when_no_task_needs_a_look(int active, int waiting, int unread, bool media, CardPage expected) =>
        Assert.Equal(expected, CardPages.Opening(new IslandStatus(active, waiting, unread), new CardContent { Music = media, Time = true }, false));

    [Theory]
    [InlineData(0, 0, true, CardPage.Time)]
    [InlineData(3, 0, true, CardPage.Time)]
    [InlineData(0, 1, true, CardPage.Tasks)]
    [InlineData(0, 0, false, CardPage.Music)]
    public void Something_due_opens_first_unless_a_task_waits(int active, int waiting, bool time, CardPage expected) =>
        Assert.Equal(expected, CardPages.Opening(new IslandStatus(active, waiting, 2 * active), new CardContent { Music = true, Time = time }, true));

    [Fact]
    public void Page_falls_back_to_tasks_when_its_content_is_gone()
    {
        var all = new CardContent { Music = true, Time = true, Shelf = true, Clipboard = true, Controls = true };
        foreach (CardPage page in Enum.GetValues<CardPage>())
        {
            Assert.Equal(page, CardPages.Keep(page, all));
            Assert.Equal(CardPage.Tasks, CardPages.Keep(page, new CardContent()));
        }

        Assert.Equal(CardPage.Tasks, CardPages.Keep(CardPage.Clipboard, all with { Clipboard = false }));
        Assert.Equal(CardPage.Shelf, CardPages.Keep(CardPage.Shelf, all with { Clipboard = false }));
    }

    [Theory]
    [InlineData(1, 1, true, true, true, IslandSignal.Waiting)]
    [InlineData(1, 0, true, true, true, IslandSignal.Due)]
    [InlineData(1, 0, false, true, true, IslandSignal.Running)]
    [InlineData(0, 0, false, true, true, IslandSignal.Countdown)]
    [InlineData(0, 0, false, false, true, IslandSignal.Music)]
    [InlineData(0, 0, false, false, false, IslandSignal.Idle)]
    public void Small_island_says_the_most_urgent_thing(int active, int waiting, bool due, bool counting, bool playing, IslandSignal expected) =>
        Assert.Equal(expected, SmallIsland.Choose(new IslandStatus(active, waiting, 0), due, counting, playing));
}
