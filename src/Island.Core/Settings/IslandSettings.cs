using Island.Core.Displays;
using Island.Core.Geometry;

namespace Island.Core.Settings;

public enum DisplayMode { All, Primary, Selected }

public enum RoutingMode { SourceFirst, ForegroundFirst, PrimaryOnly }

public enum MotionMode { System, Off }

public enum IslandTheme { System, Dark, Light }

public enum PrivacyLevel { Generic, Details }

public enum FullscreenMode { Hide, Show }

/// <summary>Immutable preferences. Keys, ranges and defaults are owned by SETTINGS.md.</summary>
public sealed record IslandSettings
{
    public const int CurrentSchema = 1;
    public const int MaximumProfiles = 64;

    public static IslandSettings Default { get; } = new();

    public DisplayMode DisplayMode { get; init; } = DisplayMode.All;

    public RoutingMode Routing { get; init; } = RoutingMode.SourceFirst;

    public bool SoundEnabled { get; init; }

    public bool LaunchAtSignIn { get; init; }

    public bool PresentationHidden { get; init; }

    public MotionMode Motion { get; init; } = MotionMode.System;

    public IslandTheme Theme { get; init; } = IslandTheme.System;

    public int HoverOpenMs { get; init; } = 220;

    public int HoverCloseMs { get; init; } = 350;

    public ShortcutSettings Shortcuts { get; init; } = new();

    public DisplayDefaults Defaults { get; init; } = new();

    public IntegrationSettings Integrations { get; init; } = new();

    public IReadOnlyList<DisplayProfile> Profiles { get; init; } = [];
}

/// <summary>Null disables a binding.</summary>
public sealed record ShortcutSettings
{
    public Chord? Tasks { get; init; } = new(ChordModifiers.Ctrl | ChordModifiers.Alt, 'I');

    public Chord? Presentation { get; init; } =
        new(ChordModifiers.Ctrl | ChordModifiers.Alt | ChordModifiers.Shift, 'I');
}

public sealed record IntegrationSettings(bool BuildCli = false, bool Codex = false, bool ClaudeCode = false);

/// <summary>Privacy is absent on purpose: the global default is always generic.</summary>
public sealed record DisplayDefaults
{
    public PanelAnchor Anchor { get; init; } = PanelAnchor.Center;

    public int TopGapDip { get; init; } = 8;

    public int OffsetXDip { get; init; }

    public int CompactWidthDip { get; init; } = 168;

    public int CompactHeightDip { get; init; } = 36;

    public FullscreenMode Fullscreen { get; init; } = FullscreenMode.Hide;
}

/// <summary>Null means "use the default".</summary>
public sealed record DisplayOverrides
{
    public PanelAnchor? Anchor { get; init; }

    public int? TopGapDip { get; init; }

    public int? OffsetXDip { get; init; }

    public int? CompactWidthDip { get; init; }

    public int? CompactHeightDip { get; init; }

    public PrivacyLevel? Privacy { get; init; }

    public FullscreenMode? Fullscreen { get; init; }
}

public sealed record DisplayProfile(
    ProfileId Id, string Label, string Fingerprint, bool Enabled, DisplayOverrides Overrides);
