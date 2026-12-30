using Island.Core.Geometry;

namespace Island.Core.Presentation;

/// <summary>What a display can show now. Tasks are always there.</summary>
public sealed record CardContent
{
    public bool Home { get; init; }

    public bool Music { get; init; }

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
    /// A waiting task comes first, then whatever is due. Otherwise music, playing or not, and without it the overview.
    /// </summary>
    public static CardPage Opening(IslandStatus status, CardContent content, bool isDue)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(content);
        return isDue && content.Time && status.Waiting == 0 ? CardPage.Time
            : status.Waiting == 0 ? Resting(content) : CardPage.Tasks;
    }

    /// <summary>Where nothing in particular is asked for.</summary>
    private static CardPage Resting(CardContent content) => content.Music ? CardPage.Music : content.Home ? CardPage.Home : CardPage.Tasks;

    /// <summary>Keeps the page unless what it shows is gone.</summary>
    public static CardPage Keep(CardPage page, CardContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return content.Has(page) ? page : Resting(content);
    }
}
