using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Island.Core.Displays;
using Island.Core.Geometry;
using static Island.Windows.Displays.DisplayNative;

namespace Island.Windows.Displays;

/// <summary>
/// Reads one complete display snapshot off the UI thread. Callers must not overlap reads.
/// Throws when geometry is unavailable; a failed identity lookup only loses clone and target detail.
/// </summary>
public sealed unsafe class DisplayProbe : IDisplayProbe
{
    private const int MaximumQueryAttempts = 3;
    private readonly SurfaceIdentityMap _identities = new();

    public ValueTask<Topology> ReadAsync(long generation, CancellationToken token) =>
        new(Task.Run(() => Read(generation, token), token));

    private Topology Read(long generation, CancellationToken token)
    {
        nint previous = SetThreadDpiAwarenessContext(PerMonitorAwareV2);
        if (previous == 0)
        {
            throw new InvalidOperationException("Per-monitor DPI awareness is unavailable.");
        }

        try
        {
            TargetMap map = TargetMap.Create(ReadPaths());
            List<RawMonitor> monitors = ReadMonitors(map.Targets);
            token.ThrowIfCancellationRequested();
            if (monitors.Count == 0)
            {
                throw new InvalidOperationException("No usable display was enumerated.");
            }

            return new Topology(generation, _identities.Assign(monitors)) { Complete = map.Complete };
        }
        finally
        {
            _ = SetThreadDpiAwarenessContext(previous);
        }
    }

    private static List<RawMonitor> ReadMonitors(ILookup<string, RawTarget> targets)
    {
        var handles = new List<nint>();
        GCHandle state = GCHandle.Alloc(handles);
        try
        {
            if (!EnumDisplayMonitors(0, 0, &Collect, GCHandle.ToIntPtr(state)))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
        finally
        {
            state.Free();
        }

        HashSet<string> mirrors = ReadMirroringDrivers();
        var result = new List<RawMonitor>();
        foreach (nint handle in handles)
        {
            MonitorInfoEx info = default;
            info.Size = (uint)sizeof(MonitorInfoEx);
            if (!GetMonitorInfo(handle, &info))
            {
                // The monitor vanished mid-scan, so this snapshot is not a complete picture.
                throw new InvalidOperationException("A display changed during enumeration.");
            }

            string name = Text(info.Device, 32);
            PixelRect bounds = Convert(info.Monitor);
            PixelRect work = Convert(info.Work);
            if (!bounds.IsValid || !work.IsValid || mirrors.Contains(name))
            {
                continue;
            }

            if (GetDpiForMonitor(handle, 0, out uint dpi, out _) != 0 || dpi == 0)
            {
                throw new InvalidOperationException("A display did not report its DPI.");
            }

            result.Add(new RawMonitor(
                name, bounds, work, (int)dpi, (info.Flags & MonitorInfoPrimary) != 0, [.. targets[name]]));
        }

        return result;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int Collect(nint monitor, nint hdc, Rect* rect, nint state)
    {
        ((List<nint>)GCHandle.FromIntPtr(state).Target!).Add(monitor);
        return 1;
    }

    private static HashSet<string> ReadMirroringDrivers()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (uint i = 0; ; i++)
        {
            DisplayDevice device = default;
            device.Size = (uint)sizeof(DisplayDevice);
            if (!EnumDisplayDevices(null, i, &device, 0))
            {
                return names;
            }

            if ((device.StateFlags & DisplayDeviceMirroringDriver) != 0)
            {
                names.Add(Text(device.DeviceName, 32));
            }
        }
    }

    /// <summary>Reads every active path. Empty when lookup is unsupported.</summary>
    private static List<RawPath> ReadPaths()
    {
        // Remote sessions must never match or overwrite local display profiles.
        bool remote = GetSystemMetrics(SmRemoteSession) != 0;
        var paths = new List<RawPath>();
        foreach (PathInfo path in QueryActivePaths())
        {
            SourceDeviceName source = default;
            source.Header = new DeviceInfoHeader
            {
                Type = GetSourceName, Size = (uint)sizeof(SourceDeviceName),
                Adapter = path.Source.Adapter, Id = path.Source.Id,
            };
            string? name = DisplayConfigGetDeviceInfo(&source.Header) == ErrorSuccess ? Text(source.GdiName, 32) : null;

            TargetDeviceName target = default;
            target.Header = new DeviceInfoHeader
            {
                Type = GetTargetName, Size = (uint)sizeof(TargetDeviceName),
                Adapter = path.Target.Adapter, Id = path.Target.Id,
            };
            string targetPath = DisplayConfigGetDeviceInfo(&target.Header) == ErrorSuccess
                ? Text(target.DevicePath, 128)
                : string.Empty;

            // An unnamed target must still count towards clone detection.
            string fallback = $"target:{path.Target.Adapter.High:x}:{path.Target.Adapter.Low:x}:{path.Target.Id:x}";
            ulong adapter = ((ulong)(uint)path.Source.Adapter.High << 32) | (uint)path.Source.Adapter.Low;
            paths.Add(new RawPath(adapter, path.Source.Id, name, targetPath.Length == 0
                ? new RawTarget(fallback, null)
                : new RawTarget(targetPath, remote ? null : Identify(targetPath, target))));
        }

        return paths;
    }

    /// <summary>Whether a laptop's own screen is part of this display.</summary>
    internal static bool HasBuiltInPanel(nint monitor)
    {
        MonitorInfoEx info = default;
        info.Size = (uint)sizeof(MonitorInfoEx);
        if (!GetMonitorInfo(monitor, &info))
        {
            return false;
        }

        string name = Text(info.Device, 32);
        foreach (PathInfo path in QueryActivePaths())
        {
            SourceDeviceName source = default;
            source.Header = new DeviceInfoHeader
            {
                Type = GetSourceName, Size = (uint)sizeof(SourceDeviceName),
                Adapter = path.Source.Adapter, Id = path.Source.Id,
            };
            if (path.Target.OutputTechnology is Lvds or EmbeddedDisplayPort or EmbeddedUdi or Internal
                && DisplayConfigGetDeviceInfo(&source.Header) == ErrorSuccess && Text(source.GdiName, 32) == name)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Hashes the path so no raw device identifier reaches settings or diagnostics.</summary>
    private static DisplayIdentity Identify(string path, in TargetDeviceName target)
    {
        string? model = (target.Flags & EdidIdsValid) != 0
            ? $"{target.EdidManufacturer:x4}{target.EdidProduct:x4}"
            : null;
        return new DisplayIdentity(
            Hash($"{path.ToUpperInvariant()}|{model}"), model is null ? null : Hash($"model|{model}"));
    }

    private static string Hash(string text) =>
        System.Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static PathInfo[] QueryActivePaths()
    {
        for (int attempt = 0; attempt < MaximumQueryAttempts; attempt++)
        {
            if (GetDisplayConfigBufferSizes(QdcOnlyActivePaths, out uint pathCount, out uint modeCount) != ErrorSuccess
                || pathCount == 0 || modeCount == 0)
            {
                return [];
            }

            var paths = new PathInfo[pathCount];
            var modes = new ModeInfo[modeCount];
            int result;
            fixed (PathInfo* p = paths)
            fixed (ModeInfo* m = modes)
            {
                result = QueryDisplayConfig(QdcOnlyActivePaths, ref pathCount, p, ref modeCount, m, 0);
            }

            if (result == ErrorSuccess)
            {
                return paths[..(int)pathCount];
            }

            if (result != ErrorInsufficientBuffer)
            {
                return [];
            }
        }

        return [];
    }

    private static PixelRect Convert(Rect r) => new(r.Left, r.Top, r.Right, r.Bottom);

    private static string Text(char* buffer, int capacity)
    {
        var span = new ReadOnlySpan<char>(buffer, capacity);
        int end = span.IndexOf('\0');
        return new string(end < 0 ? span : span[..end]);
    }
}
