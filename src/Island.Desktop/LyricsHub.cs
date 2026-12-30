using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Island.Core.Media;

namespace Island.Desktop;

/// <summary>
/// Words for the song on an open Music page, from lrclib.net. Nothing is asked before a page wants them, so a song that
/// nobody looks at is never sent. Kept in memory only. Dispatcher-owned.
/// </summary>
internal sealed class LyricsHub : IDisposable
{
    private const int MaximumBytes = 1024 * 1024, MaximumKept = 30;

    private static readonly Uri Service = new("https://lrclib.net/api/get");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15), Again = TimeSpan.FromMinutes(1);

    private readonly TimeProvider _clock;
    private readonly HttpClient _client;
    private readonly Dictionary<LyricsQuery, LyricSheet?> _known = [];
    private readonly Queue<LyricsQuery> _order = [];
    private CancellationTokenSource? _loading;
    private LyricsQuery? _asked;
    private (LyricsQuery Query, DateTimeOffset At)? _failed;

    public LyricsHub(TimeProvider clock, HttpMessageHandler? handler = null)
    {
        _clock = clock;
        // Without cookies, a referrer or a name for this app. Redirects would send the song somewhere else.
        _client = new HttpClient(handler ?? new SocketsHttpHandler
        {
            UseCookies = false, AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All,
        })
        { Timeout = Patience, MaxResponseContentBufferSize = MaximumBytes };
    }

    /// <summary>The words that were asked for are here.</summary>
    public event Action? Changed;

    public bool IsEnabled { get; private set; }

    /// <summary>The last request, for tests.</summary>
    internal Task Work { get; private set; } = Task.CompletedTask;

    public void Apply(bool enabled)
    {
        if (IsEnabled == enabled)
        {
            return;
        }

        IsEnabled = enabled;
        if (!enabled)
        {
            Cancel();
            _known.Clear();
            _order.Clear();
            _failed = null;
        }

        Changed?.Invoke();
    }

    /// <summary>What is known now. Asks the service the first time, and raises <see cref="Changed"/> when it answers.</summary>
    public LyricSheet? For(NowPlaying song)
    {
        if (!IsEnabled || LyricsQuery.For(song) is not { } query)
        {
            return null;
        }

        if (_known.TryGetValue(query, out LyricSheet? sheet))
        {
            return sheet;
        }

        if (query != _asked && !(_failed is { } failed && failed.Query == query && _clock.GetUtcNow() - failed.At < Again))
        {
            Cancel();
            _asked = query;
            Work = LoadAsync(query, (_loading = new CancellationTokenSource()).Token);
        }

        return null;
    }

    public void Dispose()
    {
        Cancel();
        _client.Dispose();
    }

    private void Cancel()
    {
        _loading?.Cancel();
        _loading = null;
        _asked = null;
    }

    private async Task LoadAsync(LyricsQuery query, CancellationToken stop)
    {
        LyricSheet? sheet = null;
        bool answered = false;
        await Task.Yield(); // The page that asked is still being drawn, so even an instant answer comes after it.
        try
        {
            using HttpResponseMessage response = await _client.GetAsync(new Uri(Service, query.ToQueryString()), stop);
            answered = response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound;
            if (response.IsSuccessStatusCode)
            {
                sheet = Read(await response.Content.ReadAsByteArrayAsync(stop));
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or JsonException)
        {
            // The message can contain the name of the song, so it is dropped here.
        }

        if (stop.IsCancellationRequested)
        {
            return; // Another song took over.
        }

        _asked = null;
        if (!answered)
        {
            _failed = (query, _clock.GetUtcNow());
            return;
        }

        if (_order.Count == MaximumKept)
        {
            _ = _known.Remove(_order.Dequeue());
        }

        _known[query] = sheet;
        _order.Enqueue(query);
        if (sheet is not null)
        {
            Changed?.Invoke();
        }
    }

    private static LyricSheet? Read(byte[] json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("syncedLyrics", out JsonElement words) && words.ValueKind == JsonValueKind.String
                ? LyricSheet.Parse(words.GetString()) : null;
    }
}
