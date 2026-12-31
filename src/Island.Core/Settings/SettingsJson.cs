using System.Text.Json;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Media;
using Island.Core.Time;
using Island.Core.Weather;

namespace Island.Core.Settings;

public enum SettingsReadStatus { Valid, Invalid, FutureSchema }

/// <summary><see cref="Problem"/> names a key or rule and never echoes file content.</summary>
public sealed record SettingsReadResult(SettingsReadStatus Status, IslandSettings? Settings, string? Problem);

/// <summary>
/// Strict reader and writer for settings.json. Unknown keys are rejected; missing keys take
/// their safe default. schemaVersion is always required.
/// </summary>
public static class SettingsJson
{
    public const int MaximumBytes = 256 * 1024;
    private const int MaximumDepth = 8;

    public static SettingsReadResult Read(ReadOnlyMemory<byte> utf8)
    {
        if (utf8.Length > MaximumBytes)
        {
            return Invalid("File is larger than 256 KiB.");
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(
                utf8, new JsonDocumentOptions { MaxDepth = MaximumDepth, AllowDuplicateProperties = false });
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("schemaVersion", out JsonElement schema)
                || schema.ValueKind != JsonValueKind.Number
                || !schema.TryGetInt32(out int version) || version < 1)
            {
                return Invalid("schemaVersion must be a positive integer.");
            }

            // Later schemas may use rules this build cannot judge, so check the version first.
            return version > IslandSettings.CurrentSchema
                ? new SettingsReadResult(SettingsReadStatus.FutureSchema, null, "Written by a newer version.")
                : new SettingsReadResult(SettingsReadStatus.Valid, ReadRoot(document.RootElement), null);
        }
        catch (JsonException)
        {
            return Invalid("The file is not valid JSON for this schema.");
        }
        catch (SettingsFormatException error)
        {
            return Invalid(error.Message);
        }
    }

    public static byte[] Write(IslandSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("schemaVersion", IslandSettings.CurrentSchema);
            w.WriteString("displayMode", Name(settings.DisplayMode));
            w.WriteString("routing", Name(settings.Routing));
            w.WriteBoolean("soundEnabled", settings.SoundEnabled);
            w.WriteBoolean("launchAtSignIn", settings.LaunchAtSignIn);
            // Older versions reject keys they do not know, so write these only when used.
            foreach ((string key, bool on) in new[]
            {
                ("nowPlaying", settings.NowPlaying), ("songsEverywhere", settings.SongsEverywhere), ("musicPlayer", settings.MusicPlayer), ("blockAds", settings.BlockAds), ("lyrics", settings.Lyrics), ("microphone", settings.Microphone), ("sensorUse", settings.SensorUse),
                ("quickControls", settings.QuickControls), ("shelf", settings.Shelf), ("clipboardHistory", settings.ClipboardHistory),
                ("reminders", settings.Reminders), ("calendar", settings.Calendar), ("notes", settings.Notes), ("notifications", settings.Notifications), ("capture", settings.Capture),
            })
            {
                if (on)
                {
                    w.WriteBoolean(key, true);
                }
            }

            if (!settings.Home)
            {
                w.WriteBoolean("home", false); // As above.
            }

            if (!settings.TakeTurns)
            {
                w.WriteBoolean("takeTurns", false); // As above.
            }

            w.WriteBoolean("presentationHidden", settings.PresentationHidden);
            w.WriteString("motion", Name(settings.Motion));
            w.WriteString("theme", Name(settings.Theme));
            if (settings.Shape != IslandShape.Floating)
            {
                w.WriteString("shape", Name(settings.Shape)); // As above.
            }

            if (settings.Surface != IslandSurface.Solid)
            {
                w.WriteString("surface", Name(settings.Surface)); // As above.
            }

            if (settings.DesktopWidget != WidgetCorner.None)
            {
                w.WriteString("desktopWidget", Name(settings.DesktopWidget)); // As above.
            }

            if (settings.GameStrip != WidgetCorner.None)
            {
                w.WriteString("gameStrip", Name(settings.GameStrip)); // As above.
            }

            if (settings.CornerRadiusDip != IslandSettings.RoundestCorner)
            {
                w.WriteNumber("cornerRadiusDip", settings.CornerRadiusDip); // As above.
            }

            if (settings.Weather is { } place)
            {
                w.WriteStartObject("weather"); // As above.
                w.WriteString("name", place.Name);
                w.WriteNumber("latitude", place.Latitude);
                w.WriteNumber("longitude", place.Longitude);
                w.WriteEndObject();
            }

            if (settings.WorldClocks.Count > 0)
            {
                w.WriteStartArray("worldClocks"); // As above.
                foreach (string zone in settings.WorldClocks)
                {
                    w.WriteStringValue(zone);
                }

                w.WriteEndArray();
            }

            if (settings.Sites.Count > 0)
            {
                w.WriteStartArray("sites"); // As above.
                foreach (string site in settings.Sites)
                {
                    w.WriteStringValue(site);
                }

                w.WriteEndArray();
            }

            if (!settings.NotificationsWithoutText.SequenceEqual(IslandSettings.UsualQuietApps))
            {
                w.WriteStartArray("notificationsWithoutText"); // As above.
                foreach (string app in settings.NotificationsWithoutText)
                {
                    w.WriteStringValue(app);
                }

                w.WriteEndArray();
            }

            w.WriteNumber("hoverOpenMs", settings.HoverOpenMs);
            w.WriteNumber("hoverCloseMs", settings.HoverCloseMs);

            w.WriteStartObject("shortcuts");
            w.WriteString("tasks", settings.Shortcuts.Tasks?.ToString());
            w.WriteString("presentation", settings.Shortcuts.Presentation?.ToString());
            var usual = new ShortcutSettings();
            foreach ((string key, ShortcutAction action) in FeatureShortcuts)
            {
                if (settings.Uses(action) || settings.Shortcuts[action] != usual[action])
                {
                    w.WriteString(key, settings.Shortcuts[action]?.ToString());
                }
            }

            w.WriteEndObject();

            DisplayDefaults d = settings.Defaults;
            w.WriteStartObject("defaults");
            WriteLayout(w, d.Anchor, d.TopGapDip, d.OffsetXDip, d.CompactWidthDip, d.CompactHeightDip);
            w.WriteString("privacy", Name(PrivacyLevel.Generic));
            w.WriteString("fullscreen", Name(d.Fullscreen));
            w.WriteEndObject();

            w.WriteStartObject("integrations");
            w.WriteBoolean("buildCli", settings.Integrations.BuildCli);
            w.WriteBoolean("codex", settings.Integrations.Codex);
            w.WriteBoolean("claudeCode", settings.Integrations.ClaudeCode);
            w.WriteEndObject();

            w.WriteStartArray("profiles");
            foreach (DisplayProfile p in settings.Profiles)
            {
                w.WriteStartObject();
                w.WriteString("id", p.Id.Value);
                w.WriteString("label", p.Label);
                w.WriteString("fingerprint", p.Fingerprint);
                w.WriteBoolean("enabled", p.Enabled);
                w.WriteStartObject("overrides");
                DisplayOverrides o = p.Overrides;
                WriteLayout(w, o.Anchor, o.TopGapDip, o.OffsetXDip, o.CompactWidthDip, o.CompactHeightDip);
                if (o.Privacy is { } privacy)
                {
                    w.WriteString("privacy", Name(privacy));
                }

                if (o.Fullscreen is { } fullscreen)
                {
                    w.WriteString("fullscreen", Name(fullscreen));
                }

                w.WriteEndObject();
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        return stream.ToArray();
    }

    private static IslandSettings ReadRoot(JsonElement root)
    {
        var d = IslandSettings.Default;
        var o = new ObjectReader(root, string.Empty);
        _ = o.Take("schemaVersion");
        var settings = new IslandSettings
        {
            DisplayMode = o.Enum<DisplayMode>("displayMode") ?? d.DisplayMode,
            Routing = o.Enum<RoutingMode>("routing") ?? d.Routing,
            SoundEnabled = o.Bool("soundEnabled") ?? false,
            LaunchAtSignIn = o.Bool("launchAtSignIn") ?? false,
            Home = o.Bool("home") ?? true,
            TakeTurns = o.Bool("takeTurns") ?? true,
            NowPlaying = o.Bool("nowPlaying") ?? false,
            SongsEverywhere = o.Bool("songsEverywhere") ?? false,
            MusicPlayer = o.Bool("musicPlayer") ?? false,
            BlockAds = o.Bool("blockAds") ?? false,
            Lyrics = o.Bool("lyrics") ?? false,
            Microphone = o.Bool("microphone") ?? false,
            SensorUse = o.Bool("sensorUse") ?? false,
            QuickControls = o.Bool("quickControls") ?? false,
            Shelf = o.Bool("shelf") ?? false,
            ClipboardHistory = o.Bool("clipboardHistory") ?? false,
            Reminders = o.Bool("reminders") ?? false,
            Calendar = o.Bool("calendar") ?? false,
            Notes = o.Bool("notes") ?? false,
            Notifications = o.Bool("notifications") ?? false,
            NotificationsWithoutText = ReadQuietApps(o.Take("notificationsWithoutText")),
            Capture = o.Bool("capture") ?? false,
            PresentationHidden = o.Bool("presentationHidden") ?? false,
            Motion = o.Enum<MotionMode>("motion") ?? d.Motion,
            Theme = o.Enum<IslandTheme>("theme") ?? d.Theme,
            Shape = o.Enum<IslandShape>("shape") ?? d.Shape,
            Surface = o.Enum<IslandSurface>("surface") ?? d.Surface,
            DesktopWidget = o.Enum<WidgetCorner>("desktopWidget") ?? d.DesktopWidget,
            GameStrip = o.Enum<WidgetCorner>("gameStrip") ?? d.GameStrip,
            CornerRadiusDip = o.Int("cornerRadiusDip", 0, IslandSettings.RoundestCorner) ?? d.CornerRadiusDip,
            Weather = o.Object("weather") is { } w ? ReadWeather(w) : null,
            WorldClocks = ReadWorldClocks(o.Take("worldClocks")),
            Sites = ReadSites(o.Take("sites")),
            HoverOpenMs = o.Int("hoverOpenMs", 100, 1500) ?? d.HoverOpenMs,
            HoverCloseMs = o.Int("hoverCloseMs", 100, 2000) ?? d.HoverCloseMs,
            Shortcuts = o.Object("shortcuts") is { } s ? ReadShortcuts(s) : d.Shortcuts,
            Defaults = o.Object("defaults") is { } f ? ReadDefaults(f) : d.Defaults,
            Integrations = o.Object("integrations") is { } i ? ReadIntegrations(i) : d.Integrations,
            Profiles = ReadProfiles(o.Take("profiles")),
        };
        o.RejectUnknown();
        return settings;
    }

    private static readonly (string Key, ShortcutAction Action)[] FeatureShortcuts =
    [
        ("microphone", ShortcutAction.Microphone), ("screenshot", ShortcutAction.Screenshot), ("colorPicker", ShortcutAction.ColorPicker),
        ("record", ShortcutAction.Record), ("gameStrip", ShortcutAction.GameStrip),
    ];

    private static ShortcutSettings ReadShortcuts(ObjectReader o)
    {
        var defaults = new ShortcutSettings();
        var result = new ShortcutSettings
        {
            Tasks = o.Chord("tasks", defaults.Tasks),
            Presentation = o.Chord("presentation", defaults.Presentation),
            Microphone = o.Chord("microphone", defaults.Microphone),
            Screenshot = o.Chord("screenshot", defaults.Screenshot),
            ColorPicker = o.Chord("colorPicker", defaults.ColorPicker),
            Record = o.Chord("record", defaults.Record),
            GameStrip = o.Chord("gameStrip", defaults.GameStrip),
        };
        o.RejectUnknown();
        foreach ((_, ShortcutAction action) in FeatureShortcuts)
        {
            if (ReferenceEquals(result[action], defaults[action]) && result.FindOther(action, result[action]) is not null)
            {
                result = result.With(action, null); // Files older than this action may already use its default.
            }
        }

        return Enum.GetValues<ShortcutAction>().Any(a => result.FindOther(a, result[a]) is not null)
            ? throw new SettingsFormatException("shortcuts must be distinct.")
            : result;
    }

    private static WeatherPlace ReadWeather(ObjectReader o)
    {
        var place = new WeatherPlace(o.Text("name", WeatherPlace.MaximumName), o.Number("latitude", 90), o.Number("longitude", 180));
        o.RejectUnknown();
        return place;
    }

    private static string[] ReadWorldClocks(JsonElement? value)
    {
        if (value is not { } array)
        {
            return [];
        }

        // Zones this PC does not know are left out where they are shown, because the file may come from another one.
        string[]? zones = array.ValueKind == JsonValueKind.Array && array.GetArrayLength() <= WorldClock.Maximum
            ? [.. array.EnumerateArray().Select(z => z.ValueKind == JsonValueKind.String ? z.GetString()! : string.Empty)] : null;
        return zones is not null && zones.Distinct(StringComparer.Ordinal).Count() == zones.Length
            && zones.All(z => SettingsEditor.IsPrintable(z, WorldClock.MaximumId))
                ? zones : throw new SettingsFormatException("worldClocks must be an array of at most 4 distinct time zones.");
    }

    private static IReadOnlyList<string> ReadQuietApps(JsonElement? value)
    {
        if (value is not { } array)
        {
            return IslandSettings.UsualQuietApps;
        }

        string[]? names = array.ValueKind == JsonValueKind.Array && array.GetArrayLength() <= IslandSettings.MaximumQuietApps
            ? [.. array.EnumerateArray().Select(n => n.ValueKind == JsonValueKind.String ? n.GetString()! : string.Empty)] : null;
        return names is not null && names.All(n => SettingsEditor.IsPrintable(n, IslandSettings.MaximumAppName))
            ? names : throw new SettingsFormatException("notificationsWithoutText must be an array of at most 20 app names.");
    }

    private static string[] ReadSites(JsonElement? value)
    {
        if (value is not { } array)
        {
            return [];
        }

        PlayerSite?[]? sites = array.ValueKind == JsonValueKind.Array && array.GetArrayLength() <= PlayerSite.MaximumOwn
            ? [.. array.EnumerateArray().Select(s => s.ValueKind == JsonValueKind.String ? PlayerSite.TryOwn(s.GetString()) : null)] : null;
        return sites is not null && !sites.Contains(null) && sites.Distinct().Count() == sites.Length
            ? [.. sites.Select(s => s!.Home.AbsoluteUri)]
            : throw new SettingsFormatException("sites must be an array of at most 6 distinct https addresses.");
    }

    private static DisplayDefaults ReadDefaults(ObjectReader o)
    {
        var d = new DisplayDefaults();
        DisplayOverrides v = ReadOverrides(o);
        if (v.Privacy == PrivacyLevel.Details)
        {
            throw new SettingsFormatException("defaults.privacy must be generic.");
        }

        return new DisplayDefaults
        {
            Anchor = v.Anchor ?? d.Anchor,
            TopGapDip = v.TopGapDip ?? d.TopGapDip,
            OffsetXDip = v.OffsetXDip ?? d.OffsetXDip,
            CompactWidthDip = v.CompactWidthDip ?? d.CompactWidthDip,
            CompactHeightDip = v.CompactHeightDip ?? d.CompactHeightDip,
            Fullscreen = v.Fullscreen ?? d.Fullscreen,
        };
    }

    private static IntegrationSettings ReadIntegrations(ObjectReader o)
    {
        var result = new IntegrationSettings(
            o.Bool("buildCli") ?? false, o.Bool("codex") ?? false, o.Bool("claudeCode") ?? false);
        o.RejectUnknown();
        return result;
    }

    private static DisplayOverrides ReadOverrides(ObjectReader o)
    {
        var result = new DisplayOverrides
        {
            Anchor = o.Enum<PanelAnchor>("anchor"),
            TopGapDip = o.Int("topGapDip", 8, 240),
            OffsetXDip = o.Int("offsetXDip", -4096, 4096),
            CompactWidthDip = o.Int("compactWidthDip", 120, 400),
            CompactHeightDip = o.Int("compactHeightDip", 32, 64),
            Privacy = o.Enum<PrivacyLevel>("privacy"),
            Fullscreen = o.Enum<FullscreenMode>("fullscreen"),
        };
        o.RejectUnknown();
        return result;
    }

    private static List<DisplayProfile> ReadProfiles(JsonElement? value)
    {
        var profiles = new List<DisplayProfile>();
        if (value is not { } array)
        {
            return profiles;
        }

        if (array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > IslandSettings.MaximumProfiles)
        {
            throw new SettingsFormatException("profiles must be an array of at most 64 entries.");
        }

        foreach (JsonElement item in array.EnumerateArray())
        {
            var o = new ObjectReader(item, "profiles.");
            if (!Guid.TryParseExact(o.Text("id", 36), "D", out Guid id) || id == Guid.Empty)
            {
                throw new SettingsFormatException("profiles.id must be a UUID.");
            }

            var profile = new DisplayProfile(
                new ProfileId(id), o.Text("label", 40), o.Text("fingerprint", 128),
                o.Bool("enabled") ?? throw new SettingsFormatException("profiles.enabled is required."),
                o.Object("overrides") is { } overrides ? ReadOverrides(overrides) : new DisplayOverrides());
            o.RejectUnknown();
            if (profiles.Exists(p => p.Id == profile.Id || p.Fingerprint == profile.Fingerprint))
            {
                throw new SettingsFormatException("profiles must have unique ids and fingerprints.");
            }

            profiles.Add(profile);
        }

        return profiles;
    }

    private static void WriteLayout(
        Utf8JsonWriter w, PanelAnchor? anchor, int? topGap, int? offset, int? width, int? height)
    {
        if (anchor is { } a)
        {
            w.WriteString("anchor", Name(a));
        }

        WriteInt(w, "topGapDip", topGap);
        WriteInt(w, "offsetXDip", offset);
        WriteInt(w, "compactWidthDip", width);
        WriteInt(w, "compactHeightDip", height);
    }

    private static void WriteInt(Utf8JsonWriter w, string key, int? value)
    {
        if (value is { } v)
        {
            w.WriteNumber(key, v);
        }
    }

    private static string Name<T>(T value) where T : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());

    private static SettingsReadResult Invalid(string problem) => new(SettingsReadStatus.Invalid, null, problem);

    private sealed class SettingsFormatException(string message) : Exception(message);

    /// <summary>Tracks consumed keys so anything unrecognised can be rejected.</summary>
    private sealed class ObjectReader
    {
        private readonly Dictionary<string, JsonElement> _values;
        private readonly string _path;

        public ObjectReader(JsonElement element, string path)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw new SettingsFormatException($"{path.TrimEnd('.')} must be an object.");
            }

            _path = path;
            _values = element.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
        }

        public JsonElement? Take(string key) => _values.Remove(key, out JsonElement value) ? value : null;

        public ObjectReader? Object(string key) =>
            Take(key) is { } value ? new ObjectReader(value, $"{_path}{key}.") : null;

        public bool? Bool(string key) => Take(key) is not { } value ? null : value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Bad(key, "must be true or false"),
        };

        public int? Int(string key, int minimum, int maximum) =>
            Take(key) is not { } value ? null
            : value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)
                && number >= minimum && number <= maximum ? number
            : throw Bad(key, $"must be an integer from {minimum} to {maximum}");

        /// <summary>From minus the limit to the limit.</summary>
        public double Number(string key, double limit) =>
            Take(key) is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out double number) && Math.Abs(number) <= limit
                ? number : throw Bad(key, $"must be a number from -{limit} to {limit}");

        public T? Enum<T>(string key) where T : struct, Enum
        {
            if (Take(key) is not { } value)
            {
                return null;
            }

            string? text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            foreach (T candidate in System.Enum.GetValues<T>())
            {
                if (Name(candidate) == text)
                {
                    return candidate;
                }
            }

            throw Bad(key, "has an unsupported value");
        }

        public string Text(string key, int maximum)
        {
            string? text = Take(key) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
            return SettingsEditor.IsPrintable(text, maximum)
                ? text!
                : throw Bad(key, $"must be 1 to {maximum} printable characters");
        }

        public Chord? Chord(string key, Chord? fallback)
        {
            if (Take(key) is not { } value)
            {
                return fallback;
            }

            if (value.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            return value.ValueKind == JsonValueKind.String && Settings.Chord.TryParse(value.GetString(), out Chord? chord)
                ? chord
                : throw Bad(key, "is not a supported shortcut");
        }

        public void RejectUnknown()
        {
            if (_values.Count > 0)
            {
                throw new SettingsFormatException($"{(_path.Length == 0 ? "settings" : _path.TrimEnd('.'))} has an unknown key.");
            }
        }

        private SettingsFormatException Bad(string key, string rule) => new($"{_path}{key} {rule}.");
    }
}
