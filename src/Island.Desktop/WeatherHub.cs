using System.Net.Http;
using System.Windows.Threading;
using Island.Core.Weather;

namespace Island.Desktop;

/// <summary>
/// The weather at one place the user chose, from open-meteo.com. Asked for only while a Home page can be seen, and at
/// most every half hour. Dispatcher-owned.
/// </summary>
internal sealed class WeatherHub : IDisposable
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(30), Again = TimeSpan.FromMinutes(5), Longest = TimeSpan.FromHours(3);

    private readonly TimeProvider _clock;
    private readonly HttpClient _client;
    private readonly DispatcherTimer _next;
    private readonly HashSet<object> _viewers = [];
    private CancellationTokenSource? _loading;
    private DateTimeOffset _due, _read;

    public WeatherHub(TimeProvider clock, Dispatcher dispatcher, HttpMessageHandler? handler = null)
    {
        _clock = clock;
        _client = WebAnswers.Open(handler);
        _next = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
        _next.Tick += (_, _) => Follow();
    }

    public event Action? Changed;

    /// <summary>Null while the feature is off.</summary>
    public WeatherPlace? Place { get; private set; }

    public WeatherReport? Report { get; private set; }

    /// <summary>The last try failed, and there is nothing recent to show.</summary>
    public bool HasFailed { get; private set; }

    public bool IsWaiting => _next.IsEnabled;

    /// <summary>The last request, for tests.</summary>
    internal Task Work { get; private set; } = Task.CompletedTask;

    public void Apply(WeatherPlace? place)
    {
        if (Place == place)
        {
            return;
        }

        _loading?.Cancel();
        (_loading, Place, Report, HasFailed, _due) = (null, place, null, false, default);
        Follow();
        Changed?.Invoke();
    }

    /// <summary>Says whether this view shows the weather now.</summary>
    public void SetViewer(object viewer, bool looking)
    {
        if (looking ? _viewers.Add(viewer) : _viewers.Remove(viewer))
        {
            Follow();
        }
    }

    /// <summary>Null when the service did not answer.</summary>
    public async Task<IReadOnlyList<FoundPlace>?> SearchAsync(string text)
    {
        if (WeatherService.Search(text) is not { } question)
        {
            return [];
        }

        return await _client.AskAsync(question, CancellationToken.None) is { Body: { } body } ? WeatherService.ReadPlaces(body) : null;
    }

    public void Dispose()
    {
        _next.Stop();
        _loading?.Cancel();
        _client.Dispose();
    }

    private void Follow()
    {
        _next.Stop();
        if (Place is not { } place || _viewers.Count == 0 || _loading is not null)
        {
            return;
        }

        TimeSpan wait = _due - _clock.GetUtcNow();
        if (wait > TimeSpan.Zero)
        {
            _next.Interval = wait;
            _next.Start();
            return;
        }

        _loading = new CancellationTokenSource();
        Work = LoadAsync(place, _loading.Token);
    }

    private async Task LoadAsync(WeatherPlace place, CancellationToken stop)
    {
        await Task.Yield(); // The page that asked is still being drawn, so even an instant answer comes after it.
        WeatherReport? report = await _client.AskAsync(WeatherService.Forecast(place), stop) is { Body: { } body } ? WeatherService.ReadForecast(body) : null;
        if (stop.IsCancellationRequested)
        {
            return; // Another place took over.
        }

        DateTimeOffset now = _clock.GetUtcNow();
        _loading = null;
        _due = now + (report is null ? Again : Every);
        if (report is not null)
        {
            (Report, _read) = (report, now);
        }
        else if (now - _read > Longest)
        {
            Report = null; // Old weather looks like new weather.
        }

        HasFailed = Report is null;
        Follow();
        Changed?.Invoke();
    }
}
