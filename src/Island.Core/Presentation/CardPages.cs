using Island.Core.Geometry;

namespace Island.Core.Presentation;

/// <summary>What a display can show now. The main page is always there, with or without a song and the overview.</summary>
public sealed record CardContent
{
    /// <summary>The overview on the main page.</summary>
    public bool Home { get; init; }

    /// <summary>A song or a way to start one, on the main page.</summary>
    public bool Music { get; init; }

    public bool Time { get; init; }

    public bool Notes { get; init; }

    public bool Shelf { get; init; }

    public bool Clipboard { get; init; }

    public bool Controls { get; init; }

    public bool Has(CardPage page) => page switch
    {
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
    /// <summary>The main page has everything. Only something due opens its own page, unless a task waits for an answer.</summary>
    public static CardPage Opening(IslandStatus status, CardContent content, bool isDue)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(content);
        return isDue && content.Time && status.Waiting == 0 ? CardPage.Time : CardPage.Main;
    }

    /// <summary>Keeps the page unless what it shows is gone.</summary>
    public static CardPage Keep(CardPage page, CardContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Has(page) ? page : CardPage.Main;
    }
}
