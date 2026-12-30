using System.Text;
using Island.Core.Settings;
using Island.Core.Weather;

namespace Island.Core.Tests.Weather;

public class WeatherTests
{
    private const string Forecast = """
        {"current":{"time":"2026-05-04T09:00","temperature_2m":-0.4,"weather_code":61,"is_day":0},
         "daily":{"time":["2026-05-04","2026-05-05"],"weather_code":[61,0],"temperature_2m_max":[11.5,20.1],"temperature_2m_min":[5.6,-3]}}
        """;

    [Fact]
    public void Reads_a_report()
    {
        WeatherReport report = WeatherService.ReadForecast(Encoding.UTF8.GetBytes(Forecast))!;
        Assert.Equal((-0.4, 61, true), (report.Celsius, report.Code, report.IsNight));
        Assert.Equal([new WeatherDay(new DateOnly(2026, 5, 4), 61, 11.5, 5.6), new WeatherDay(new DateOnly(2026, 5, 5), 0, 20.1, -3)], report.Days);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"error":true,"reason":"made up"}""")]
    [InlineData("""{"current":{"temperature_2m":900,"weather_code":1,"is_day":1},"daily":{"time":[],"weather_code":[],"temperature_2m_max":[],"temperature_2m_min":[]}}""")]
    [InlineData("""{"current":{"temperature_2m":9,"weather_code":1,"is_day":1},"daily":{"time":["2026-05-04"],"weather_code":[],"temperature_2m_max":[],"temperature_2m_min":[]}}""")]
    [InlineData("""{"current":{"temperature_2m":9,"weather_code":1,"is_day":1},"daily":{"time":["soon"],"weather_code":[1],"temperature_2m_max":[1],"temperature_2m_min":[1]}}""")]
    [InlineData("""{"current":{"temperature_2m":null,"weather_code":1,"is_day":1},"daily":{"time":[],"weather_code":[],"temperature_2m_max":[],"temperature_2m_min":[]}}""")]
    public void Anything_else_is_not_a_report(string json) => Assert.Null(WeatherService.ReadForecast(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void Reads_places_and_drops_impossible_ones()
    {
        IReadOnlyList<FoundPlace> found = WeatherService.ReadPlaces(Encoding.UTF8.GetBytes("""
            {"results":[{"name":"Sample","latitude":12.34567,"longitude":-98.76543,"admin1":"North","country":"Exampleland"},
                        {"name":"Bare\u202E","latitude":1,"longitude":2},{"name":"Nowhere","latitude":91,"longitude":0},{"name":"","latitude":1,"longitude":1}]}
            """))!;
        Assert.Equal(
            [new FoundPlace(new WeatherPlace("Sample", 12.35, -98.77), "North, Exampleland"), new FoundPlace(new WeatherPlace("Bare", 1, 2), "")], found);
        Assert.Empty(WeatherService.ReadPlaces("""{"generationtime_ms":0.1}"""u8.ToArray())!);
        Assert.Null(WeatherService.ReadPlaces("""{"results":[{"name":"Sample"}]}"""u8.ToArray()));
        Assert.Null(WeatherService.ReadPlaces("<html>"u8.ToArray()));
    }

    [Fact]
    public void Questions_carry_the_place_and_nothing_else()
    {
        Assert.Equal(
            "https://geocoding-api.open-meteo.com/v1/search?name=New%20York%26count%3D9&count=6&language=en&format=json",
            WeatherService.Search(" New York&count=9 ")!.AbsoluteUri);
        Assert.Null(WeatherService.Search(" a "));
        string address = WeatherService.Forecast(new WeatherPlace("Secret", 12.34567, -98.7)).AbsoluteUri;
        Assert.StartsWith("https://api.open-meteo.com/v1/forecast?latitude=12.35&longitude=-98.7&current=", address);
        Assert.DoesNotContain("Secret", address);
    }

    [Theory]
    [InlineData(-0.4, true, "0°")]
    [InlineData(-0.5, true, "-1°")]
    [InlineData(21.5, true, "22°")]
    [InlineData(21.5, false, "71°")]
    [InlineData(-40, false, "-40°")]
    public void Degrees_are_whole_numbers(double celsius, bool metric, string expected) => Assert.Equal(expected, WeatherText.Degrees(celsius, metric));

    [Fact]
    public void Every_known_code_has_words_and_a_picture()
    {
        int[] codes = [0, 1, 2, 3, 45, 48, 51, 53, 55, 56, 57, 61, 63, 65, 66, 67, 71, 73, 75, 77, 80, 81, 82, 85, 86, 95, 96, 99];
        Assert.All(codes, c => Assert.NotEqual("Weather", WeatherText.Describe(c)));
        Assert.Equal(Enum.GetValues<Sky>(), codes.Select(WeatherText.SkyOf).Distinct().Order());
        Assert.Equal((Sky.Cloudy, "Weather"), (WeatherText.SkyOf(1234), WeatherText.Describe(1234)));
    }

    [Fact]
    public void Settings_keep_the_place_and_reject_impossible_ones()
    {
        Assert.Null(IslandSettings.Default.Weather);
        Assert.DoesNotContain("weather", Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        IslandSettings settings = IslandSettings.Default with { Weather = new WeatherPlace("Sample", 12.345, -98.7) };
        Assert.Equal(settings.Weather, SettingsJson.Read(SettingsJson.Write(settings)).Settings!.Weather);
        foreach (string bad in new[] { "true", "{}", """{"name":"x","latitude":91,"longitude":0}""", """{"name":"x","latitude":1,"longitude":0,"more":1}""", """{"name":"","latitude":1,"longitude":0}""" })
        {
            Assert.Equal(SettingsReadStatus.Invalid, SettingsJson.Read(Encoding.UTF8.GetBytes($$"""{"schemaVersion":1,"weather":{{bad}}}""")).Status);
        }
    }
}
