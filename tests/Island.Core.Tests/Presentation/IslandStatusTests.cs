using Island.Core.Presentation;

namespace Island.Core.Tests.Presentation;

public class IslandStatusTests
{
    [Theory]
    [InlineData(0, 0, 0, "No active tasks")]
    [InlineData(1, 0, 0, "1 task active")]
    [InlineData(3, 0, 1, "3 tasks active")]
    [InlineData(3, 1, 1, "Task needs attention")]
    [InlineData(0, 0, 2, "Task updated")]
    public void Generic_text_is_neutral(int active, int waiting, int unread, string expected) =>
        Assert.Equal(expected, new IslandStatus(active, waiting, unread).GenericText);
}
