using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Windows.Displays;
using Island.Windows.Shell;

namespace Island.Windows.Tests;

public class DisplayNativeTests
{
    [Fact]
    public unsafe void Native_struct_sizes_match_the_x64_sdk()
    {
        Assert.Equal(104, sizeof(DisplayNative.MonitorInfoEx));
        Assert.Equal(840, sizeof(DisplayNative.DisplayDevice));
        Assert.Equal(72, sizeof(DisplayNative.PathInfo));
        Assert.Equal(64, sizeof(DisplayNative.ModeInfo));
        Assert.Equal(84, sizeof(DisplayNative.SourceDeviceName));
        Assert.Equal(420, sizeof(DisplayNative.TargetDeviceName));
        Assert.Equal(976, sizeof(TrayIcon.IconData));
    }

    [Fact]
    public async Task Live_probe_is_plausible_and_stable()
    {
        var probe = new DisplayProbe();
        Topology first = await probe.ReadAsync(1, CancellationToken.None);
        Topology second = await probe.ReadAsync(2, CancellationToken.None);

        Assert.Single(first.Screens, s => s.Primary);
        Assert.All(first.Screens, s => Assert.True(s.Bounds.Contains(s.Work) && s.Dpi >= 96 && s.MustBeGeneric));
        Assert.True(TopologyDiff.Between(first, second).IsEmpty);
    }
}

public class SurfaceIdentityMapTests
{
    private static readonly RawMonitor A = Monitor("D1", 0, "path-a") with { Primary = true };
    private static readonly RawMonitor B = Monitor("D2", 1920, "path-b");
    private readonly SurfaceIdentityMap _map = new();

    [Fact]
    public void Renumbered_devices_keep_identity_by_target()
    {
        var before = _map.Assign([A, B]);
        var after = _map.Assign([B with { GdiName = "D1" }, A with { GdiName = "D2" }]);
        Assert.Equal(before[0].Id, after[1].Id);
        Assert.Equal(before[1].Id, after[0].Id);
    }

    [Fact]
    public void Failed_target_lookup_keeps_the_live_surface()
    {
        SurfaceId id = _map.Assign([A])[0].Id;
        Assert.Equal(id, _map.Assign([A with { Targets = [] }])[0].Id);
        Assert.Equal(id, _map.Assign([A])[0].Id);
    }

    [Fact]
    public void Replacement_display_with_same_name_and_bounds_gets_a_new_id()
    {
        SurfaceId id = _map.Assign([A])[0].Id;
        Assert.NotEqual(id, _map.Assign([A with { Targets = [Target("path-c")] }])[0].Id);
    }

    [Fact]
    public void Shared_source_and_duplicate_rectangles_become_one_clone_surface()
    {
        Assert.True(Assert.Single(_map.Assign([A with { Targets = [Target("path-a"), Target("path-b")] }])).IsClone);
        Assert.True(Assert.Single(_map.Assign([A, B with { Bounds = A.Bounds }])).IsClone);
        Assert.Null(_map.Assign([A with { Targets = [Target("path-a"), Target("path-b")] }])[0].Identity);
        Assert.All(_map.Assign([A, B]), s => Assert.True(!s.IsClone && s.Identity is not null));
    }

    private static RawMonitor Monitor(string name, int left, string target)
    {
        var bounds = new PixelRect(left, 0, left + 1920, 1080);
        return new RawMonitor(name, bounds, bounds with { Bottom = 1040 }, 96, false, [Target(target)]);
    }

    private static RawTarget Target(string path) => new(path, new DisplayIdentity("hash-" + path, "model"));
}
