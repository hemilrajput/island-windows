using Island.Core.Geometry;

namespace Island.Core.Displays;

/// <summary>Runtime identity of a live surface. Never persisted and never derived from an HMONITOR.</summary>
public readonly record struct SurfaceId(Guid Value);

/// <summary>Persistent identity of saved display preferences.</summary>
public readonly record struct ProfileId(Guid Value);

/// <summary>
/// Opaque local hashes. The fingerprint covers one target path and model; Model alone detects
/// indistinguishable displays. A hint for recalling settings, not proof of ownership.
/// </summary>
public sealed record DisplayIdentity(string Fingerprint, string? Model);

public sealed record Surface(
    SurfaceId Id,
    ProfileId? Profile,
    PixelRect Bounds,
    PixelRect Work,
    int Dpi,
    bool Primary,
    bool IsClone,
    bool IdentityConfirmed,
    DisplayIdentity? Identity = null)
{
    /// <summary>Saving this display would be enough to recognise it reliably.</summary>
    public bool CanConfirm { get; init; }

    /// <summary>Clones and unrecognised displays can never show details, whatever their settings say.</summary>
    public bool MustBeGeneric => IsClone || !IdentityConfirmed || Profile is null;
}

/// <summary>A complete display snapshot tagged with the generation that requested it.</summary>
public sealed record Topology(long Generation, IReadOnlyList<Surface> Screens)
{
    public static Topology Empty { get; } = new(0, []);

    /// <summary>
    /// False when an active output could not be tied to a display. Geometry is usable, but any
    /// display might be mirrored, so none may show details.
    /// </summary>
    public bool Complete { get; init; } = true;
}

public interface IDisplayProbe
{
    ValueTask<Topology> ReadAsync(long generation, CancellationToken token);
}
