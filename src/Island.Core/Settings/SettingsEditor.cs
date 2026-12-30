using System.Globalization;
using System.Text;
using Island.Core.Displays;

namespace Island.Core.Settings;

/// <summary>Pure edits. Linking a profile to a display always starts from generic privacy.</summary>
public static class SettingsEditor
{
    public static bool IsPrintable(string? text, int maximum) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= maximum
        && text.EnumerateRunes().All(r => Rune.GetUnicodeCategory(r) is not (UnicodeCategory.Control
            or UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse
            or UnicodeCategory.OtherNotAssigned or UnicodeCategory.LineSeparator
            or UnicodeCategory.ParagraphSeparator));

    /// <summary>Returns the settings unchanged when the display already has a profile or the list is full.</summary>
    public static IslandSettings AddProfile(IslandSettings settings, DisplayIdentity display, ProfileId id, string label)
    {
        if (!IsPrintable(label, 40))
        {
            throw new ArgumentException("Labels need 1 to 40 printable characters.", nameof(label));
        }

        return settings.Profiles.Count >= IslandSettings.MaximumProfiles
            || settings.Profiles.Any(p => p.Id == id || p.Fingerprint == display.Fingerprint)
                ? settings
                : settings with
                {
                    Profiles = [.. settings.Profiles,
                        new DisplayProfile(id, label, display.Fingerprint, true, new DisplayOverrides())],
                };
    }

    /// <summary>Moves a saved profile to a display, replacing any profile that display had.</summary>
    public static IslandSettings AssignProfile(IslandSettings settings, ProfileId id, DisplayIdentity display) =>
        settings.Profiles.Any(p => p.Id == id)
            ? settings with
            {
                Profiles = [.. settings.Profiles
                    .Where(p => p.Id == id || p.Fingerprint != display.Fingerprint)
                    .Select(p => p.Id != id ? p : p with
                    {
                        Fingerprint = display.Fingerprint,
                        Overrides = p.Overrides with { Privacy = PrivacyLevel.Generic },
                    })],
            }
            : settings;

    public static IslandSettings UpdateProfile(
        IslandSettings settings, ProfileId id, Func<DisplayProfile, DisplayProfile> edit) =>
        settings with { Profiles = [.. settings.Profiles.Select(p => p.Id == id ? edit(p) : p)] };

    public static IslandSettings ForgetProfile(IslandSettings settings, ProfileId id) =>
        settings with { Profiles = [.. settings.Profiles.Where(p => p.Id != id)] };

    /// <summary>
    /// Shows project names on one display, after someone asked for it there. One that is new is saved at the same time.
    /// Null where that is not theirs to decide with one click: a mirrored display, or one Windows cannot tell apart.
    /// </summary>
    public static IslandSettings? ShowNames(IslandSettings settings, Surface screen, ProfileId id, string label)
    {
        IslandSettings saved = settings;
        ProfileId? profile = screen.Profile;
        switch (DisplayPolicy.Resolve(screen, settings).Reason)
        {
            case PrivacyReason.CountsOnly:
                break;
            case PrivacyReason.Unsaved when screen.Identity is { } identity:
                saved = AddProfile(settings, identity, id, label);
                profile = ReferenceEquals(saved, settings) ? null : id;
                break;
            default:
                return null;
        }

        return profile is { } known
            ? UpdateProfile(saved, known, p => p with { Overrides = p.Overrides with { Privacy = PrivacyLevel.Details } }) : null;
    }

    /// <summary>Clears geometry only. Privacy, fullscreen and enabled choices survive.</summary>
    public static IslandSettings ResetLayout(IslandSettings settings) => settings with
    {
        Defaults = new DisplayDefaults { Fullscreen = settings.Defaults.Fullscreen },
        Profiles = [.. settings.Profiles.Select(p => p with
        {
            Overrides = new DisplayOverrides
            {
                Privacy = p.Overrides.Privacy, Fullscreen = p.Overrides.Fullscreen,
            },
        })],
    };

    /// <summary>Undoes geometry edits only, so a privacy change made since then is never reverted.</summary>
    public static IslandSettings RestoreLayout(IslandSettings settings, IslandSettings previous) => settings with
    {
        Defaults = previous.Defaults with { Fullscreen = settings.Defaults.Fullscreen },
        Profiles = [.. settings.Profiles.Select(p =>
            previous.Profiles.FirstOrDefault(old => old.Id == p.Id) is not { } old ? p : p with
            {
                Overrides = old.Overrides with
                {
                    Privacy = p.Overrides.Privacy, Fullscreen = p.Overrides.Fullscreen,
                },
            })],
    };

    /// <summary>Applied to a restored backup, whose privacy choices may be out of date.</summary>
    public static IslandSettings Restrict(IslandSettings settings) => settings with
    {
        Integrations = new IntegrationSettings(),
        Profiles = [.. settings.Profiles.Select(p => p with
        {
            Overrides = p.Overrides with { Privacy = PrivacyLevel.Generic },
        })],
    };
}
