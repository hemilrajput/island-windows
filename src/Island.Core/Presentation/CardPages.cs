using Island.Core.Geometry;

namespace Island.Core.Presentation;

/// <summary>Which page a card shows without being asked for one.</summary>
public static class CardPages
{
    /// <summary>Tasks come first whenever there is anything to know about them.</summary>
    public static CardPage Opening(IslandStatus status, bool hasMedia)
    {
        ArgumentNullException.ThrowIfNull(status);
        return hasMedia && status is { Active: 0, Waiting: 0, Unread: 0 } ? CardPage.Music : CardPage.Tasks;
    }

    /// <summary>Keeps the page unless what it shows is gone.</summary>
    public static CardPage Keep(CardPage page, bool hasMedia, bool hasControls) => page switch
    {
        CardPage.Music when !hasMedia => CardPage.Tasks,
        CardPage.Controls when !hasControls => CardPage.Tasks,
        _ => page,
    };
}
