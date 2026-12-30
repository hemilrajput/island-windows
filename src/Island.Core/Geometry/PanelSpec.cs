namespace Island.Core.Geometry;

public enum PanelAnchor
{
    Left,
    Center,
    Right,
}

/// <summary>Requested panel layout. All lengths are DIPs; a positive offset always moves right.</summary>
public sealed record PanelSpec(Dip Width, Dip Height, PanelAnchor Anchor, Dip OffsetX, Dip TopGap)
{
    /// <summary>Touches the top edge, so the top gap does not apply.</summary>
    public bool Attached { get; init; }

    public static PanelSpec Compact { get; } =
        new(new Dip(168), new Dip(36), PanelAnchor.Center, new Dip(0), new Dip(8));

    public static PanelSpec Expanded { get; } = Compact with { Width = new Dip(380), Height = new Dip(320) };

    /// <summary>Card height when it only shows counts, the reason and the settings button.</summary>
    public static Dip CountsHeight { get; } = new(176);

    /// <summary>Card height with volume, brightness and the switches.</summary>
    public static Dip ControlsHeight { get; } = new(264);
}
