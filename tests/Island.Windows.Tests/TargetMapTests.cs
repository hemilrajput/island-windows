using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;
using Island.Windows.Displays;

namespace Island.Windows.Tests;

/// <summary>A mirrored projector must never inherit the laptop's permission to show details.</summary>
public class TargetMapTests
{
    private static readonly RawTarget Laptop = new("laptop", new DisplayIdentity("laptop-print", "laptop-model"));
    private static readonly RawTarget Projector = new("projector", new DisplayIdentity("projector-print", "projector-model"));
    private static readonly PixelRect Left = new(0, 0, 1920, 1080), Right = new(1920, 0, 3840, 1080);
    private static readonly IslandSettings Settings = IslandSettings.Default with
    {
        Profiles =
        [
            new DisplayProfile(new ProfileId(Guid.NewGuid()), "Laptop", "laptop-print", true,
                new DisplayOverrides { Privacy = PrivacyLevel.Details }),
        ],
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Mirror_with_one_unnamed_path_is_still_a_clone(bool reversed)
    {
        RawPath[] paths = [new(1, 0, "D1", Laptop), new(1, 0, null, Projector)];
        Topology topology = Scan(reversed ? [.. paths.Reverse()] : paths, ("D1", Left));
        Surface only = Assert.Single(topology.Screens);
        Assert.True(only.IsClone);
        Assert.Null(only.Identity); // So it cannot change a saved profile.
        Assert.Equal(PrivacyLevel.Generic, Privacy(only));
    }

    [Fact]
    public void Unidentified_output_makes_every_display_generic_until_a_full_scan()
    {
        Topology partial = Scan([new(1, 0, "D1", Laptop), new(1, 1, null, Projector)], ("D1", Left), ("D2", Right));
        Assert.False(partial.Complete);
        Assert.Equal(2, partial.Screens.Count);
        Assert.All(partial.Screens, s => Assert.Equal(PrivacyLevel.Generic, Privacy(s)));

        Surface mirror = Assert.Single(Scan([new(1, 0, "D1", Laptop), new(1, 0, "D1", Projector)], ("D1", Left)).Screens);
        Assert.Equal(PrivacyLevel.Generic, Privacy(mirror));

        Topology extended = Scan([new(1, 0, "D1", Laptop), new(1, 1, "D2", Projector)], ("D1", Left), ("D2", Right));
        Assert.True(extended.Complete);
        Assert.Equal([PrivacyLevel.Details, PrivacyLevel.Generic], extended.Screens.Select(Privacy));
    }

    [Fact]
    public void Same_source_number_on_another_adapter_is_not_a_clone()
    {
        Topology topology = Scan([new(1, 0, "D1", Laptop), new(2, 0, "D2", Projector)], ("D1", Left), ("D2", Right));
        Assert.All(topology.Screens, s => Assert.False(s.IsClone));
    }

    private static PrivacyLevel Privacy(Surface surface) => DisplayPolicy.Resolve(surface, Settings).Privacy;

    private static Topology Scan(RawPath[] paths, params (string Name, PixelRect Bounds)[] monitors)
    {
        TargetMap map = TargetMap.Create(paths);
        return DisplayPolicy.MatchProfiles(
            new Topology(1, new SurfaceIdentityMap().Assign([.. monitors.Select(m => new RawMonitor(
                m.Name, m.Bounds, m.Bounds, 96, m.Bounds == Left, [.. map.Targets[m.Name]]))]))
            {
                Complete = map.Complete,
            },
            Settings);
    }
}
