using System.Text;
using Island.Core.Geometry;
using Island.Core.Settings;

namespace Island.Core.Tests.Settings;

public class SettingsJsonTests
{
    [Fact]
    public void Documented_example_round_trips()
    {
        IslandSettings settings = Valid(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "settings-v1.json")));

        Assert.Equal(["Laptop", "Desk monitor"], settings.Profiles.Select(p => p.Label));
        Assert.Equal(PrivacyLevel.Details, settings.Profiles[0].Overrides.Privacy);
        Assert.Equal(PanelAnchor.Right, settings.Profiles[1].Overrides.Anchor);
        Assert.Equal("Ctrl+Alt+Shift+I", settings.Shortcuts.Presentation!.ToString());

        byte[] written = SettingsJson.Write(settings);
        Assert.Equal(written, SettingsJson.Write(SettingsJson.Read(written).Settings!));
        Assert.Equal(settings.Profiles, SettingsJson.Read(written).Settings!.Profiles);
    }

    [Fact]
    public void Missing_keys_use_safe_defaults()
    {
        IslandSettings settings = Valid("""{"schemaVersion":1}""");
        Assert.Equal(SettingsJson.Write(IslandSettings.Default), SettingsJson.Write(settings));
        Assert.Null(Valid("""{"schemaVersion":1,"shortcuts":{"tasks":null}}""").Shortcuts.Tasks);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"schemaVersion":0}""")]
    [InlineData("""{"schemaVersion":"1"}""")]
    [InlineData("""{"schemaVersion":1,"theme":"dark","theme":"light"}""")]
    [InlineData("""{"schemaVersion":1,"surprise":true}""")]
    [InlineData("""{"schemaVersion":1,"displayMode":"everything"}""")]
    [InlineData("""{"schemaVersion":1,"displayMode":1}""")]
    [InlineData("""{"schemaVersion":1,"displayMode":"All"}""")]
    [InlineData("""{"schemaVersion":1,"soundEnabled":"yes"}""")]
    [InlineData("""{"schemaVersion":1,"hoverOpenMs":99}""")]
    [InlineData("""{"schemaVersion":1,"hoverOpenMs":220.5}""")]
    [InlineData("""{"schemaVersion":1,"defaults":{"privacy":"details"}}""")]
    [InlineData("""{"schemaVersion":1,"defaults":{"offsetXDip":4097}}""")]
    [InlineData("""{"schemaVersion":1,"shortcuts":{"tasks":"I"}}""")]
    [InlineData("""{"schemaVersion":1,"shortcuts":{"tasks":"Ctrl+Alt+Shift+I"}}""")]
    [InlineData("""{"schemaVersion":1,"integrations":{"codex":1}}""")]
    [InlineData("""{"schemaVersion":1,"profiles":[{"id":"x","label":"a","fingerprint":"b","enabled":true}]}""")]
    [InlineData("""{"schemaVersion":1,"a":{"a":{"a":{"a":{"a":{"a":{"a":{"a":1}}}}}}}}""")]
    public void Rejects(string json) => Assert.Equal(SettingsReadStatus.Invalid, Read(json).Status);

    [Fact]
    public void Rejects_conflicting_profiles_and_bad_labels()
    {
        const string A = "9d8b5747-146e-4a05-badb-806a080711e2", B = "3f4b08bf-80e8-4f2f-ad2b-2ea0b7714624";
        Assert.Equal(SettingsReadStatus.Valid, Profiles(P(A, "x", "f1"), P(B, "y", "f2")));
        Assert.Equal(SettingsReadStatus.Invalid, Profiles(P(A, "x", "f1"), P(A, "y", "f2")));
        Assert.Equal(SettingsReadStatus.Invalid, Profiles(P(A, "x", "f1"), P(B, "y", "f1")));
        Assert.Equal(SettingsReadStatus.Invalid, Profiles(P(A, "x\\u0007", "f1")));
        Assert.Equal(SettingsReadStatus.Invalid, Profiles(P(A, new string('x', 41), "f1")));

        static string P(string id, string label, string fingerprint) =>
            $$"""{"id":"{{id}}","label":"{{label}}","fingerprint":"{{fingerprint}}","enabled":true}""";
        static SettingsReadStatus Profiles(params string[] profiles) =>
            Read($$"""{"schemaVersion":1,"profiles":[{{string.Join(',', profiles)}}]}""").Status;
    }

    [Fact]
    public void Newer_schema_is_reported_before_its_keys_are_judged() =>
        Assert.Equal(SettingsReadStatus.FutureSchema, Read("""{"schemaVersion":2,"unknown":[]}""").Status);

    [Fact]
    public void Oversized_input_is_rejected() =>
        Assert.Equal(SettingsReadStatus.Invalid, Read("""{"schemaVersion":1}""" + new string(' ', SettingsJson.MaximumBytes)).Status);

    [Theory]
    [InlineData("Ctrl+Alt+I", true)]
    [InlineData("Win+Shift+F24", true)]
    [InlineData("Ctrl+Alt+F1", true)]
    [InlineData("Ctrl+Alt+F25", false)]
    [InlineData("Ctrl+Alt+F0", false)]
    [InlineData("Ctrl+I", false)]
    [InlineData("Ctrl+Ctrl+I", false)]
    [InlineData("Ctrl+Alt+i", false)]
    [InlineData("Ctrl+Alt+", false)]
    public void Chord_parsing(string text, bool valid)
    {
        Assert.Equal(valid, Chord.TryParse(text, out Chord? chord));
        Assert.True(!valid || Chord.TryParse(chord!.ToString(), out Chord? again) && again == chord);
    }

    private static SettingsReadResult Read(string json) => SettingsJson.Read(Encoding.UTF8.GetBytes(json));

    private static IslandSettings Valid(string json)
    {
        SettingsReadResult result = Read(json);
        Assert.True(result.Status == SettingsReadStatus.Valid, result.Problem);
        return result.Settings!;
    }

    [Fact]
    public void World_clocks_of_older_versions_are_dropped_without_a_fuss()
    {
        SettingsReadResult read = Read("""{"schemaVersion":1,"notes":true,"worldClocks":["Asia/Tokyo"]}""");
        Assert.True(read.Settings!.Notes);
        Assert.DoesNotContain("worldClocks", System.Text.Encoding.UTF8.GetString(SettingsJson.Write(read.Settings)));
    }

    [Fact]
    public void Notifications_are_off_and_keep_back_what_slack_says()
    {
        Assert.False(IslandSettings.Default.Notifications);
        Assert.Equal(["Slack"], IslandSettings.Default.NotificationsWithoutText);
        Assert.Equal(["Slack"], Read("""{"schemaVersion":1,"notifications":true}""").Settings!.NotificationsWithoutText);
        string plain = System.Text.Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default));
        Assert.DoesNotContain("notifications", plain);
        IslandSettings changed = SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { Notifications = true, NotificationsWithoutText = ["Slack", "Team Chat"] })).Settings!;
        Assert.True(changed.Notifications);
        Assert.Equal(["Slack", "Team Chat"], changed.NotificationsWithoutText);
        Assert.Empty(SettingsJson.Read(SettingsJson.Write(changed with { NotificationsWithoutText = [] })).Settings!.NotificationsWithoutText);
        Assert.Equal(SettingsReadStatus.Invalid, Read("""{"schemaVersion":1,"notificationsWithoutText":"Slack"}""").Status);
        Assert.Equal(SettingsReadStatus.Invalid, Read("""{"schemaVersion":1,"notificationsWithoutText":[" "]}""").Status);
    }

    [Fact]
    public void Now_playing_is_off_by_default_and_written_only_when_used()
    {
        Assert.False(IslandSettings.Default.NowPlaying);
        Assert.DoesNotContain("nowPlaying", System.Text.Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        Assert.True(SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { NowPlaying = true })).Settings!.NowPlaying);
    }

    [Theory]
    [InlineData(ChordModifiers.Ctrl | ChordModifiers.Alt, 'K', "Ctrl+Alt+K")]
    [InlineData(ChordModifiers.Shift | ChordModifiers.Win, 0x87, "Shift+Win+F24")]
    [InlineData(ChordModifiers.Ctrl, 'K', null)] // Would take over an ordinary app shortcut.
    [InlineData(ChordModifiers.Ctrl | ChordModifiers.Alt, 0x2E, null)] // Delete.
    [InlineData(ChordModifiers.Ctrl | ChordModifiers.Alt, 0x88, null)] // Past F24.
    public void Pressed_keys_follow_the_same_rules_as_written_ones(ChordModifiers modifiers, int key, string? expected)
    {
        Assert.Equal(expected is not null, Chord.TryCreate(modifiers, key, out Chord? chord));
        Assert.Equal(expected, chord?.ToString());
    }

    [Fact]
    public void Two_actions_cannot_share_a_shortcut_but_both_can_be_off()
    {
        var shortcuts = new ShortcutSettings();
        Assert.Equal(ShortcutAction.Tasks, shortcuts.FindOther(ShortcutAction.Presentation, shortcuts.Tasks));
        Assert.Same(shortcuts, shortcuts.With(ShortcutAction.Presentation, shortcuts.Tasks));
        ShortcutSettings off = shortcuts.With(ShortcutAction.Presentation, null).With(ShortcutAction.Tasks, null);
        Assert.Equal((null, null), (off.Tasks, off.Presentation));
        Assert.Equal(off, SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { Shortcuts = off })).Settings!.Shortcuts);
    }

    [Fact]
    public void Microphone_shortcut_never_makes_older_settings_invalid()
    {
        string untouched = System.Text.Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default));
        Assert.DoesNotContain("microphone", untouched);
        Assert.DoesNotContain("sensorUse", untouched);
        Assert.DoesNotContain("quickControls", untouched);
        Assert.DoesNotContain("home", untouched);
        Assert.True(Valid("""{"schemaVersion":1}""").Home); // On from the start.
        Assert.False(SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { Home = false })).Settings!.Home);
        Assert.All(new[] { "shelf", "clipboardHistory", "reminders", "calendar" }, k => Assert.DoesNotContain(k, untouched));
        IslandSettings personal = IslandSettings.Default with { Shelf = true, ClipboardHistory = true, Reminders = true, Calendar = true };
        IslandSettings kept = SettingsJson.Read(SettingsJson.Write(personal)).Settings!;
        Assert.True(kept is { Shelf: true, ClipboardHistory: true, Reminders: true, Calendar: true });
        Assert.DoesNotContain("shape", untouched);
        Assert.DoesNotContain("surface", untouched);
        IslandSettings looks = IslandSettings.Default with { Shape = IslandShape.Attached, Surface = IslandSurface.Frosted };
        IslandSettings restored = SettingsJson.Read(SettingsJson.Write(looks)).Settings!;
        Assert.Equal((looks.Shape, looks.Surface), (restored.Shape, restored.Surface));
        Assert.Equal(IslandSurface.Black, Valid("""{"schemaVersion":1,"surface":"black"}""").Surface);
        Assert.True(SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { QuickControls = true })).Settings!.QuickControls);
        Assert.True(SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { SensorUse = true })).Settings!.SensorUse);
        ShortcutSettings older = Valid("""{"schemaVersion":1,"shortcuts":{"tasks":"Ctrl+Alt+M"}}""").Shortcuts;
        Assert.Equal("Ctrl+Alt+M", older.Tasks!.ToString());
        Assert.Null(older.Microphone);
        ShortcutSettings clash = Valid("{\"schemaVersion\":1,\"shortcuts\":{\"presentation\":\"Ctrl+Alt+Shift+S\"}}").Shortcuts;
        Assert.Null(clash.Screenshot);
        Assert.Equal("Ctrl+Alt+Shift+C", clash.ColorPicker!.ToString());
        Assert.DoesNotContain("screenshot", untouched);
        Assert.Equal("Ctrl+Alt+Shift+R", clash.Record!.ToString());
        Assert.Null(Valid("""{"schemaVersion":1,"shortcuts":{"record":null}}""").Shortcuts.Record);
        Assert.True((IslandSettings.Default with { Capture = true }).Uses(ShortcutAction.Record) && !IslandSettings.Default.Uses(ShortcutAction.Record));
        foreach (ShortcutSettings shortcuts in new[] { clash, new(), new ShortcutSettings().With(ShortcutAction.ColorPicker, null).With(ShortcutAction.Record, clash.Screenshot) })
        {
            IslandSettings settings = IslandSettings.Default with { Capture = shortcuts != clash, Shortcuts = shortcuts };
            IslandSettings read = SettingsJson.Read(SettingsJson.Write(settings)).Settings!;
            Assert.Equal((settings.Capture, shortcuts), (read.Capture, read.Shortcuts));
        }

        foreach (ShortcutSettings shortcuts in new[] { older, new(), new ShortcutSettings().With(ShortcutAction.Microphone, null) })
        {
            foreach (bool on in new[] { false, true })
            {
                IslandSettings settings = IslandSettings.Default with { Microphone = on, Shortcuts = shortcuts };
                IslandSettings read = SettingsJson.Read(SettingsJson.Write(settings)).Settings!;
                Assert.Equal((on, shortcuts), (read.Microphone, read.Shortcuts));
            }
        }

        Assert.Equal(SettingsReadStatus.Invalid, SettingsJson.Read(System.Text.Encoding.UTF8.GetBytes(
            """{"schemaVersion":1,"shortcuts":{"tasks":"Ctrl+Alt+K","microphone":"Ctrl+Alt+K"}}""")).Status);
    }
}
