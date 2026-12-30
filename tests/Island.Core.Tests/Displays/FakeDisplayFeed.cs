using Island.Core.Displays;
using Island.Core.Geometry;

namespace Island.Core.Tests.Displays;

/// <summary>Scripted probe. Each read waits until the test completes that generation.</summary>
internal sealed class FakeDisplayFeed : IDisplayProbe
{
    private readonly Dictionary<long, TaskCompletionSource<Topology>> _pending = [];

    public static Surface Laptop { get; } = Screen(1, new(0, 0, 1920, 1080), 144, primary: true);

    public static Surface Left { get; } = Screen(2, new(-2560, 0, 0, 1440), 96);

    public static Surface Portrait { get; } = Screen(3, new(1920, -400, 3000, 1520), 120);

    /// <summary>Laptop and projector sharing one source: a single surface with its own runtime ID.</summary>
    public static Surface CloneGroup { get; } =
        Screen(4, new(0, 0, 1920, 1080), 96, primary: true) with { IsClone = true };

    public ValueTask<Topology> ReadAsync(long generation, CancellationToken token)
    {
        var source = new TaskCompletionSource<Topology>();
        _pending.Add(generation, source);
        return new ValueTask<Topology>(source.Task.WaitAsync(token));
    }

    public void Complete(long generation, params Surface[] screens) =>
        _pending[generation].SetResult(new Topology(generation, screens));

    public void Fail(long generation) =>
        _pending[generation].SetException(new InvalidOperationException("Simulated display query failure."));

    private static Surface Screen(byte id, PixelRect bounds, int dpi, bool primary = false)
    {
        var guid = new Guid(id, 0, 0, new byte[8]);
        PixelRect work = bounds with { Bottom = bounds.Bottom - 40 };
        return new Surface(new SurfaceId(guid), new ProfileId(guid), bounds, work, dpi, primary, false, true);
    }
}
