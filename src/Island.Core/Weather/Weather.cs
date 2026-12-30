using System.Globalization;

namespace Island.Core.Weather;

/// <summary>What the sky looks like, as far as a small picture can tell.</summary>
public enum Sky { Clear, PartlyCloudy, Cloudy, Fog, Rain, Snow, Thunder }

/// <summary>
/// Where the weather is asked for. The user picks it, Island never looks for the PC. Two decimals are about a
/// kilometre, which is plenty for weather and says less than a full position.
/// </summary>
public sealed record WeatherPlace
{
    public const int MaximumName = 80;

    public WeatherPlace(string name, double latitude, double longitude)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Math.Abs(latitude), 90, nameof(latitude));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(Math.Abs(longitude), 180, nameof(longitude));
        (Name, Latitude, Longitude) = (name, Math.Round(latitude, 2), Math.Round(longitude, 2));
    }

    public string Name { get; }

    public double Latitude { get; }

    public double Longitude { get; }
}

/// <summary>One answer to a search. The region tells places with the same name apart.</summary>
public sealed record FoundPlace(WeatherPlace Place, string Region);

public sealed record WeatherDay(DateOnly Day, int Code, double High, double Low);

/// <summary>Days start with today at that place.</summary>
public sealed record WeatherReport(double Celsius, int Code, bool IsNight, IReadOnlyList<WeatherDay> Days);

public static class WeatherText
{
    /// <summary>The numbers are those of the World Meteorological Organization.</summary>
    public static Sky SkyOf(int code) => code switch
    {
        0 or 1 => Sky.Clear,
        2 => Sky.PartlyCloudy,
        45 or 48 => Sky.Fog,
        (>= 51 and <= 67) or (>= 80 and <= 82) => Sky.Rain,
        (>= 71 and <= 77) or 85 or 86 => Sky.Snow,
        >= 95 and <= 99 => Sky.Thunder,
        _ => Sky.Cloudy,
    };

    public static string Describe(int code) => code switch
    {
        0 => "Clear",
        1 => "Mostly clear",
        2 => "Partly cloudy",
        3 => "Cloudy",
        45 or 48 => "Fog",
        >= 51 and <= 57 => "Drizzle",
        >= 61 and <= 67 => "Rain",
        >= 71 and <= 77 => "Snow",
        >= 80 and <= 82 => "Showers",
        85 or 86 => "Snow showers",
        >= 95 and <= 99 => "Thunderstorm",
        _ => "Weather",
    };

    /// <summary>"21°". Never "-0°".</summary>
    public static string Degrees(double celsius, bool metric)
    {
        int shown = (int)Math.Round(metric ? celsius : (celsius * 9 / 5) + 32, MidpointRounding.AwayFromZero);
        return $"{shown.ToString(CultureInfo.InvariantCulture)}°";
    }
}
