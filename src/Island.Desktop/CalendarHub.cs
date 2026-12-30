using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Windows.Threading;
using Island.Core.Time;
using Island.Windows.Shell;

namespace Island.Desktop;

internal enum CalendarState { NoLink, Loading, Ready, Unreachable, Refused, NotACalendar }

/// <summary>
/// Upcoming events from one .ics link, shared by every display. The link works like a password: it is stored
/// encrypted, sent only to its own server over https and never logged or shown. Dispatcher-owned.
/// </summary>
internal sealed class CalendarHub : IDisposable
{
    /// <summary>A link cannot announce changes, so this is the one feature that has to ask again.</summary>
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(30), Longest = TimeSpan.FromHours(4);
    private static readonly TimeSpan Ahead = TimeSpan.FromDays(7), Patience = TimeSpan.FromSeconds(30);

    private readonly TimeProvider _clock;
    private readonly ProtectedFile _file;
    private readonly HttpClient _client;
    private readonly DispatcherTimer _again;
    private CancellationTokenSource? _loading;
    private Uri? _link;
    private EntityTagHeaderValue? _version;
    private string? _text;
    private int _failures;

    public CalendarHub(TimeProvider clock, Dispatcher dispatcher, ProtectedFile file, HttpMessageHandler? handler = null)
    {
        _clock = clock;
        _file = file;
        // Without cookies, stored sign-ins or a referrer. A redirect from https to http is not followed.
        _client = new HttpClient(handler ?? new SocketsHttpHandler
        {
            UseCookies = false, MaxAutomaticRedirections = 5, AutomaticDecompression = DecompressionMethods.All,
        })
        { Timeout = Patience };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("Island");
        _client.DefaultRequestHeaders.Accept.ParseAdd("text/calendar, */*;q=0.1");
        _again = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
        _again.Tick += async (_, _) => await RefreshAsync();
    }

    public event Action? Changed;

    public bool IsEnabled { get; private set; }

    public CalendarState State { get; private set; }

    /// <summary>For Settings, so the user can tell which calendar it is without seeing the secret part.</summary>
    public string? Server => _link?.Host;

    /// <summary>The link could not be saved, so it will be gone after a restart.</summary>
    public bool HasProblem { get; private set; }

    /// <summary>Entries left out because Island does not understand how they repeat.</summary>
    public int Skipped { get; private set; }

    /// <summary>Soonest first, for the next seven days.</summary>
    public IReadOnlyList<CalendarEvent> Events { get; private set; } = [];

    internal bool HasTimer => _again.IsEnabled;

    /// <summary>The next one to get ready for. All-day events have no moment to announce.</summary>
    public CalendarEvent? Next => Events.FirstOrDefault(e => !e.IsAllDay && e.Start > _clock.GetUtcNow());

    public Task ApplyAsync(bool enabled)
    {
        if (IsEnabled == enabled)
        {
            return Task.CompletedTask;
        }

        IsEnabled = enabled;
        Forget();
        if (enabled && _file.TryRead(out byte[] saved) == ProtectedFileState.Read)
        {
            _link = CalendarFeed.ParseLink(Encoding.UTF8.GetString(saved));
        }

        return RefreshAsync();
    }

    /// <summary>False when it is not a secure link. An empty text removes the link.</summary>
    public async Task<bool> SetLinkAsync(string link)
    {
        Uri? address = CalendarFeed.ParseLink(link);
        if (!IsEnabled || (address is null && !string.IsNullOrWhiteSpace(link)))
        {
            return false;
        }

        Forget();
        _link = address;
        HasProblem = !_file.TryWrite(Encoding.UTF8.GetBytes(address?.AbsoluteUri ?? ""));
        await RefreshAsync();
        return true;
    }

    public async Task RefreshAsync()
    {
        _again.Stop();
        _loading?.Cancel();
        if (!IsEnabled || _link is null)
        {
            State = CalendarState.NoLink;
            Changed?.Invoke();
            return;
        }

        var stop = new CancellationTokenSource();
        _loading = stop;
        if (_text is null)
        {
            State = CalendarState.Loading;
            Changed?.Invoke();
        }

        CalendarState state;
        try
        {
            state = await LoadAsync(_link, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return; // Something newer took over.
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException)
        {
            state = CalendarState.Unreachable; // The message can contain the address, so it is dropped here.
        }

        if (stop.IsCancellationRequested)
        {
            return;
        }

        State = state;
        _failures = state == CalendarState.Ready ? 0 : _failures + 1;
        TimeSpan wait = Every * Math.Pow(2, Math.Min(_failures, 3));
        _again.Interval = wait < Longest ? wait : Longest;
        _again.Start();
        Changed?.Invoke();
    }

    public void Dispose()
    {
        _again.Stop();
        _loading?.Cancel();
        _client.Dispose();
    }

    private async Task<CalendarState> LoadAsync(Uri link, CancellationToken stop)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, link);
        if (_version is not null && _text is not null)
        {
            request.Headers.IfNoneMatch.Add(_version);
        }

        using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop);
        string? text = _text;
        EntityTagHeaderValue? version = _version;
        if (response.StatusCode != HttpStatusCode.NotModified)
        {
            if (!response.IsSuccessStatusCode)
            {
                return (int)response.StatusCode is >= 400 and < 500 ? CalendarState.Refused : CalendarState.Unreachable;
            }

            text = await ReadAsync(response.Content, stop);
            version = response.Headers.ETag;
        }

        DateTimeOffset now = _clock.GetUtcNow();
        TimeZoneInfo zone = _clock.LocalTimeZone;
        CalendarRead? read = text is null ? null : await Task.Run(() => CalendarFeed.Read(text, now, now + Ahead, zone, stop), stop);
        stop.ThrowIfCancellationRequested();
        if (read is null)
        {
            return CalendarState.NotACalendar;
        }

        (_text, _version, Events, Skipped) = (text, version, read.Events, read.Skipped);
        return CalendarState.Ready;
    }

    /// <summary>Null when it is larger than any calendar should be, whatever size the server claims.</summary>
    private static async Task<string?> ReadAsync(HttpContent content, CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(Patience); // The client's own limit ends with the headers.
        await using Stream stream = await content.ReadAsStreamAsync(limit.Token);
        using var copy = new MemoryStream();
        byte[] part = new byte[64 * 1024];
        for (int read; (read = await stream.ReadAsync(part, limit.Token)) > 0;)
        {
            if (copy.Length + read > CalendarFeed.MaximumCharacters)
            {
                return null;
            }

            copy.Write(part, 0, read);
        }

        return Encoding.UTF8.GetString(copy.GetBuffer(), 0, (int)copy.Length);
    }

    private void Forget()
    {
        _loading?.Cancel();
        _again.Stop();
        (_link, _version, _text, _failures, Events, Skipped) = (null, null, null, 0, [], 0);
        (State, HasProblem) = (CalendarState.NoLink, false);
    }
}
