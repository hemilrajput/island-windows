using System.Text;
using Island.Core.Settings;
using Island.Core.Time;

namespace Island.Core.Tests.Time;

public class WorldClockTests
{
    private static readonly TimeZoneInfo Here = WorldClock.Find("Europe/Amsterdam")!.Zone;

    [Fact]
    public void Every_city_is_known_and_offered_once()
    {
        Assert.All(WorldClock.Cities, c => Assert.Equal(c.City, WorldClock.Find(c.Id)?.City));
        Assert.Equal(WorldClock.Cities.Count, WorldClock.Cities.Select(c => c.Id).Distinct().Count());
        Assert.Equal(WorldClock.Cities.Count, WorldClock.Cities.Select(c => c.City).Distinct().Count());
        Assert.Null(WorldClock.Find("Mars/Base_One"));
        Assert.Equal("St Johns", WorldClock.Find("America/St_Johns")!.City); // Written by hand.
    }

    [Theory]
    [InlineData("Europe/Paris", "2026-01-10T12:00Z", "Same time")]
    [InlineData("Asia/Tokyo", "2026-01-10T12:00Z", "+8 h")]
    [InlineData("Asia/Tokyo", "2026-01-10T18:00Z", "Tomorrow, +8 h")]
    [InlineData("Asia/Tokyo", "2026-07-10T12:00Z", "+7 h")] // Summer time here, none there.
    [InlineData("America/Los_Angeles", "2026-01-10T05:00Z", "Yesterday, −9 h")]
    [InlineData("Asia/Kolkata", "2026-01-10T12:00Z", "+4 h 30 min")]
    public void Says_how_far_away_the_time_is(string id, string now, string expected) =>
        Assert.Equal(expected, WorldClock.Find(id)!.Describe(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture), Here));

    [Fact]
    public void Settings_keep_the_order_and_reject_a_wrong_list()
    {
        Assert.DoesNotContain("worldClocks", Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        string[] zones = ["Asia/Tokyo", "Mars/Base_One", "Etc/UTC"];
        Assert.Equal(zones, SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { WorldClocks = zones })).Settings!.WorldClocks);
        foreach (string bad in new[] { "true", "[1]", """[""]""", """["a","a"]""", """["a","b","c","d","e"]""" })
        {
            Assert.Equal(SettingsReadStatus.Invalid, SettingsJson.Read(Encoding.UTF8.GetBytes($$"""{"schemaVersion":1,"worldClocks":{{bad}}}""")).Status);
        }
    }
}
