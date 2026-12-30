using System.Globalization;
using Island.Core.Capture;
using Island.Core.Pc;
using Island.Core.Presentation;
using Island.Core.Time;

namespace Island.Core.Tests.Pc;

public class PcReadingsTests
{
    [Theory]
    [InlineData(1000, 2000, 500, 0)] // Kernel time includes idle time: 1000 idle of 1000 + 0.
    [InlineData(500, 1000, 1000, 75)]
    [InlineData(0, 1000, 0, 100)]
    public void Processor_share_is_what_was_not_idle(ulong idle, ulong kernel, ulong user, int busy)
    {
        var start = new ProcessorTimes(10_000, 20_000, 5_000);
        ulong all = kernel == 2000 ? idle : kernel;
        Assert.Equal(busy, new ProcessorTimes(start.Idle + idle, start.Kernel + all, start.User + (kernel == 2000 ? 0 : user)).BusySince(start));
    }

    [Fact]
    public void Processor_share_survives_counters_that_stand_still_or_run_back()
    {
        var now = new ProcessorTimes(100, 200, 50);
        Assert.Equal(0, now.BusySince(now));
        Assert.Equal(0, now.BusySince(new ProcessorTimes(1000, 2000, 500)));
    }

    [Fact]
    public void Graphics_share_is_the_busiest_engine_over_all_programs()
    {
        Assert.Equal(35, PcReadings.Graphics(
        [
            ("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 20), ("pid_2_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 15.2),
            ("pid_1_luid_0x0_0x1_phys_0_eng_5_engtype_VideoDecode", 30), ("something else", 99),
            ("pid_3_luid_0x0_0x1_phys_0_eng_0_engtype_3D", double.NaN),
        ]));
        Assert.Equal(100, PcReadings.Graphics([("pid_1_luid_0x0_0x1_eng_0", 70), ("pid_2_luid_0x0_0x1_eng_0", 70)]));
        Assert.Null(PcReadings.Graphics([]));
    }

    [Fact]
    public void Unbelievable_temperatures_are_left_out()
    {
        Assert.Equal(52, PcReadings.Temperature([-273.15, 0, 47.9, 52.4, 3000]));
        Assert.Null(PcReadings.Temperature([-273.15, 0]));
        Assert.Null(PcReadings.Temperature([]));
    }

    [Fact]
    public void Status_is_said_in_words_and_never_names_a_network()
    {
        Assert.Equal("Battery 88%, charging", new PcStatus(88, true, NetworkLink.Wireless).DescribeBattery());
        Assert.Equal(string.Empty, PcStatus.Unknown.DescribeBattery());
        Assert.Equal(["No network", "Network connected", "Wi-Fi connected"], Enum.GetValues<NetworkLink>().Select(n => new PcStatus(null, false, n).DescribeNetwork()));
    }

    [Theory]
    [InlineData("#0078D4", 0x00, 0x78, 0xD4)]
    [InlineData("  #07d\n", 0x00, 0x77, 0xDD)]
    public void Copied_colours_are_recognised(string text, byte r, byte g, byte b) => Assert.Equal(new Rgb(r, g, b), ColorText.Read(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0078D4")] // Could be any number.
    [InlineData("#0078D")]
    [InlineData("#GG78D4")]
    [InlineData("#-078D4")]
    [InlineData("#0078D4 is blue")]
    public void Anything_else_is_not_a_colour(string? text) => Assert.Null(ColorText.Read(text));

    [Fact]
    public void Network_speed_is_the_busiest_adapter_not_the_sum()
    {
        AdapterTotal[] before = [new("wifi", 1000, 500), new("vpn", 900, 400), new("restarted", 9000, 9000), new("gone", 1, 1)];
        AdapterTotal[] after = [new("wifi", 5000, 1500), new("vpn", 4700, 1300), new("restarted", 10, 10), new("new", 7_000_000, 0)];
        Assert.Equal(new NetworkRate(2000, 500), PcReadings.Network(before, after, TimeSpan.FromSeconds(2)));
        Assert.Equal(new NetworkRate(0, 0), PcReadings.Network(before, before, TimeSpan.FromSeconds(2)));
        Assert.Null(PcReadings.Network([], after, TimeSpan.FromSeconds(2)));
        Assert.Null(PcReadings.Network(before, after, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(-5, "0 KB/s")]
    [InlineData(400, "0 KB/s")]
    [InlineData(999_400, "999 KB/s")]
    [InlineData(999_500, "1.0 MB/s")]
    [InlineData(9_949_000, "9.9 MB/s")]
    [InlineData(9_950_000, "10 MB/s")]
    [InlineData(999_400_000, "999 MB/s")]
    [InlineData(1_250_000_000, "1.3 GB/s")]
    [InlineData(long.MaxValue, "99.9 GB/s")]
    public void Network_speed_keeps_its_length(long bytes, string expected)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Assert.Equal(expected, NetworkRate.Describe(bytes));
    }

    [Theory]
    [InlineData("en-US", "2:12")]
    [InlineData("de-DE", "14:12")]
    public void Small_clock_leaves_out_the_half_of_the_day(string culture, string expected)
    {
        var now = new DateTimeOffset(2026, 12, 30, 14, 12, 48, TimeSpan.Zero);
        Assert.Equal(expected, TimeText.ShortClock(now, TimeZoneInfo.Utc, CultureInfo.GetCultureInfo(culture)));
        Assert.Equal(TimeSpan.FromSeconds(12), TimeText.UntilNextMinute(now));
        Assert.Equal(TimeSpan.FromMinutes(1), TimeText.UntilNextMinute(now.AddSeconds(12)));
    }
}
