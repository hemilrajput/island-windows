using Island.Core.Geometry;

namespace Island.Core.Presentation;

/// <summary>What a display can show now. The main page is always there, with or without the overview.</summary>
public sealed record CardContent
{
    /// <summary>The overview on the main page.</summary>
    public bool Home { get; init; }

    /// <summary>A song or a way to start one, on a page of its own.</summary>
    public bool Music { get; init; }

    public bool Time { get; init; }

    public bool Notes { get; init; }

    public bool Shelf { get; init; }

    public bool Clipboard { get; init; }

    public bool Controls { get; init; }

    public bool Has(CardPage page) => page switch
    {
        CardPage.Music => Music,
        CardPage.Time => Time,
        CardPage.Notes => Notes,
        CardPage.Shelf => Shelf,
        CardPage.Clipboard => Clipboard,
        CardPage.Controls => Controls,
        _ => true,
    };
}

/// <summary>Which page a card shows without being asked for one.</summary>
public static class CardPages
{
    /// <summary>Music where there is some, and otherwise the main page.</summary>
    public static CardPage First(CardContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Music ? CardPage.Music : CardPage.Main;
    }

    /// <summary>A task that waits for an answer is on the main page, and something due has its own. Otherwise the first page.</summary>
    public static CardPage Opening(IslandStatus status, CardContent content, bool isDue)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(content);
        return status.Waiting > 0 ? CardPage.Main : isDue && content.Time ? CardPage.Time : First(content);
    }

    /// <summary>Keeps the page unless what it shows is gone.</summary>
    public static CardPage Keep(CardPage page, CardContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Has(page) ? page : First(content);
    }
}
