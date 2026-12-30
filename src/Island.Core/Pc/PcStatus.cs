namespace Island.Core.Pc;

public enum NetworkLink { None, Wired, Wireless }

/// <summary>What Windows reports by itself when it changes. The battery is null on a PC without one.</summary>
public sealed record PcStatus(int? Battery, bool IsCharging, NetworkLink Network)
{
    public static PcStatus Unknown { get; } = new(null, false, NetworkLink.None);

    /// <summary>Never names the network.</summary>
    public string DescribeNetwork() => Network switch
    {
        NetworkLink.Wireless => "Wi-Fi connected",
        NetworkLink.Wired => "Network connected",
        _ => "No network",
    };

    public string DescribeBattery() => Battery is { } percent ? $"Battery {percent}%{(IsCharging ? ", charging" : string.Empty)}" : string.Empty;
}

/// <summary>How busy the PC is and how full the Windows drive is, in percent. Null where this PC does not say.</summary>
public sealed record PcLoad(int Processor, int Memory, int? Graphics, int? Celsius, int? Disk, NetworkRate? Network = null);

/// <summary>Bytes a second.</summary>
public readonly record struct NetworkRate(long Down, long Up)
{
    /// <summary>At most three digits, so the text never needs more room.</summary>
    public static string Describe(long bytes)
    {
        double kilo = Math.Max(bytes, 0) / 1000.0;
        return kilo < 999.5 ? $"{kilo:0} KB/s"
            : kilo < 9_950 ? $"{kilo / 1000:0.0} MB/s"
            : kilo < 999_500 ? $"{kilo / 1000:0} MB/s" : $"{Math.Min(kilo / 1_000_000, 99.9):0.0} GB/s";
    }
}

/// <summary>What one network adapter moved since it started. The ID never leaves the measurement.</summary>
public readonly record struct AdapterTotal(string Id, long Down, long Up);

/// <summary>Running totals since the start of Windows. Kernel time includes idle time.</summary>
public readonly record struct ProcessorTimes(ulong Idle, ulong Kernel, ulong User)
{
    public int BusySince(ProcessorTimes earlier)
    {
        double all = (double)(Kernel - earlier.Kernel) + (User - earlier.User), idle = Idle - earlier.Idle;
        return Kernel < earlier.Kernel || User < earlier.User || Idle < earlier.Idle || all <= 0 ? 0
            : (int)Math.Round(Math.Clamp(1 - idle / all, 0, 1) * 100);
    }
}

public static class PcReadings
{
    /// <summary>
    /// Windows reports each program's share of each graphics engine, as "pid_12_luid_0x0_0x1_phys_0_eng_3_engtype_3D".
    /// Like Task Manager, this adds the programs up and takes the busiest engine.
    /// </summary>
    public static int? Graphics(IEnumerable<(string Instance, double Percent)> shares)
    {
        ArgumentNullException.ThrowIfNull(shares);
        double[] engines = [.. shares
            .Where(s => double.IsFinite(s.Percent) && s.Instance.Contains("_luid_", StringComparison.Ordinal))
            .GroupBy(s => s.Instance[s.Instance.IndexOf("_luid_", StringComparison.Ordinal)..], s => s.Percent)
            .Select(g => g.Sum())];
        return engines.Length == 0 ? null : (int)Math.Round(Math.Clamp(engines.Max(), 0, 100));
    }

    /// <summary>
    /// The busiest adapter between two readings. Not the sum, because a VPN or a virtual switch counts the same bytes
    /// again. Null until there are two readings of one adapter.
    /// </summary>
    public static NetworkRate? Network(IReadOnlyList<AdapterTotal> earlier, IReadOnlyList<AdapterTotal> now, TimeSpan passed)
    {
        ArgumentNullException.ThrowIfNull(earlier);
        ArgumentNullException.ThrowIfNull(now);
        if (passed <= TimeSpan.Zero)
        {
            return null;
        }

        NetworkRate[] rates = [.. now.Join(earlier, n => n.Id, e => e.Id, (n, e) => (n.Down - e.Down, n.Up - e.Up))
            .Where(d => d is { Item1: >= 0, Item2: >= 0 }) // A restarted adapter counts from zero.
            .Select(d => new NetworkRate((long)(d.Item1 / passed.TotalSeconds), (long)(d.Item2 / passed.TotalSeconds)))];
        return rates.Length == 0 ? null : rates.MaxBy(r => (double)r.Down + r.Up);
    }

    /// <summary>The warmest believable reading, from degrees Celsius. Many PCs report a fixed or impossible number.</summary>
    public static int? Temperature(IEnumerable<double> readings)
    {
        ArgumentNullException.ThrowIfNull(readings);
        double[] real = [.. readings.Where(c => c is > 15 and < 120)];
        return real.Length == 0 ? null : (int)Math.Round(real.Max());
    }
}
