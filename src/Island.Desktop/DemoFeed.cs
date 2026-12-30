#if DEBUG
using System.Windows.Threading;
using Island.Core.Tasks;

namespace Island.Desktop;

/// <summary>One short run of fabricated tasks, then silence. Not compiled into Release builds.</summary>
internal sealed class DemoFeed : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(6) };

    public DemoFeed(TaskHub hub)
    {
        Guid build = Guid.NewGuid(), agent = Guid.NewGuid();
        var steps = new Queue<Func<TaskReport>>(
        [
            () => Report(build, 1, "demo-web", TaskActivity.Build, TaskState.Running),
            () => Report(agent, 1, "demo-api", TaskActivity.AgentTurn, TaskState.Running),
            () => Report(agent, 2, "demo-api", TaskActivity.AgentTurn, TaskState.Waiting),
            () => Report(build, 2, "demo-web", TaskActivity.Build, TaskState.Failed, 1),
            () => Report(agent, 3, "demo-api", TaskActivity.AgentTurn, TaskState.Finished),
        ]);
        _timer.Tick += (_, _) => Next();
        _timer.Start();
        Next();

        void Next()
        {
            if (steps.TryDequeue(out Func<TaskReport>? step))
            {
                hub.Report(step());
            }
            else
            {
                _timer.Stop();
            }
        }

        TaskReport Report(Guid run, long sequence, string project, TaskActivity activity, TaskState state, int? exit = null) =>
            new(Guid.NewGuid(), run, sequence, TaskSource.Synthetic, project, activity, state, hub.Now, exit);
    }

    public void Dispose() => _timer.Stop();
}
#endif
