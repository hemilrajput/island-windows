using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Core.Tests.Displays;

namespace Island.Core.Tests.Settings;

public class DisplayPolicyTests
{
    private static readonly DisplayIdentity LaptopIdentity = new("laptop", "model-a");
    private static readonly DisplayIdentity DeskIdentity = new("desk", "model-b");
    private static readonly Surface Laptop = FakeDisplayFeed.Laptop with { Identity = LaptopIdentity };
    private static readonly Surface Desk = FakeDisplayFeed.Left with { Identity = DeskIdentity };
    private static readonly ProfileId LaptopId = new(Guid.NewGuid());
    private static readonly ProfileId DeskId = new(Guid.NewGuid());

    private static readonly IslandSettings Saved = IslandSettings.Default with
    {
        Profiles =
        [
            new(LaptopId, "Laptop", "laptop", true, new() { Privacy = PrivacyLevel.Details }),
            new(DeskId, "Desk", "desk", true, new()
            {
                Anchor = PanelAnchor.Right, TopGapDip = 12, OffsetXDip = -24, CompactWidthDip = 192,
                Privacy = PrivacyLevel.Details,
            }),
        ],
    };

    [Fact]
    public void Fixed_strip_uses_its_own_defaults_without_rewriting_the_notch_or_saved_placements()
    {
        IslandSettings strip = Saved with { Shape = IslandShape.TaskStrip };
        IslandSettings loaded = SettingsJson.Read(SettingsJson.Write(strip)).Settings!;
        Assert.Equal(IslandShape.TaskStrip, loaded.Shape);
        Topology matched = Match(loaded, Laptop, Desk);
        EffectiveDisplay first = DisplayPolicy.Resolve(matched.Screens[0], loaded);
        Assert.Equal(new Dip(6), first.CornerRadius);
        Assert.Equal(PanelSpec.Compact with { Anchor = PanelAnchor.Right, OffsetX = new Dip(-160) }, first.Compact);
        Assert.Equal(new PixelRect(1584, 8, 1752, 44),
            PlacementPolicy.CalculateBounds(new PixelRect(0, 0, 1920, 1080), 96, first.Compact));
        Assert.Equal(new PixelRect(-504, 12, -252, 66),
            PlacementPolicy.CalculateBounds(new PixelRect(-2560, 0, 0, 1440), 144, first.Compact));
        Assert.Equal(DisplayPolicy.Resolve(matched.Screens[1], Saved).Compact,
            DisplayPolicy.Resolve(matched.Screens[1], loaded).Compact);
        Assert.Equal(PanelSpec.Compact with { Attached = true },
            DisplayPolicy.Resolve(matched.Screens[0], loaded with { Shape = IslandShape.Attached }).Compact);
        IslandSettings custom = strip with { Defaults = new() { Anchor = PanelAnchor.Left, OffsetXDip = 24 } };
        Assert.Equal(PanelSpec.Compact with { Anchor = PanelAnchor.Left, OffsetX = new Dip(24) },
            DisplayPolicy.Resolve(matched.Screens[0], custom).Compact);
    }

    [Fact]
    public void Matched_profiles_apply_and_reproduce_the_documented_position()
    {
        Topology matched = Match(Saved, Laptop, Desk);
        EffectiveDisplay desk = DisplayPolicy.Resolve(matched.Screens[1], Saved);

        Assert.Equal(PrivacyLevel.Details, desk.Privacy);
        PixelRect? bounds = PlacementPolicy.CalculateBounds(new PixelRect(-2560, 0, 0, 1400), 96, desk.Compact);
        Assert.Equal(new PixelRect(-224, 12, -32, 48), bounds);
    }

    [Fact]
    public void Unknown_display_is_generic_and_never_inherits_from_primary()
    {
        Surface unknown = Match(Saved, Laptop, Desk with { Identity = new("other", "model-c") }).Screens[1];
        Assert.True(unknown.MustBeGeneric);
        Assert.Equal(PrivacyLevel.Generic, DisplayPolicy.Resolve(unknown, Saved).Privacy);
    }

    [Fact]
    public void Every_restriction_has_its_own_reason_and_message()
    {
        Assert.Equal(PrivacyReason.None, Reason(Saved, Laptop));
        Assert.Equal(PrivacyReason.Unsaved, Reason(IslandSettings.Default, Laptop));
        // Saving alone reveals nothing.
        Assert.Equal(PrivacyReason.CountsOnly, Reason(
            SettingsEditor.AddProfile(IslandSettings.Default, LaptopIdentity, LaptopId, "Laptop"), Laptop));
        Assert.Equal(PrivacyReason.Mirrored, Reason(Saved, Laptop with { IsClone = true }));
        Assert.Equal(PrivacyReason.Unverified, Reason(Saved, Laptop with { Identity = null }));
        Assert.Equal(PrivacyReason.Unverified, DisplayPolicy.Resolve(
            DisplayPolicy.MatchProfiles(new Topology(1, [Laptop]) { Complete = false }, Saved).Screens[0], Saved).Reason);
        // Saving would not help when two displays cannot be told apart, so it is not suggested.
        Assert.Equal(PrivacyReason.Unverified, Reason(
            IslandSettings.Default, Laptop, Desk with { Identity = DeskIdentity with { Model = "model-a" } }));

        string[] messages = [.. Enum.GetValues<PrivacyReason>().Select(PrivacyText.Message)];
        Assert.Equal(messages.Length, messages.Distinct().Count());

        static PrivacyReason Reason(IslandSettings settings, params Surface[] screens) =>
            DisplayPolicy.Resolve(Match(settings, screens).Screens[0], settings).Reason;
    }

    [Fact]
    public void Personal_display_is_offered_only_while_it_may_show_details()
    {
        IslandSettings deskOff = SettingsEditor.UpdateProfile(Saved, DeskId, p => p with { Overrides = new() });
        Topology both = Match(deskOff, Laptop, Desk);
        Assert.Equal(Laptop.Id, WindowPrivacy.FindPersonal(both, deskOff, Desk.Id)?.Id);
        Assert.Null(WindowPrivacy.FindPersonal(both, deskOff, Laptop.Id)); // Never the one asking.
        Assert.Null(WindowPrivacy.FindPersonal(Match(deskOff, Desk), deskOff, Desk.Id));
        IslandSettings disabled = SettingsEditor.UpdateProfile(deskOff, LaptopId, p => p with { Enabled = false });
        Assert.Null(WindowPrivacy.FindPersonal(Match(disabled, Laptop, Desk), disabled, Desk.Id));
    }

    [Fact]
    public void Same_model_pair_restores_layout_but_stays_generic()
    {
        Topology matched = Match(Saved, Laptop with { Identity = LaptopIdentity with { Model = "model-b" } }, Desk);
        EffectiveDisplay desk = DisplayPolicy.Resolve(matched.Screens[1], Saved);
        Assert.Equal(PanelAnchor.Right, desk.Compact.Anchor);
        Assert.Equal(PrivacyLevel.Generic, desk.Privacy);
    }

    [Fact]
    public void Clone_duplicate_fingerprint_and_missing_model_are_never_confirmed()
    {
        Assert.All(Match(Saved, Desk with { IsClone = true }).Screens, s => Assert.Null(s.Profile));
        Assert.All(Match(Saved, Laptop with { Identity = DeskIdentity }, Desk).Screens, s => Assert.Null(s.Profile));
        Assert.True(Match(Saved, Desk with { Identity = DeskIdentity with { Model = null } }).Screens[0].MustBeGeneric);
    }

    [Fact]
    public void Display_mode_and_disabled_profiles_control_eligibility()
    {
        Surface unknown = FakeDisplayFeed.Portrait;
        Assert.Equal([true, true, true], Enabled(Saved));
        Assert.Equal([true, false, false], Enabled(Saved with { DisplayMode = DisplayMode.Primary }));
        Assert.Equal([true, true, false], Enabled(Saved with { DisplayMode = DisplayMode.Selected }));
        IslandSettings disabled = SettingsEditor.UpdateProfile(Saved, LaptopId, p => p with { Enabled = false });
        Assert.Equal([false, true, true], Enabled(disabled));
        Assert.Equal([false, false, false], Enabled(disabled with { DisplayMode = DisplayMode.Primary }));

        bool[] Enabled(IslandSettings s) =>
            [.. Match(s, Laptop, Desk, unknown).Screens.Select(x => DisplayPolicy.Resolve(x, s).Enabled)];
    }

    [Fact]
    public void Assigning_a_profile_requires_a_fresh_privacy_choice()
    {
        var replacement = new DisplayIdentity("new-dock", "model-b");
        IslandSettings assigned = SettingsEditor.AssignProfile(Saved, DeskId, replacement);
        DisplayProfile desk = assigned.Profiles.Single(p => p.Id == DeskId);
        Assert.Equal("new-dock", desk.Fingerprint);
        Assert.Equal(PanelAnchor.Right, desk.Overrides.Anchor);
        Assert.Equal(PrivacyLevel.Generic, desk.Overrides.Privacy);

        Assert.Equal(DeskId, Assert.Single(SettingsEditor.AssignProfile(Saved, DeskId, LaptopIdentity).Profiles).Id);
    }

    [Fact]
    public void Editor_adds_generic_profiles_and_resets_only_layout()
    {
        IslandSettings added = SettingsEditor.AddProfile(Saved, new("new", "m"), new ProfileId(Guid.NewGuid()), "TV");
        Assert.Null(added.Profiles[2].Overrides.Privacy);
        Assert.Same(added, SettingsEditor.AddProfile(added, new("new", "m"), new ProfileId(Guid.NewGuid()), "Again"));

        DisplayProfile reset = SettingsEditor.ResetLayout(Saved).Profiles[1];
        Assert.Null(reset.Overrides.Anchor);
        Assert.Equal(PrivacyLevel.Details, reset.Overrides.Privacy);
        IslandSettings hidden = SettingsEditor.UpdateProfile(SettingsEditor.ResetLayout(Saved), DeskId,
            p => p with { Overrides = p.Overrides with { Privacy = PrivacyLevel.Generic } });
        DisplayProfile undone = SettingsEditor.RestoreLayout(hidden, Saved).Profiles[1];
        Assert.Equal(PanelAnchor.Right, undone.Overrides.Anchor);
        Assert.Equal(PrivacyLevel.Generic, undone.Overrides.Privacy);

        Assert.Equal([LaptopId], SettingsEditor.ForgetProfile(Saved, DeskId).Profiles.Select(p => p.Id));
    }

    [Fact]
    public void Window_touching_any_protected_display_is_generic()
    {
        Topology both = Match(Saved, Laptop, Desk);
        Topology unknown = Match(Saved, Laptop, Desk with { Identity = new("other", "model-c") });
        var laptopOnly = new PixelRect(100, 100, 500, 500);
        var spanning = new PixelRect(-100, 100, 500, 500);
        Assert.Equal(PrivacyLevel.Details, WindowPrivacy.Resolve(laptopOnly, unknown, Saved));
        Assert.Equal(PrivacyLevel.Generic, WindowPrivacy.Resolve(spanning, unknown, Saved));
        Assert.Equal(PrivacyLevel.Details, WindowPrivacy.Resolve(spanning, both, Saved));
        Assert.Equal(PrivacyLevel.Generic, WindowPrivacy.Resolve(new(9000, 0, 9100, 100), both, Saved));
    }

    private static Topology Match(IslandSettings settings, params Surface[] screens) =>
        DisplayPolicy.MatchProfiles(new Topology(1, screens), settings);
}
