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
}
