using Island.Core.Displays;
using Island.Core.Settings;

namespace Island.Core.Alerts;

/// <summary>Eligible means enabled, present, visible and not suppressed at this moment.</summary>
public readonly record struct RoutingScreen(Surface Surface, bool Eligible, PrivacyLevel Privacy);

/// <summary>One consistent view of screens and context, read when a decision is made.</summary>
public sealed record RoutingSnapshot(
    IReadOnlyList<RoutingScreen> Screens, RoutingMode Mode, SurfaceId? Foreground, SurfaceId? Pointer,
    SurfaceId? Expanded, bool Suppressed);

/// <summary>Inline means the target already shows an open card, so no banner may cover it.</summary>
public sealed record RouteDecision(SurfaceId Target, PrivacyLevel Privacy, bool Inline);

public static class AlertRouter
{
    /// <summary>Returns null when the alert must stay silent. Order is owned by MULTI_MONITOR.md section 5.</summary>
    public static RouteDecision? Choose(SurfaceId? source, RoutingSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Suppressed)
        {
            return null;
        }

        (SurfaceId? first, SurfaceId? second) = snapshot.Mode == RoutingMode.ForegroundFirst
            ? (snapshot.Foreground, source)
            : (source, snapshot.Foreground);
        RoutingScreen? target = snapshot.Screens
            .Where(s => s.Eligible && (snapshot.Mode != RoutingMode.PrimaryOnly || s.Surface.Primary))
            .OrderBy(s => s.Surface.Id == first ? 0
                : s.Surface.Id == second ? 1
                : s.Surface.Id == snapshot.Pointer ? 2
                : s.Surface.Primary ? 3 : 4)
            .ThenBy(s => s.Surface.Bounds.Left).ThenBy(s => s.Surface.Bounds.Top).ThenBy(s => s.Surface.Id.Value)
            .Select(s => (RoutingScreen?)s)
            .FirstOrDefault();
        return target is { } t
            ? new RouteDecision(
                t.Surface.Id, t.Surface.MustBeGeneric ? PrivacyLevel.Generic : t.Privacy,
                t.Surface.Id == snapshot.Expanded)
            : null;
    }
}
