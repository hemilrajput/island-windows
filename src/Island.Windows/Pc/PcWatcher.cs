using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Island.Core.Pc;
using Island.Windows.Shell;

namespace Island.Windows.Pc;

public interface IPcWatcher : IDisposable
{
    /// <summary>Raised on any thread.</summary>
    event Action? Changed;

    /// <summary>Can take a while, so call it away from the dispatcher.</summary>
    PcStatus Read();
}

/// <summary>Battery and network. Windows reports both, so nothing polls. Names and addresses of networks are never kept.</summary>
public sealed partial class PcWatcher : IPcWatcher
{
    private static readonly Guid BatteryPercent = new("A7AD8041-B45A-4CAE-87A3-EECBB468A9E1");
    private static readonly Guid PowerSource = new("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548");

    private readonly PowerSettingWatcher _battery, _source;

    public PcWatcher()
    {
        _battery = new PowerSettingWatcher(BatteryPercent, _ => Changed?.Invoke());
        _source = new PowerSettingWatcher(PowerSource, _ => Changed?.Invoke());
        NetworkChange.NetworkAddressChanged += OnNetwork;
    }

    public event Action? Changed;

    public PcStatus Read()
    {
        int? battery = null;
        bool charging = false;
        if (GetSystemPowerStatus(out PowerStatus power) && (power.Flags & NoBattery) == 0 && power.Percent <= 100)
        {
            (battery, charging) = (power.Percent, power.OnMains == 1);
        }

        return new PcStatus(battery, charging, ReadNetwork());
    }

    public void Dispose()
    {
        Changed = null;
        NetworkChange.NetworkAddressChanged -= OnNetwork;
        _battery.Dispose();
        _source.Dispose();
    }

    private void OnNetwork(object? sender, EventArgs e) => Changed?.Invoke();

    /// <summary>Only a connection with a way out counts, which leaves out the switches of virtual machines.</summary>
    private static NetworkLink ReadNetwork()
    {
        try
        {
            NetworkInterfaceType[] open = [.. NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                    && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    && n.GetIPProperties().GatewayAddresses.Count > 0)
                .Select(n => n.NetworkInterfaceType)];
            return open.Contains(NetworkInterfaceType.Wireless80211) ? NetworkLink.Wireless
                : open.Length > 0 ? NetworkLink.Wired : NetworkLink.None;
        }
        catch (NetworkInformationException)
        {
            return NetworkLink.None;
        }
    }

    private const byte NoBattery = 128;

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte OnMains;
        public byte Flags;
        public byte Percent;
        public byte Saver;
        public int Seconds;
        public int FullSeconds;
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(out PowerStatus status);
}
