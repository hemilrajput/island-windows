#if DEBUG
using System.Windows.Threading;
using Island.Core.Presentation;

namespace Island.Desktop;

/// <summary>Fabricated counts for the M1 demonstration. Not compiled into Release builds.</summary>
internal sealed class DemoFeed : IDisposable
{
    private static readonly IslandStatus[] Steps =
        [new(1, 0, 0), new(2, 0, 0), new(2, 1, 1), new(1, 0, 1), IslandStatus.Empty];

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(4) };
    private int _step;

    public DemoFeed(Action<IslandStatus> publish)
    {
        publish(Steps[0]);
        _timer.Tick += (_, _) => publish(Steps[++_step % Steps.Length]);
        _timer.Start();
    }

    public void Dispose() => _timer.Stop();
}
#endif
