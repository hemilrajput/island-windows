using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Island.Core.Pc;

namespace Island.Windows.Pc;

public interface IPcSampler : IDisposable
{
    /// <summary>The load since the last call, or since the start. Never throws.</summary>
    PcLoad Read();
}

/// <summary>
/// Processor, memory, graphics, temperature and network speed, without administrator rights or a driver. Use from one thread at a
/// time and away from the dispatcher. Exists only while someone looks at the numbers.
/// </summary>
public sealed unsafe partial class PcSampler : IPcSampler
{
    private const uint AsDouble = 0x200, MoreData = 0x800007D2;
    private const double Kelvin = 273.15;

    /// <summary>Listing the adapters takes far longer than reading their counters.</summary>
    private static readonly TimeSpan ListAgain = TimeSpan.FromSeconds(30);

    private readonly nint _query, _graphics, _zones;
    private ProcessorTimes _last;
    private NetworkInterface[] _adapters = [];
    private AdapterTotal[] _totals;
    private long _listed, _read;

    public PcSampler()
    {
        _last = ReadTimes();
        _totals = ReadAdapters();
        _read = Stopwatch.GetTimestamp();
        if (PdhOpenQuery(0, 0, out _query) == 0)
        {
            _ = PdhAddEnglishCounter(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _graphics);
            _ = PdhAddEnglishCounter(_query, @"\Thermal Zone Information(*)\Temperature", 0, out _zones);
            _ = PdhCollectQueryData(_query); // Shares are measured between two readings.
        }
    }

    public PcLoad Read()
    {
        ProcessorTimes now = ReadTimes();
        int busy = now.BusySince(_last);
        _last = now;
        var memory = new MemoryStatus { Length = (uint)sizeof(MemoryStatus) };
        _ = GlobalMemoryStatusEx(ref memory);
        if (_query != 0)
        {
            _ = PdhCollectQueryData(_query);
        }

        AdapterTotal[] totals = ReadAdapters();
        long read = Stopwatch.GetTimestamp();
        NetworkRate? network = PcReadings.Network(_totals, totals, Stopwatch.GetElapsedTime(_read, read));
        (_totals, _read) = (totals, read);
        return new PcLoad(
            busy, (int)Math.Min(memory.Percent, 100), PcReadings.Graphics(ReadAll(_graphics)),
            PcReadings.Temperature(ReadAll(_zones).Select(z => z.Value - Kelvin)), ReadDisk(), network);
    }

    public void Dispose()
    {
        if (_query != 0)
        {
            _ = PdhCloseQuery(_query);
        }
    }

    /// <summary>Bytes only. No address, name or destination is read.</summary>
    private AdapterTotal[] ReadAdapters()
    {
        try
        {
            if (_listed == 0 || Stopwatch.GetElapsedTime(_listed) > ListAgain)
            {
                _listed = Stopwatch.GetTimestamp();
                _adapters = [.. NetworkInterface.GetAllNetworkInterfaces().Where(a =>
                    a.OperationalStatus == OperationalStatus.Up && a.NetworkInterfaceType != NetworkInterfaceType.Loopback)];
            }

            return [.. _adapters.Select(a => (a.Id, Bytes: a.GetIPStatistics()))
                .Select(a => new AdapterTotal(a.Id, a.Bytes.BytesReceived, a.Bytes.BytesSent))];
        }
        catch (NetworkInformationException) // An adapter went away. The next reading lists them again.
        {
            _listed = 0;
            return [];
        }
    }

    private static int? ReadDisk()
    {
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            return drive.TotalSize > 0 ? (int)Math.Round(100 - 100.0 * drive.TotalFreeSpace / drive.TotalSize) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static ProcessorTimes ReadTimes() =>
        GetSystemTimes(out ulong idle, out ulong kernel, out ulong user) ? new ProcessorTimes(idle, kernel, user) : default;

    private static List<(string Name, double Value)> ReadAll(nint counter)
    {
        var values = new List<(string, double)>();
        uint bytes = 0;
        if (counter == 0 || PdhGetFormattedCounterArray(counter, AsDouble, ref bytes, out _, null) != MoreData || bytes == 0)
        {
            return values;
        }

        var buffer = new byte[bytes];
        fixed (byte* start = buffer)
        {
            if (PdhGetFormattedCounterArray(counter, AsDouble, ref bytes, out uint count, (Item*)start) == 0
                && count <= buffer.Length / sizeof(Item))
            {
                for (int i = 0; i < count; i++)
                {
                    Item item = ((Item*)start)[i];
                    if (item.Status <= 1) // Valid, or valid and new.
                    {
                        values.Add((new string(item.Name), item.Value));
                    }
                }
            }
        }

        return values;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public char* Name;
        public uint Status;
        public double Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Percent;
        public ulong Total, Free, TotalPage, FreePage, TotalVirtual, FreeVirtual, FreeExtended;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW")]
    private static partial uint PdhOpenQuery(nint source, nint user, out nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint PdhAddEnglishCounter(nint query, string path, nint user, out nint counter);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCollectQueryData(nint query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    private static partial uint PdhGetFormattedCounterArray(nint counter, uint format, ref uint bytes, out uint count, Item* items);

    [LibraryImport("pdh.dll")]
    private static partial uint PdhCloseQuery(nint query);
}
