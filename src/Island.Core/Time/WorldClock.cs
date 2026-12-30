using System.Globalization;

namespace Island.Core.Time;

/// <summary>The time somewhere else.</summary>
public sealed record WorldClock(string Id, string City, TimeZoneInfo Zone)
{
    public const int Maximum = 4, MaximumId = 64;

    /// <summary>What Settings offers. The names of the zones are those of the IANA time zone database.</summary>
    public static IReadOnlyList<(string Id, string City, string Country)> Cities { get; } =
    [
        ("Africa/Johannesburg", "Johannesburg", "South Africa"), ("Africa/Lagos", "Lagos", "Nigeria"), ("Africa/Nairobi", "Nairobi", "Kenya"),
        ("Africa/Cairo", "Cairo", "Egypt"), ("America/Anchorage", "Anchorage", "USA"), ("America/Argentina/Buenos_Aires", "Buenos Aires", "Argentina"),
        ("America/Bogota", "Bogota", "Colombia"), ("America/Chicago", "Chicago", "USA"), ("America/Denver", "Denver", "USA"),
        ("America/Halifax", "Halifax", "Canada"), ("America/Lima", "Lima", "Peru"), ("America/Los_Angeles", "Los Angeles", "USA"),
        ("America/Mexico_City", "Mexico City", "Mexico"), ("America/New_York", "New York", "USA"), ("America/Phoenix", "Phoenix", "USA"),
        ("America/Santiago", "Santiago", "Chile"), ("America/Sao_Paulo", "Sao Paulo", "Brazil"), ("America/Toronto", "Toronto", "Canada"),
        ("America/Vancouver", "Vancouver", "Canada"), ("Asia/Bangkok", "Bangkok", "Thailand"), ("Asia/Dhaka", "Dhaka", "Bangladesh"),
        ("Asia/Dubai", "Dubai", "United Arab Emirates"), ("Asia/Hong_Kong", "Hong Kong", "China"), ("Asia/Jakarta", "Jakarta", "Indonesia"),
        ("Asia/Karachi", "Karachi", "Pakistan"), ("Asia/Kathmandu", "Kathmandu", "Nepal"), ("Asia/Kolkata", "Kolkata", "India"),
        ("Asia/Manila", "Manila", "Philippines"), ("Asia/Riyadh", "Riyadh", "Saudi Arabia"), ("Asia/Saigon", "Ho Chi Minh City", "Vietnam"),
        ("Asia/Seoul", "Seoul", "South Korea"), ("Asia/Shanghai", "Shanghai", "China"), ("Asia/Singapore", "Singapore", "Singapore"),
        ("Asia/Taipei", "Taipei", "Taiwan"), ("Asia/Tehran", "Tehran", "Iran"), ("Asia/Tokyo", "Tokyo", "Japan"),
        ("Atlantic/Reykjavik", "Reykjavik", "Iceland"), ("Australia/Adelaide", "Adelaide", "Australia"), ("Australia/Brisbane", "Brisbane", "Australia"),
        ("Australia/Perth", "Perth", "Australia"), ("Australia/Sydney", "Sydney", "Australia"), ("Europe/Amsterdam", "Amsterdam", "Netherlands"),
        ("Europe/Athens", "Athens", "Greece"), ("Europe/Berlin", "Berlin", "Germany"), ("Europe/Brussels", "Brussels", "Belgium"),
        ("Europe/Bucharest", "Bucharest", "Romania"), ("Europe/Budapest", "Budapest", "Hungary"), ("Europe/Copenhagen", "Copenhagen", "Denmark"),
        ("Europe/Dublin", "Dublin", "Ireland"), ("Europe/Helsinki", "Helsinki", "Finland"), ("Europe/Istanbul", "Istanbul", "Turkey"),
        ("Europe/Kiev", "Kyiv", "Ukraine"), ("Europe/Lisbon", "Lisbon", "Portugal"), ("Europe/London", "London", "United Kingdom"),
        ("Europe/Madrid", "Madrid", "Spain"), ("Europe/Oslo", "Oslo", "Norway"), ("Europe/Paris", "Paris", "France"),
        ("Europe/Prague", "Prague", "Czechia"), ("Europe/Rome", "Rome", "Italy"), ("Europe/Stockholm", "Stockholm", "Sweden"),
        ("Europe/Vienna", "Vienna", "Austria"), ("Europe/Vilnius", "Vilnius", "Lithuania"), ("Europe/Warsaw", "Warsaw", "Poland"),
        ("Europe/Zurich", "Zurich", "Switzerland"), ("Pacific/Auckland", "Auckland", "New Zealand"), ("Pacific/Honolulu", "Honolulu", "USA"),
        ("Etc/UTC", "UTC", "World time"),
    ];

    /// <summary>Null when this PC does not know the zone. Any zone can be written into the settings file by hand.</summary>
    public static WorldClock? Find(string id)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(id, out TimeZoneInfo? zone))
        {
            return null;
        }

        string city = Cities.FirstOrDefault(c => c.Id == id).City ?? id[(id.LastIndexOf('/') + 1)..].Replace('_', ' ');
        return new WorldClock(id, city, zone);
    }

    /// <summary>"Same time", "+4 h 30 min" or "Tomorrow, +9 h", seen from here.</summary>
    public string Describe(DateTimeOffset now, TimeZoneInfo here)
    {
        ArgumentNullException.ThrowIfNull(here);
        TimeSpan ahead = Zone.GetUtcOffset(now) - here.GetUtcOffset(now), size = ahead.Duration();
        string minutes = size.Minutes == 0 ? string.Empty : $"{size.Minutes} min";
        string difference = size == TimeSpan.Zero ? "Same time"
            : $"{(ahead > TimeSpan.Zero ? "+" : "−")}{string.Join(' ', new[] { size.Hours == 0 && size.Days == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{(int)size.TotalHours} h"), minutes }.Where(p => p.Length > 0))}";
        return (TimeText.Day(now, Zone).DayNumber - TimeText.Day(now, here).DayNumber) switch
        {
            > 0 => $"Tomorrow, {difference}",
            < 0 => $"Yesterday, {difference}",
            _ => difference,
        };
    }
}
