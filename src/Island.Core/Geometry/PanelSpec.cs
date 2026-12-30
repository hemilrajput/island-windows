namespace Island.Core.Geometry;

public enum PanelAnchor
{
    Left,
    Center,
    Right,
}

/// <summary>What the open card shows. One page at a time.</summary>
public enum CardPage { Tasks, Music, Controls }

/// <summary>Requested panel layout. All lengths are DIPs; a positive offset always moves right.</summary>
public sealed record PanelSpec(Dip Width, Dip Height, PanelAnchor Anchor, Dip OffsetX, Dip TopGap)
{
    /// <summary>Tasks a card shows before its list scrolls.</summary>
    public const int VisibleRows = 3;

    /// <summary>Touches the top edge, so the top gap does not apply.</summary>
    public bool Attached { get; init; }

    public static PanelSpec Compact { get; } =
        new(new Dip(168), new Dip(36), PanelAnchor.Center, new Dip(0), new Dip(8));

    /// <summary>Room for the tallest page. An open card is as tall as its content, up to this.</summary>
    public static PanelSpec Expanded { get; } =
        Compact with { Width = new Dip(460), Height = new Dip(440) };
}
