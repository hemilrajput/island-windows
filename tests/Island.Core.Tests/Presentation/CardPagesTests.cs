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
        Assert.Equal(expected, CardPages.Opening(new IslandStatus(active, waiting, unread), media));

    [Theory]
    [InlineData(CardPage.Music, true, false, CardPage.Music)]
    [InlineData(CardPage.Music, false, true, CardPage.Tasks)]
    [InlineData(CardPage.Controls, false, true, CardPage.Controls)]
    [InlineData(CardPage.Controls, true, false, CardPage.Tasks)]
    [InlineData(CardPage.Tasks, false, false, CardPage.Tasks)]
    public void Page_falls_back_to_tasks_when_its_content_is_gone(CardPage page, bool media, bool controls, CardPage expected) =>
        Assert.Equal(expected, CardPages.Keep(page, media, controls));
}
