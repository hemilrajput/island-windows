using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using Island.Core.Controls;
using Island.Windows.Shell;

namespace Island.Windows.Displays;

/// <summary>Slow, so keep it off the UI thread, and never overlap calls.</summary>
public interface IBrightness : IDisposable
{
    /// <summary>A new level set elsewhere, raised on any thread. Monitors cannot report their own buttons.</summary>
    event Action<int>? Changed;

    /// <summary>Null when this display cannot be controlled.</summary>
    int? Read();

    void Write(int percent);
}

/// <summary>
/// Brightness of one display. Most external monitors answer over the video cable (DDC/CI).
/// A laptop panel does not, and goes through Windows' own monitor class instead.
/// </summary>
public sealed unsafe partial class MonitorBrightness(nint monitor) : IBrightness
{
    private readonly List<(nint Handle, uint Minimum, uint Maximum)> _external = [];
    private readonly List<nint> _open = [];
    private PowerSettingWatcher? _panel;

    public event Action<int>? Changed;

    public int? Read()
    {
        Close();
        int? level = null;
        if (GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out uint count) && count is > 0 and < 64)
        {
            var monitors = new PhysicalMonitor[count];
            fixed (PhysicalMonitor* first = monitors)
            {
                if (GetPhysicalMonitorsFromHMONITOR(monitor, count, first))
                {
                    _open.AddRange(monitors.Select(m => m.Handle));
                }
            }
        }

        foreach (nint handle in _open)
        {
            if (GetMonitorBrightness(handle, out uint minimum, out uint current, out uint maximum)
                && Levels.ToPercent(minimum, current, maximum) is { } percent)
            {
                _external.Add((handle, minimum, maximum));
                level ??= percent;
            }
        }

        if (DisplayProbe.HasBuiltInPanel(monitor) && Panel(null) is { } panel)
        {
            _panel = new PowerSettingWatcher(PowerSettingWatcher.PanelBrightness, v => Changed?.Invoke(Math.Clamp(v, 0, 100)));
            level = panel;
        }

        return level;
    }

    public void Write(int percent)
    {
        foreach ((nint handle, uint minimum, uint maximum) in _external)
        {
            _ = SetMonitorBrightness(handle, Levels.FromPercent(minimum, percent, maximum));
        }

        if (_panel is not null)
        {
            _ = Panel(percent);
        }
    }

    public void Dispose()
    {
        Changed = null;
        Close();
    }

    private void Close()
    {
        foreach (nint handle in _open)
        {
            _ = DestroyPhysicalMonitor(handle);
        }

        _open.Clear();
        _external.Clear();
        _panel?.Dispose();
        _panel = null;
    }

    /// <summary>
    /// Reads the built-in panel, or sets it when a level is given. Null when there is none to control.
    /// Plain late binding on purpose: with <c>dynamic</c>, every call after the first fails on these objects.
    /// </summary>
    internal static int? Panel(int? percent)
    {
        try
        {
            object locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: true)!)!;
            object service = Call(locator, "ConnectServer", ".", @"root\wmi")!;
            string type = percent is null ? "WmiMonitorBrightness" : "WmiMonitorBrightnessMethods";
            foreach (object item in (IEnumerable)Call(service, "ExecQuery", $"SELECT * FROM {type} WHERE Active = TRUE")!)
            {
                if (percent is null)
                {
                    return Convert.ToInt32(
                        item.GetType().InvokeMember("CurrentBrightness", BindingFlags.GetProperty, null, item, null),
                        CultureInfo.InvariantCulture);
                }

                _ = Call(item, "WmiSetBrightness", 0, Math.Clamp(percent.Value, 0, 100));
            }

            return percent;
        }
        catch (Exception error) when (error is COMException or TargetInvocationException)
        {
            return null; // No panel, or its driver offers no control.
        }
    }

    private static object? Call(object target, string method, params object[] arguments) =>
        target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, target, arguments, CultureInfo.InvariantCulture);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct PhysicalMonitor
    {
        public nint Handle;
        public fixed char Description[128];
    }

    [LibraryImport("dxva2.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint count);

    [LibraryImport("dxva2.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count, PhysicalMonitor* monitors);

    [LibraryImport("dxva2.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyPhysicalMonitor(nint handle);

    [LibraryImport("dxva2.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorBrightness(nint handle, out uint minimum, out uint current, out uint maximum);

    [LibraryImport("dxva2.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetMonitorBrightness(nint handle, uint level);
}
