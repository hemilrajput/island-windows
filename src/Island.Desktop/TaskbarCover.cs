using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Threading;
using Island.Core.Geometry;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>
/// Keeps the taskbars of Windows see-through where a bar of Island's own lies over them. Only while a guard process runs,
/// because that one gives them back when Island ends without a chance to. Dispatcher-owned.
/// </summary>
internal sealed class TaskbarCover : IDisposable
{
    public const string GuardArgument = "--taskbar-guard";

    private const int MostGuards = 3; // When even the guard keeps ending, the taskbars stay as they are.

    private readonly string _program;
    private readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private IReadOnlyList<PixelRect> _covered = [];
    private EventWaitHandle? _ready;
    private Process? _guard;
    private int _guards;

    public TaskbarCover(string program)
    {
        _program = program;
        _wait.Tick += (_, _) => Apply(_covered);
        TaskbarVeil.TakeOffAll(); // In case an earlier Island and its guard were both ended.
    }

    /// <summary>Call again whenever a taskbar may have changed. Costs nothing while all is as it should be.</summary>
    public void Apply(IReadOnlyList<PixelRect> covered)
    {
        _covered = covered;
        bool safe = covered.Count > 0 && IsGuarded();
        foreach (nint bar in OverlayWindow.FindTaskbars())
        {
            if (safe && OverlayWindow.GetBounds(bar) is { } at && covered.Any(c => at.Left < c.Right && at.Right > c.Left && at.Top < c.Bottom && at.Bottom > c.Top))
            {
                TaskbarVeil.PutOn(bar);
            }
            else
            {
                TaskbarVeil.TakeOff(bar);
            }
        }

        _wait.IsEnabled = covered.Count > 0 && !safe && _guard is not null;
    }

    public void Dispose()
    {
        _wait.Stop();
        _covered = [];
        TaskbarVeil.TakeOffAll();
        _guard?.Dispose(); // It ends with this process.
        _ready?.Dispose();
    }

    private bool IsGuarded()
    {
        if (_guard is { HasExited: false })
        {
            return _ready!.WaitOne(0);
        }

        _guard?.Dispose();
        _ready?.Dispose();
        (_guard, _ready) = (null, null);
        if (_guards++ < MostGuards)
        {
            string name = $@"Local\Island.Guard.{Guid.NewGuid():N}";
            _ready = new EventWaitHandle(false, EventResetMode.ManualReset, name);
            try
            {
                _guard = Process.Start(new ProcessStartInfo(_program)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    ArgumentList = { GuardArgument, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), name },
                });
            }
            catch (Win32Exception)
            {
                // Not without a guard.
            }
        }

        return false;
    }
}
