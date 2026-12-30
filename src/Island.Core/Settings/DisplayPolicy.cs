using Island.Core.Displays;
using Island.Core.Geometry;

namespace Island.Core.Settings;

/// <summary>Settings resolved for one live surface. Runtime hiding is applied separately.</summary>
public sealed record EffectiveDisplay(bool Enabled, PanelSpec Compact, PrivacyLevel Privacy, FullscreenMode Fullscreen)
{
    /// <summary>Counts need far less room than a task list.</summary>
    public PanelSpec Expanded(PrivacyLevel shown) => Compact with
    {
        Width = PanelSpec.Expanded.Width,
        Height = shown == PrivacyLevel.Details ? PanelSpec.Expanded.Height : PanelSpec.CountsHeight,
    };

    public PanelSpec Banner => Compact with { Width = new Dip(320), Height = new Dip(64) };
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
            bool confirmed = topology.Complete && profile is not null && identity!.Model is not null
                && topology.Screens.Count(s => s.Identity?.Model == identity.Model) == 1;
            return surface with { Profile = profile?.Id, IdentityConfirmed = confirmed };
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
        var compact = new PanelSpec(
            new Dip(o.CompactWidthDip ?? d.CompactWidthDip), new Dip(o.CompactHeightDip ?? d.CompactHeightDip),
            o.Anchor ?? d.Anchor, new Dip(o.OffsetXDip ?? d.OffsetXDip), new Dip(o.TopGapDip ?? d.TopGapDip));
        return new EffectiveDisplay(
            enabled, compact,
            surface.MustBeGeneric ? PrivacyLevel.Generic : o.Privacy ?? PrivacyLevel.Generic,
            o.Fullscreen ?? d.Fullscreen);
    }
}

public static class WindowPrivacy
{
    /// <summary>Details need every display the window touches to allow them.</summary>
    public static PrivacyLevel Resolve(PixelRect window, Topology topology, IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(topology);
        Surface[] touched = [.. topology.Screens.Where(s =>
            window.Left < s.Bounds.Right && window.Right > s.Bounds.Left
            && window.Top < s.Bounds.Bottom && window.Bottom > s.Bounds.Top)];
        return touched.Length > 0
            && touched.All(s => DisplayPolicy.Resolve(s, settings).Privacy == PrivacyLevel.Details)
                ? PrivacyLevel.Details
                : PrivacyLevel.Generic;
    }
}
