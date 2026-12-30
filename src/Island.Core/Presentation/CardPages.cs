using Island.Core.Geometry;

namespace Island.Core.Presentation;

/// <summary>What a display can show now. Tasks are always there.</summary>
public sealed record CardContent
{
    public bool Home { get; init; }

    public bool Music { get; init; }

    /// <summary>There is a song, not only a way to start one.</summary>
    public bool Playing { get; init; }

    public bool Time { get; init; }

    public bool Notes { get; init; }

    public bool Shelf { get; init; }

    public bool Clipboard { get; init; }

    public bool Controls { get; init; }

    public bool Has(CardPage page) => page switch
    {
        CardPage.Home => Home,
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
    /// <summary>
    /// A waiting task comes first, then whatever is due. A song only when there is nothing to know about tasks.
    /// Otherwise the overview, which also counts the tasks.
    /// </summary>
    public static CardPage Opening(IslandStatus status, CardContent content, bool isDue)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(content);
        return isDue && content.Time && status.Waiting == 0 ? CardPage.Time
            : content.Playing && status is { Active: 0, Waiting: 0, Unread: 0 } ? CardPage.Music
            : status.Waiting == 0 ? Resting(content) : CardPage.Tasks;
    }

    /// <summary>Where nothing in particular is asked for.</summary>
    private static CardPage Resting(CardContent content) => content.Home ? CardPage.Home : CardPage.Tasks;

    /// <summary>Keeps the page unless what it shows is gone.</summary>
    public static CardPage Keep(CardPage page, CardContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Has(page) ? page : Resting(content);
    }
}
