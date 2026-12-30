using System.Globalization;
using System.Text.Json;
using Island.Core.Media;

namespace Island.Core.Weather;

/// <summary>What Island asks open-meteo.com and how it reads the answers. They come from outside, so nothing in them is trusted.</summary>
public static class WeatherService
{
    /// <summary>Today and the three days after it.</summary>
    public const int Days = 4;

    private const int MaximumPlaces = 6, ShortestSearch = 2;

    /// <summary>Null when there is too little to search for.</summary>
    public static Uri? Search(string? text)
    {
        string name = NowPlaying.Clean(text);
        return name.Length < ShortestSearch ? null
            : new Uri($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name)}&count={MaximumPlaces}&language=en&format=json");
    }

    public static Uri Forecast(WeatherPlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return new Uri(string.Create(CultureInfo.InvariantCulture,
            $"https://api.open-meteo.com/v1/forecast?latitude={place.Latitude:0.##}&longitude={place.Longitude:0.##}&current=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days={Days}"));
    }

    /// <summary>Null when it is not an answer. Empty when no place has that name.</summary>
    public static IReadOnlyList<FoundPlace>? ReadPlaces(ReadOnlyMemory<byte> json) => Read(json, root =>
    {
        var places = new List<FoundPlace>();
        if (!root.TryGetProperty("results", out JsonElement results))
        {
            return places;
        }

        foreach (JsonElement item in results.EnumerateArray().Take(MaximumPlaces))
        {
            string name = Text(item, "name");
            double latitude = item.GetProperty("latitude").GetDouble(), longitude = item.GetProperty("longitude").GetDouble();
            if (name.Length is > 0 and <= WeatherPlace.MaximumName && Math.Abs(latitude) <= 90 && Math.Abs(longitude) <= 180)
            {
                string region = string.Join(", ", new[] { Text(item, "admin1"), Text(item, "country") }.Where(t => t.Length > 0 && t != name));
                places.Add(new FoundPlace(new WeatherPlace(name, latitude, longitude), region));
            }
        }

        return places;
    });

    /// <summary>Null when it is not a report.</summary>
    public static WeatherReport? ReadForecast(ReadOnlyMemory<byte> json) => Read(json, root =>
    {
        JsonElement now = root.GetProperty("current"), daily = root.GetProperty("daily");
        JsonElement days = daily.GetProperty("time"), codes = daily.GetProperty("weather_code");
        JsonElement highs = daily.GetProperty("temperature_2m_max"), lows = daily.GetProperty("temperature_2m_min");
        var list = new List<WeatherDay>();
        for (int i = 0; i < Math.Min(days.GetArrayLength(), Days); i++)
        {
            list.Add(new WeatherDay(
                DateOnly.ParseExact(days[i].GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                codes[i].GetInt32(), Degrees(highs[i]), Degrees(lows[i])));
        }

        return new WeatherReport(Degrees(now.GetProperty("temperature_2m")), now.GetProperty("weather_code").GetInt32(), now.GetProperty("is_day").GetInt32() == 0, list);
    });

    private static T? Read<T>(ReadOnlyMemory<byte> json, Func<JsonElement, T> read) where T : class
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            return read(document.RootElement);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException
            or FormatException or IndexOutOfRangeException)
        {
            return null; // Missing parts, other kinds of values and lists of different lengths.
        }
    }

    private static string Text(JsonElement item, string key) =>
        item.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String ? NowPlaying.Clean(value.GetString()) : string.Empty;

    /// <summary>No place on Earth is outside this range.</summary>
    private static double Degrees(JsonElement value) =>
        value.GetDouble() is >= -100 and <= 70 and var degrees ? degrees : throw new FormatException();
}
