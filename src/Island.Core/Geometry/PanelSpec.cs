namespace Island.Core.Geometry;

/// <summary>The first three sit on the top edge, the last two halfway down a side.</summary>
public enum PanelAnchor
{
    Left,
    Center,
    Right,
    LeftSide,
    RightSide,
}

public enum ScreenEdge { None, Top, Left, Right }

/// <summary>
/// What the open card shows. The main page has the song, what is going on and the overview. The others go into one
/// thing. The tabs have this order.
/// </summary>
public enum CardPage { Music, Main, Time, Notes, Shelf, Clipboard, Controls }

/// <summary>
/// Requested panel layout. All lengths are DIPs. The gap is measured from the edge the panel sits on. The offset
/// moves it along that edge: a positive one goes right on the top edge and down on a side.
/// </summary>
public sealed record PanelSpec(Dip Width, Dip Height, PanelAnchor Anchor, Dip OffsetX, Dip TopGap)
{
    /// <summary>Tasks a card shows before it is asked for all of them.</summary>
    public const int VisibleRows = 3;

    /// <summary>Touches its edge of the screen, so the gap does not apply.</summary>
    public bool Attached { get; init; }

    /// <summary>The small island lies on the taskbar and the card opens above it. The anchor and the gap do not apply.</summary>
    public bool InTaskbar { get; init; }

    public bool OnSide => !InTaskbar && Anchor is PanelAnchor.LeftSide or PanelAnchor.RightSide;

    /// <summary>The edge the drawn shape grows out of.</summary>
    public ScreenEdge Touches => !Attached ? ScreenEdge.None : Anchor switch
    {
        PanelAnchor.LeftSide => ScreenEdge.Left,
        PanelAnchor.RightSide => ScreenEdge.Right,
        _ => ScreenEdge.Top,
    };

    /// <summary>On a side, the height that is centred: that of the small island, so a card opens downward from it.</summary>
    public Dip? RestHeight { get; init; }

    /// <summary>On a side, the height to keep free below the top, so pages of different heights start at the same place.
    /// One that would end above the small island moves down to cover it.</summary>
    public Dip? RoomHeight { get; init; }

    public static PanelSpec Compact { get; } =
        new(new Dip(168), new Dip(36), PanelAnchor.Center, new Dip(0), new Dip(8));

    /// <summary>Room for the tallest page. An open card is as tall as its content, up to this.</summary>
    public static PanelSpec Expanded { get; } =
        Compact with { Width = new Dip(580), Height = new Dip(720) };
}
