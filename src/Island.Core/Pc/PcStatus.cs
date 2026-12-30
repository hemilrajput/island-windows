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
public sealed record PcLoad(int Processor, int Memory, int? Graphics, int? Celsius, int? Disk);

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

    /// <summary>The warmest believable reading, from degrees Celsius. Many PCs report a fixed or impossible number.</summary>
    public static int? Temperature(IEnumerable<double> readings)
    {
        ArgumentNullException.ThrowIfNull(readings);
        double[] real = [.. readings.Where(c => c is > 15 and < 120)];
        return real.Length == 0 ? null : (int)Math.Round(real.Max());
    }
}
