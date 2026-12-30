using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Settings;
using Island.Core.Weather;
using Island.Desktop;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

/// <summary>A made-up service answers. Nothing leaves the PC.</summary>
[Collection("Windows")]
public class WeatherTests
{
    private static readonly WeatherPlace Place = new("Secret-town", 12.34, 56.78);

    [Theory]
    [InlineData(1920)]
    [InlineData(360)]
    public void Home_shows_the_weather_and_names_the_place_only_with_details(int width) => Run(() =>
    {
        var service = new Service();
        using var weather = new WeatherHub(TimeProvider.System, Dispatcher.CurrentDispatcher, service);
        using var desk = new Desk(width, styled: true, IslandShape.Attached, weather: weather);
        weather.Changed += desk.Windows.Refresh;
        weather.Apply(Place);
        desk.Pc.Apply(true); // This is what switches Home on.
        Assert.Empty(service.Asked); // Nobody is looking.
        desk.Expand(true);
        Click(desk.Open.HomeButton);
        Click(desk.Closed.HomeButton);
        Assert.Equal("Loading…", desk.Open.Home.WeatherNote.Text);
        double before = desk.Open.Destination.Height;
        RecordingTests.WaitFor(() => weather.Report is not null);
        Settle(desk);
        Fits(desk.Details);
        Fits(desk.Counts);
        Assert.Equal(before, desk.Open.Destination.Height); // Nothing moved.
        Assert.Single(service.Asked); // One question for both displays.
        Assert.True(desk.Open.Home.WeatherNow.IsVisible && desk.Closed.Home.WeatherNow.IsVisible);
        Assert.Equal(("Rain", "Rain"), (desk.Open.Home.WeatherWords.Text, desk.Closed.Home.WeatherWords.Text));
        Assert.StartsWith("Secret-town · ", desk.Open.Home.WeatherNote.Text);
        Assert.DoesNotContain("Secret", desk.Closed.Home.WeatherNote.Text + AutomationProperties.GetName(desk.Closed.Home.WeatherRow));
        Assert.Equal(width == 1920, desk.Open.Home.WeatherDays.IsVisible);
        Assert.Equal(3, desk.Open.Home.WeatherDays.Children.Count);
        Assert.True(weather.IsWaiting);

        desk.Expand(false);
        Assert.False(weather.IsWaiting); // Nobody is looking any more.
        Assert.Equal(string.Empty, desk.Open.Home.WeatherNote.Text);
        weather.Apply(null);
        desk.Expand(true);
        Click(desk.Open.HomeButton);
        Assert.False(desk.Open.Home.WeatherRow.IsVisible);
    });

    [Fact]
    public void Asks_every_half_hour_and_sooner_after_a_failure() => Run(() =>
    {
        var service = new Service();
        var clock = new ManualClock();
        using var weather = new WeatherHub(clock, Dispatcher.CurrentDispatcher, service);
        weather.Apply(Place);
        Look(0);
        Look(29);
        Assert.Single(service.Asked);
        Look(2);
        Assert.Equal(2, service.Asked.Count);

        service.Status = HttpStatusCode.ServiceUnavailable;
        Look(31);
        Look(4);
        Assert.Equal(3, service.Asked.Count);
        Assert.False(weather.HasFailed); // An hour old is still useful.
        Look(180);
        Assert.True(weather.HasFailed);
        Assert.Null(weather.Report);
        service.Status = HttpStatusCode.OK;
        Look(6);
        Assert.False(weather.HasFailed);

        weather.Apply(Place with { });
        Assert.NotNull(weather.Report); // The same place.
        weather.Apply(new WeatherPlace("Other", 1, 2));
        Assert.Null(weather.Report);
        Assert.Contains("latitude=12.34&longitude=56.78", service.Asked[^1]);

        // Waits this many minutes, then looks once.
        void Look(int minutes)
        {
            clock.Now += TimeSpan.FromMinutes(minutes);
            weather.SetViewer(this, true);
            RecordingTests.WaitFor(() => weather.Work.IsCompleted);
            weather.SetViewer(this, false);
        }
    });

    [Fact]
    public void Search_tells_no_answer_from_no_place() => Run(() =>
    {
        var service = new Service { Body = """{"results":[{"name":"Sample","latitude":1,"longitude":2,"country":"Exampleland"}]}""" };
        using var weather = new WeatherHub(TimeProvider.System, Dispatcher.CurrentDispatcher, service);
        Assert.Equal("Sample", Assert.Single(Search("Sam")!).Place.Name);
        Assert.Empty(Search(" ")!);
        Assert.Single(service.Asked);
        service.Status = HttpStatusCode.BadGateway;
        Assert.Null(Search("Sam"));

        IReadOnlyList<FoundPlace>? Search(string text)
        {
            Task<IReadOnlyList<FoundPlace>?> search = weather.SearchAsync(text);
            RecordingTests.WaitFor(() => search.IsCompleted);
            return search.Result;
        }
    });

    [Theory]
    [InlineData(1920, 2)]
    [InlineData(360, 1)]
    public void World_clocks_need_nothing_else_and_show_on_every_display(int width, int columns) => Run(() =>
    {
        using var desk = new Desk(width, styled: true, IslandShape.Attached);
        desk.Expand(true);
        Assert.False(desk.Closed.TimeButton.IsVisible);
        desk.Time.SetClocks(["Asia/Tokyo", "Mars/Base_One", "Etc/UTC"]);
        desk.Windows.Refresh();
        foreach (IslandWindow window in (IslandWindow[])[desk.Open, desk.Closed])
        {
            Click(window.TimeButton);
            Settle(desk);
            Assert.True(window.Time.WorldPart.IsVisible && window.Time.IsTicking);
            Assert.False(window.Time.ReminderPart.IsVisible);
            Assert.Equal(columns, window.Time.WorldColumns);
            Assert.Equal(["Tokyo", "UTC"], window.Time.World.Items.Cast<WorldRow>().Select(r => r.City));
            Assert.Equal("Same time", window.Time.World.Items.Cast<WorldRow>().Last().Note); // This made-up PC is on UTC.
        }

        Fits(desk.Details);
        Fits(desk.Counts);
        desk.Time.SetClocks([]);
        desk.Windows.Refresh();
        Assert.False(desk.Open.TimeButton.IsVisible);
    });

    [Fact]
    public void Settings_find_a_city_and_keep_four_clocks() => Run(() =>
    {
        string folder = Path.Combine(Path.GetTempPath(), $"island-test-{Guid.NewGuid():N}");
        try
        {
            using var service = new SettingsService(new SettingsStore(folder), Dispatcher.CurrentDispatcher);
            IReadOnlyList<FoundPlace>? answer = null;
            var window = new SettingsWindow(service) { FindPlaces = _ => Task.FromResult(answer) };
            service.Changed += Show;
            Show();
            Assert.Equal(Visibility.Collapsed, window.RemoveWeather.Visibility);
            Click(window.FindPlace);
            Assert.StartsWith("The weather service didn't answer.", window.PlaceNote.Text);
            answer = [];
            Click(window.FindPlace);
            Assert.StartsWith("No city with that name.", window.PlaceNote.Text);
            answer = [new(Place, "North"), new(new WeatherPlace("Other", 1, 2), "")];
            Click(window.FindPlace);
            Assert.Null(service.Current.Weather); // The user decides which one.
            Assert.Equal(2, window.PlaceList.Children.Count);
            Click((Button)window.PlaceList.Children[0]);
            Assert.Equal(Place, service.Current.Weather);
            Assert.Equal(("Weather for Secret-town", 0), (window.WeatherStatus.Text, window.PlaceList.Children.Count));
            Click(window.RemoveWeather);
            Assert.Null(service.Current.Weather);

            for (int i = 0; i < 5; i++)
            {
                window.CityChoice.SelectedIndex = i;
                window.AddCity.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); // Even without the button being enabled.
            }

            Assert.Equal(4, service.Current.WorldClocks.Count);
            Assert.False(window.AddCity.IsEnabled);
            Assert.Equal("Remove Adelaide", AutomationProperties.GetName(window.ClockList.Children[0]));
            Click((Button)window.ClockList.Children[0]);
            Assert.Equal(3, service.Current.WorldClocks.Count);
            Assert.True(window.AddCity.IsEnabled);

            void Show() => window.Update(new Topology(1, []), null);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    });

    private sealed class Service : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public string Body { get; set; } = """
            {"current":{"temperature_2m":8.2,"weather_code":61,"is_day":1},
             "daily":{"time":["2026-05-04","2026-05-05","2026-05-06","2026-05-07"],"weather_code":[61,2,95,71],"temperature_2m_max":[11,20,15,-2],"temperature_2m_min":[5,9,8,-11]}}
            """;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Empty(request.Headers); // Nothing that says who asks.
            Asked.Add(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Body) });
        }
    }
}
