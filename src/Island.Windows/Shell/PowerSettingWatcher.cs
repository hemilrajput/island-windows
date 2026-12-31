using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Island.Windows.Shell;

/// <summary>
/// Hears about one Windows power setting without a window. Windows also reports the current value straight after
/// registration, on one of its own threads.
/// </summary>
internal sealed unsafe partial class PowerSettingWatcher : IDisposable
{
    /// <summary>Documented: changes with the active power plan.</summary>
    public static readonly Guid PowerPlan = new("245D8541-3943-4422-B025-13A784F679B7");

    /// <summary>Documented: battery or charger.</summary>
    public static readonly Guid PowerSource = new("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548");

    /// <summary>In the Windows SDK headers but not on the documentation page: brightness of the built-in panel.</summary>
    public static readonly Guid PanelBrightness = new("8FFEE2C6-2D01-46BE-ADB9-398ADDC5B4FF");

    private const uint CallbackRecipient = 2;

    // Looked up by number, so a call that arrives after disposal finds nothing instead of freed memory.
    private static readonly ConcurrentDictionary<nint, Action<int>> Listeners = new();
    private static int _last;

    private readonly nint _id;
    private readonly nint _registration;

    /// <summary>The action receives the first four bytes of the value.</summary>
    public PowerSettingWatcher(Guid setting, Action<int> changed)
    {
        _id = Interlocked.Increment(ref _last);
        Listeners[_id] = changed;
        var recipient = new Subscription { Callback = &OnSetting, Context = _id };
        if (PowerSettingRegisterNotification(setting, CallbackRecipient, &recipient, out _registration) != 0)
        {
            _registration = 0; // The control still works. It just does not follow outside changes.
        }
    }

    public void Dispose()
    {
        Listeners.TryRemove(_id, out _);
        if (_registration != 0)
        {
            _ = PowerSettingUnregisterNotification(_registration);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static uint OnSetting(nint context, uint type, Broadcast* setting)
    {
        if (setting is not null && setting->Length >= sizeof(int) && Listeners.TryGetValue(context, out Action<int>? changed))
        {
            changed(setting->Value);
        }

        return 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Subscription
    {
        public delegate* unmanaged[Stdcall]<nint, uint, Broadcast*, uint> Callback;
        public nint Context;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Broadcast
    {
        public Guid Setting;
        public uint Length;
        public int Value;
    }

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSettingRegisterNotification(
        in Guid setting, uint flags, Subscription* recipient, out nint registration);

    [LibraryImport("powrprof.dll")]
    private static partial uint PowerSettingUnregisterNotification(nint registration);
}
