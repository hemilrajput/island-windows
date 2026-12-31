using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Island.Core.Controls;

namespace Island.Windows.Shell;

public interface IPowerModes : IDisposable
{
    /// <summary>Raised on any thread, also once straight after creation.</summary>
    event Action? Changed;

    /// <summary>Null when this PC has no power modes.</summary>
    PowerModeState? Read();

    void Activate(PowerMode mode);
}

/// <summary>
/// The power mode from Windows Settings. Windows keeps one for the battery and one for the charger, and this is always
/// the one in use. They exist only with the Balanced plan.
/// </summary>
public sealed unsafe partial class PowerModes : IPowerModes
{
    private static readonly Guid BalancedPlan = new("381B4222-F694-41F0-9685-FF5BB260DF2E");
    private static readonly Guid BestEfficiency = new("961CC777-2547-4F9D-8174-7D86181B8A7A");
    private static readonly Guid BestPerformance = new("DED574B5-45A0-4F42-8737-46345C09C238");

    // Looked up by number, so a call that arrives after disposal finds nothing instead of freed memory.
    private static readonly ConcurrentDictionary<nint, Action> Listeners = new();
    private static int _last;

    private readonly PowerSettingWatcher _source, _plan;
    private readonly nint _id;
    private readonly nint _registration;

    public PowerModes()
    {
        _id = Interlocked.Increment(ref _last);
        Listeners[_id] = () => Changed?.Invoke();
        _source = new PowerSettingWatcher(PowerSettingWatcher.PowerSource, _ => Changed?.Invoke());
        _plan = new PowerSettingWatcher(PowerSettingWatcher.PowerPlan, _ => Changed?.Invoke());
        if (PowerRegisterForEffectivePowerModeNotifications(2, &OnMode, _id, out _registration) < 0)
        {
            _registration = 0; // Still works. It just does not follow a change made elsewhere.
        }
    }

    public event Action? Changed;

    public PowerModeState? Read()
    {
        if (PowerGetActiveScheme(0, out Guid* plan) != 0)
        {
            return null;
        }

        bool balanced = *plan == BalancedPlan;
        _ = LocalFree((nint)plan);
        if (!balanced || !GetSystemPowerStatus(out PowerStatus status))
        {
            return null;
        }

        try
        {
            bool battery = status.Line == 0;
            uint error = battery ? PowerGetUserConfiguredDCPowerMode(out Guid mode) : PowerGetUserConfiguredACPowerMode(out mode);
            PowerMode? known = mode == BestEfficiency ? PowerMode.Efficiency : mode == Guid.Empty ? PowerMode.Balanced
                : mode == BestPerformance ? PowerMode.Performance : null; // Makers can add their own.
            return error == 0 ? new PowerModeState(known, battery, status.Saver == 1) : null;
        }
        catch (EntryPointNotFoundException)
        {
            return null; // An older Windows.
        }
    }

    public void Activate(PowerMode mode)
    {
        if (Read() is { } now)
        {
            Guid wanted = mode switch { PowerMode.Efficiency => BestEfficiency, PowerMode.Performance => BestPerformance, _ => Guid.Empty };
            _ = now.OnBattery ? PowerSetUserConfiguredDCPowerMode(wanted) : PowerSetUserConfiguredACPowerMode(wanted);
        }
    }

    public void Dispose()
    {
        Changed = null;
        Listeners.TryRemove(_id, out _);
        _source.Dispose();
        _plan.Dispose();
        if (_registration != 0)
        {
            _ = PowerUnregisterFromEffectivePowerModeNotifications(_registration);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnMode(int mode, nint context)
    {
        if (Listeners.TryGetValue(context, out Action? changed))
        {
            changed();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte Line, Flag, Percent, Saver;
        public uint Life, FullLife;
    }

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetActiveScheme(nint root, out Guid* scheme);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetUserConfiguredACPowerMode(out Guid mode);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerGetUserConfiguredDCPowerMode(out Guid mode);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSetUserConfiguredACPowerMode(in Guid mode);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSetUserConfiguredDCPowerMode(in Guid mode);

    [LibraryImport("powrprof.dll")]
    private static partial int PowerRegisterForEffectivePowerModeNotifications(
        uint version, delegate* unmanaged[Stdcall]<int, nint, void> callback, nint context, out nint registration);

    [LibraryImport("powrprof.dll")]
    private static partial int PowerUnregisterFromEffectivePowerModeNotifications(nint registration);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out PowerStatus status);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
