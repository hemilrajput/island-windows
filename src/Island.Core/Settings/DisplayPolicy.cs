using Island.Core.Displays;
using Island.Core.Geometry;

namespace Island.Core.Settings;

/// <summary>Why a display only shows counts. None means project details are allowed.</summary>
public enum PrivacyReason { None, Unsaved, CountsOnly, Mirrored, Unverified }

/// <summary>Settings resolved for one live surface. Runtime hiding is applied separately.</summary>
public sealed record EffectiveDisplay(bool Enabled, PanelSpec Compact, PrivacyReason Reason, FullscreenMode Fullscreen)
{
    public PrivacyLevel Privacy => Reason == PrivacyReason.None ? PrivacyLevel.Details : PrivacyLevel.Generic;

    /// <summary>The small island while something is going on. A little wider, so the signs of it fit.</summary>
    public PanelSpec Active => Compact with { Width = new Dip(Math.Min(Compact.Width.Value + 48, PanelSpec.Expanded.Width.Value)) };

    /// <summary>Only a sign, next to a clock that is not the island's.</summary>
    public PanelSpec Quiet => Compact with { Width = new Dip(40) };

    /// <summary>The open card. Its content decides the height, which differs between pages and displays.</summary>
    public PanelSpec Expanded(Dip height) => Largest with { Height = new Dip(Math.Min(height.Value, Largest.Height.Value)) };

    /// <summary>Room for every page, so the window never changes size between them.</summary>
    public PanelSpec Largest => Compact with
    {
        Width = PanelSpec.Expanded.Width, Height = PanelSpec.Expanded.Height,
        RestHeight = Compact.Height, RoomHeight = PanelSpec.Expanded.Height,
    };

    /// <summary>The open card while a website fills it. It gets the width it needs, and all the height there is.</summary>
    public PanelSpec Site(Dip width) => Largest with { Width = new Dip(Math.Max(width.Value + AroundPage, Largest.Width.Value)) };

    /// <summary>The margins and the border left and right of a page.</summary>
    private const int AroundPage = 32;

    /// <summary>
    /// Where a window goes when the island has no card for it, as with the task strip: next to it on the side where the card opens, and never larger
    /// than the room there. Null when the display has no room for an island.
    /// </summary>
    public PixelRect? Beside(PixelRect work, int dpi, Dip width, Dip height)
    {
        const int Gap = 8;
        int start = (Compact.Attached ? 0 : Compact.TopGap.Value) + (Compact.OnSide ? Active.Width.Value : Compact.Height.Value) + Gap;
        long room = ((Compact.OnSide ? work.Width : work.Height) * Dip.BaseDpi / dpi) - start - Gap;
        int fits = (int)Math.Max(1, room);
        return PlacementPolicy.CalculateBounds(work, dpi, Compact with
        {
            Attached = false,
            TopGap = new Dip(start),
            Width = new Dip(Compact.OnSide ? Math.Min(width.Value, fits) : width.Value),
            Height = new Dip(Compact.OnSide ? height.Value : Math.Min(height.Value, fits)),
            RestHeight = Compact.Height,
        });
    }

    public PanelSpec Banner => Compact with { Width = new Dip(360), Height = new Dip(64), RestHeight = Compact.Height };

    /// <summary>Low enough for the taskbar.</summary>
    public PanelSpec LowBanner => Banner with { Height = new Dip(40) };

    /// <summary>How round the drawn shape is.</summary>
    public Dip CornerRadius { get; init; } = new(IslandSettings.RoundestCorner);
}

public static class DisplayPolicy
{
    /// <summary>
    /// Links saved profiles to surfaces. A fingerprint seen twice matches nothing. When two connected
    /// displays share a model, swapping ports could swap their paths, so the layout is
    /// restored but the identity stays unconfirmed and therefore generic.
    /// </summary>
    public static Topology MatchProfiles(Topology topology, IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(settings);
        return topology with { Screens = [.. topology.Screens.Select(Match)] };

        Surface Match(Surface surface)
        {
            DisplayIdentity? identity = surface.IsClone ? null : surface.Identity;
            DisplayProfile? profile = identity is null
                || topology.Screens.Count(s => s.Identity?.Fingerprint == identity.Fingerprint) != 1
                    ? null
                    : settings.Profiles.FirstOrDefault(p => p.Fingerprint == identity.Fingerprint);
            bool distinct = topology.Complete && identity?.Model is not null
                && topology.Screens.Count(s => s.Identity?.Fingerprint == identity.Fingerprint) == 1
                && topology.Screens.Count(s => s.Identity?.Model == identity.Model) == 1;
            return surface with
            {
                Profile = profile?.Id, IdentityConfirmed = distinct && profile is not null, CanConfirm = distinct,
            };
        }
    }

    /// <summary>Expects a surface returned by <see cref="MatchProfiles"/>.</summary>
    public static EffectiveDisplay Resolve(Surface surface, IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(settings);
        DisplayProfile? profile = surface.Profile is { } id ? settings.Profiles.FirstOrDefault(p => p.Id == id) : null;
        DisplayDefaults d = settings.Defaults;
        DisplayOverrides o = profile?.Overrides ?? new DisplayOverrides();
        bool enabled = profile?.Enabled != false && settings.DisplayMode switch
        {
            DisplayMode.All => true,
            DisplayMode.Primary => surface.Primary,
            _ => profile is not null,
        };
        // The strip gets its own starting position. Explicit profile choices and customised defaults win.
        bool strip = settings.Shape == IslandShape.TaskStrip;
        bool startAtRight = strip && o.Anchor is null && o.OffsetXDip is null
            && d is { Anchor: PanelAnchor.Center, OffsetXDip: 0 };
        var compact = new PanelSpec(
            new Dip(o.CompactWidthDip ?? d.CompactWidthDip), new Dip(o.CompactHeightDip ?? d.CompactHeightDip),
            startAtRight ? PanelAnchor.Right : o.Anchor ?? d.Anchor,
            new Dip(startAtRight ? -160 : o.OffsetXDip ?? d.OffsetXDip), new Dip(o.TopGapDip ?? d.TopGapDip))
        {
            Attached = settings.Shape == IslandShape.Attached,
            InTaskbar = settings.Shape == IslandShape.Taskbar,
        };
        return new EffectiveDisplay(
            enabled, compact,
            surface.IsClone ? PrivacyReason.Mirrored
                : !surface.MustBeGeneric
                    ? o.Privacy == PrivacyLevel.Details ? PrivacyReason.None : PrivacyReason.CountsOnly
                : surface.Profile is null && surface.CanConfirm ? PrivacyReason.Unsaved
                : PrivacyReason.Unverified,
            o.Fullscreen ?? d.Fullscreen)
        {
            CornerRadius = new Dip(strip ? 6 : settings.CornerRadiusDip),
        };
    }
}

public static class WindowPrivacy
{
    /// <summary>Details need every display the window touches to allow them.</summary>
    public static PrivacyLevel Resolve(PixelRect window, Topology topology, IslandSettings settings) =>
        Explain(window, topology, settings) == PrivacyReason.None ? PrivacyLevel.Details : PrivacyLevel.Generic;

    /// <summary>The first restriction among the displays the window touches.</summary>
    public static PrivacyReason Explain(PixelRect window, Topology topology, IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(topology);
        Surface[] touched = [.. topology.Screens.Where(s =>
            window.Left < s.Bounds.Right && window.Right > s.Bounds.Left
            && window.Top < s.Bounds.Bottom && window.Bottom > s.Bounds.Top)];
        return touched.Length == 0 ? PrivacyReason.Unverified
            : touched.Select(s => DisplayPolicy.Resolve(s, settings).Reason)
                .FirstOrDefault(r => r != PrivacyReason.None, PrivacyReason.None);
    }

    /// <summary>
    /// A display that may show details right now, other than the one asking. Check again when it is used.
    /// </summary>
    public static Surface? FindPersonal(Topology topology, IslandSettings settings, SurfaceId? asking)
    {
        ArgumentNullException.ThrowIfNull(topology);
        return topology.Screens
            .Where(s => s.Id != asking && DisplayPolicy.Resolve(s, settings) is { Enabled: true, Reason: PrivacyReason.None })
            .OrderByDescending(s => s.Primary).FirstOrDefault();
    }
}
