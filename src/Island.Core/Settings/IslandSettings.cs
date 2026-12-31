using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Weather;

namespace Island.Core.Settings;

public enum DisplayMode { All, Primary, Selected }

public enum RoutingMode { SourceFirst, ForegroundFirst, PrimaryOnly }

public enum MotionMode { System, Off }

public enum IslandTheme { System, Dark, Light }

/// <summary>Attached grows out of the top edge of the screen.</summary>
public enum IslandShape { Floating, Attached, TaskStrip }

/// <summary>
/// Frosted shows the desktop picture softly behind the island. Black makes it look like a part of the screen's frame.
/// </summary>
public enum IslandSurface { Solid, Frosted, Black }

public enum PrivacyLevel { Generic, Details }

public enum FullscreenMode { Hide, Show }

/// <summary>Immutable preferences. Keys, ranges and defaults are owned by SETTINGS.md.</summary>
public sealed record IslandSettings
{
    public const int CurrentSchema = 1;
    public const int MaximumProfiles = 64;

    /// <summary>Before the default settings, which use it.</summary>
    public static IReadOnlyList<string> UsualQuietApps { get; } = ["Slack"];

    public static IslandSettings Default { get; } = new();

    public DisplayMode DisplayMode { get; init; } = DisplayMode.All;

    public RoutingMode Routing { get; init; } = RoutingMode.SourceFirst;

    public bool SoundEnabled { get; init; }

    public bool LaunchAtSignIn { get; init; }

    /// <summary>The overview with the time, the battery and how busy the PC is. On from the start, because it names nothing.</summary>
    public bool Home { get; init; } = true;

    public bool NowPlaying { get; init; }

    /// <summary>Titles and covers also on displays that hide project names. Never on mirrored ones.</summary>
    public bool SongsEverywhere { get; init; }

    /// <summary>Asks a website for the words of the song on the Music page.</summary>
    public bool Lyrics { get; init; }

    /// <summary>The window with YouTube Music and Spotify.</summary>
    public bool MusicPlayer { get; init; }

    /// <summary>Keeps advertisements out of YouTube Music and the user's websites, with a program that Island downloads.</summary>
    public bool BlockAds { get; init; }

    public bool Microphone { get; init; }

    public bool SensorUse { get; init; }

    public bool QuickControls { get; init; }

    public bool Shelf { get; init; }

    public bool ClipboardHistory { get; init; }

    /// <summary>The timer and reminders.</summary>
    public bool Reminders { get; init; }

    public bool Calendar { get; init; }

    /// <summary>The list of things to do and the note.</summary>
    public bool Notes { get; init; }

    /// <summary>Screenshots, recordings and the colour picker.</summary>
    public bool Capture { get; init; }

    /// <summary>Shows what other apps tell Windows' notifications.</summary>
    public bool Notifications { get; init; }

    public const int MaximumQuietApps = 20, MaximumAppName = 60;

    /// <summary>Apps of which the island only says that they have something.</summary>
    public IReadOnlyList<string> NotificationsWithoutText { get; init; } = UsualQuietApps;

    public bool PresentationHidden { get; init; }

    public MotionMode Motion { get; init; } = MotionMode.System;

    /// <summary>The small island goes through what is going on, instead of showing only the most important.</summary>
    public bool TakeTurns { get; init; } = true;

    public IslandTheme Theme { get; init; } = IslandTheme.System;

    public IslandShape Shape { get; init; } = IslandShape.Floating;

    public IslandSurface Surface { get; init; } = IslandSurface.Solid;

    /// <summary>Half the default height, which makes the small island a pill.</summary>
    public const int RoundestCorner = 18;

    public int CornerRadiusDip { get; init; } = RoundestCorner;

    public int HoverOpenMs { get; init; } = 220;

    public int HoverCloseMs { get; init; } = 350;

    public ShortcutSettings Shortcuts { get; init; } = new();

    /// <summary>Some shortcuts belong to a feature and are free for other apps while it is off.</summary>
    public bool Uses(ShortcutAction action) => action switch
    {
        ShortcutAction.Microphone => Microphone,
        ShortcutAction.Screenshot or ShortcutAction.ColorPicker or ShortcutAction.Record => Capture,
        ShortcutAction.GameStrip => GameStrip != WidgetCorner.None,
        _ => true,
    };

    /// <summary>Null while the weather is off.</summary>
    public WeatherPlace? Weather { get; init; }

    /// <summary>Zones for the Time page, in the order they are shown.</summary>
    public IReadOnlyList<string> WorldClocks { get; init; } = [];

    /// <summary>Puts the Home page on the desktop as well.</summary>
    public WidgetCorner DesktopWidget { get; init; }

    /// <summary>Shows how busy the PC is over full-screen apps.</summary>
    public WidgetCorner GameStrip { get; init; }

    /// <summary>Addresses of websites on the Home page, in the order they are shown.</summary>
    public IReadOnlyList<string> Sites { get; init; } = [];

    public DisplayDefaults Defaults { get; init; } = new();

    public IntegrationSettings Integrations { get; init; } = new();

    public IReadOnlyList<DisplayProfile> Profiles { get; init; } = [];
}

/// <summary>Values are the native registration IDs.</summary>
public enum ShortcutAction { Tasks = 1, Presentation = 2, Microphone = 3, Screenshot = 4, ColorPicker = 5, Record = 6, GameStrip = 7 }

/// <summary>Null disables a binding.</summary>
public sealed record ShortcutSettings
{
    public Chord? this[ShortcutAction action] => action switch
    {
        ShortcutAction.Tasks => Tasks,
        ShortcutAction.Presentation => Presentation,
        ShortcutAction.Screenshot => Screenshot,
        ShortcutAction.ColorPicker => ColorPicker,
        ShortcutAction.Record => Record,
        ShortcutAction.GameStrip => GameStrip,
        _ => Microphone,
    };

    /// <summary>The other action that already uses a shortcut.</summary>
    public ShortcutAction? FindOther(ShortcutAction action, Chord? chord) =>
        chord is null ? null : Enum.GetValues<ShortcutAction>().Where(a => a != action && this[a] == chord)
            .Select(a => (ShortcutAction?)a).FirstOrDefault();

    /// <summary>Returns the same settings when another action already uses the shortcut.</summary>
    public ShortcutSettings With(ShortcutAction action, Chord? chord) =>
        FindOther(action, chord) is not null ? this : action switch
        {
            ShortcutAction.Tasks => this with { Tasks = chord },
            ShortcutAction.Presentation => this with { Presentation = chord },
            ShortcutAction.Screenshot => this with { Screenshot = chord },
            ShortcutAction.ColorPicker => this with { ColorPicker = chord },
            ShortcutAction.Record => this with { Record = chord },
            ShortcutAction.GameStrip => this with { GameStrip = chord },
            _ => this with { Microphone = chord },
        };

    public Chord? Tasks { get; init; } = new(ChordModifiers.Ctrl | ChordModifiers.Alt, 'I');

    public Chord? Presentation { get; init; } =
        new(ChordModifiers.Ctrl | ChordModifiers.Alt | ChordModifiers.Shift, 'I');

    /// <summary>Works only while the microphone control is on.</summary>
    public Chord? Microphone { get; init; } = new(ChordModifiers.Ctrl | ChordModifiers.Alt, 'M');

    /// <summary>These three work only while screenshots are on.</summary>
    public Chord? Screenshot { get; init; } = new(ChordModifiers.Ctrl | ChordModifiers.Alt | ChordModifiers.Shift, 'S');

    public Chord? ColorPicker { get; init; } = new(ChordModifiers.Ctrl | ChordModifiers.Alt | ChordModifiers.Shift, 'C');

    /// <summary>Starts a recording, and stops it.</summary>
    public Chord? Record { get; init; } = new(ChordModifiers.Ctrl | ChordModifiers.Alt | ChordModifiers.Shift, 'R');

    /// <summary>Hides the strip over full-screen apps, and shows it again.</summary>
    public Chord? GameStrip { get; init; } = new(ChordModifiers.Ctrl | ChordModifiers.Alt | ChordModifiers.Shift, 'G');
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
