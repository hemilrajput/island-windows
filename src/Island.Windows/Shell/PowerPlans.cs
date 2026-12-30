using System.Runtime.InteropServices;
using Island.Core.Controls;
using Island.Core.Media;

namespace Island.Windows.Shell;

public interface IPowerPlans : IDisposable
{
    /// <summary>Raised on any thread, also once straight after creation.</summary>
    event Action? Changed;

    IReadOnlyList<PowerPlan> Read();

    void Activate(Guid plan);
}

/// <summary>The current user's power plans. Only ever chooses between existing ones.</summary>
public sealed unsafe partial class PowerPlans : IPowerPlans
{
    private const uint AccessScheme = 16;

    private readonly PowerSettingWatcher _watcher;

    public PowerPlans() => _watcher = new PowerSettingWatcher(PowerSettingWatcher.PowerPlan, _ => Changed?.Invoke());

    public event Action? Changed;

    public IReadOnlyList<PowerPlan> Read()
    {
        Guid active = default;
        if (PowerGetActiveScheme(0, out Guid* current) == 0)
        {
            active = *current;
            _ = LocalFree((nint)current);
        }

        char* name = stackalloc char[256];
        var plans = new List<PowerPlan>();
        for (uint i = 0; i < 64; i++)
        {
            Guid id;
            uint size = (uint)sizeof(Guid);
            if (PowerEnumerate(0, 0, 0, AccessScheme, i, &id, ref size) != 0)
            {
                break;
            }

            uint bytes = 255 * sizeof(char); // Leaves a terminator whatever Windows writes.
            new Span<char>(name, 256).Clear();
            if (PowerReadFriendlyName(0, id, 0, 0, name, ref bytes) == 0 && NowPlaying.Clean(new string(name)) is { Length: > 0 } text)
            {
                plans.Add(new PowerPlan(id, text, id == active));
            }
        }

        return plans;
    }

    public void Activate(Guid plan) => _ = PowerSetActiveScheme(0, plan);

    public void Dispose()
    {
        Changed = null;
        _watcher.Dispose();
    }

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerEnumerate(
        nint root, nint scheme, nint subgroup, uint access, uint index, Guid* buffer, ref uint size);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetActiveScheme(nint root, out Guid* scheme);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSetActiveScheme(nint root, in Guid scheme);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerReadFriendlyName(
        nint root, in Guid scheme, nint subgroup, nint setting, char* buffer, ref uint size);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
