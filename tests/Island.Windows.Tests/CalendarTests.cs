using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Windows.Threading;
using Island.Desktop;
using Island.Windows.Shell;

namespace Island.Windows.Tests;

/// <summary>Uses made-up answers. Nothing here reaches the network.</summary>
public sealed class CalendarTests : IDisposable
{
    private const string Link = "https://calendar.example/secret-part/basic.ics";

    private readonly string _folder = Directory.CreateTempSubdirectory("IslandTests-").FullName;
    private readonly Server _server = new();

    private string FilePath => Path.Combine(_folder, "calendar.bin");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Nothing_is_sent_until_it_is_on_and_has_a_link()
    {
        using CalendarHub hub = Hub();
        Assert.False(await hub.SetLinkAsync(Link));
        await hub.ApplyAsync(true);
        Assert.False(await hub.SetLinkAsync("http://calendar.example/a.ics"));
        Assert.Empty(_server.Requests);
        Assert.Equal((CalendarState.NoLink, false), (hub.State, hub.HasTimer));
    }

    [Fact]
    public async Task Link_is_stored_unreadable_and_survives_a_restart()
    {
        using (CalendarHub hub = Hub())
        {
            await hub.ApplyAsync(true);
            Assert.True(await hub.SetLinkAsync(Link));
            Assert.Equal((CalendarState.Ready, "calendar.example"), (hub.State, hub.Server));
            Assert.Equal("Later", hub.Next!.Title); // The one at 08:00 has already begun.
            Assert.Equal(["Now", "Later"], hub.Events.Select(e => e.Title));
        }

        string stored = Encoding.Latin1.GetString(File.ReadAllBytes(FilePath));
        Assert.DoesNotContain("secret-part", stored);
        Assert.DoesNotContain("calendar.example", stored);
        using CalendarHub again = Hub();
        await again.ApplyAsync(true);
        Assert.Equal(CalendarState.Ready, again.State);
        Assert.Equal(Link, _server.Requests[^1].RequestUri!.AbsoluteUri);

        Assert.True(await again.SetLinkAsync(""));
        Assert.Equal((CalendarState.NoLink, 0, false), (again.State, again.Events.Count, again.HasTimer));
        await again.ApplyAsync(false);
        await again.ApplyAsync(true);
        Assert.Null(again.Server);
    }

    [Fact]
    public async Task Failure_keeps_known_events_and_unchanged_calendar_is_not_sent_again()
    {
        using CalendarHub hub = Hub();
        await hub.ApplyAsync(true);
        await hub.SetLinkAsync(Link);
        _server.Answer = _ => throw new HttpRequestException("Could not reach " + Link);
        await hub.RefreshAsync();
        Assert.Equal((CalendarState.Unreachable, 2, true), (hub.State, hub.Events.Count, hub.HasTimer));
        _server.Answer = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
        await hub.RefreshAsync();
        Assert.Equal((CalendarState.Refused, 2), (hub.State, hub.Events.Count));
        _server.Answer = r => new HttpResponseMessage(
            r.Headers.IfNoneMatch.ToString() == "\"v1\"" ? HttpStatusCode.NotModified : HttpStatusCode.InternalServerError);
        await hub.RefreshAsync();
        Assert.Equal((CalendarState.Ready, 2), (hub.State, hub.Events.Count));

        // An answer without a version must not leave the old version behind.
        _server.Answer = _ => new HttpResponseMessage { Content = new StringContent("BEGIN:VCALENDAR\nEND:VCALENDAR") };
        await hub.RefreshAsync();
        Assert.Equal((CalendarState.Ready, 0), (hub.State, hub.Events.Count));
        await hub.RefreshAsync();
        Assert.Empty(_server.Requests[^1].Headers.IfNoneMatch);
    }

    [Fact]
    public async Task Web_page_or_endless_answer_is_refused()
    {
        using CalendarHub hub = Hub();
        await hub.ApplyAsync(true);
        _server.Answer = _ => new HttpResponseMessage { Content = new StringContent("<html>Sign in</html>") };
        await hub.SetLinkAsync(Link);
        Assert.Equal(CalendarState.NotACalendar, hub.State);
        _server.Answer = _ => new HttpResponseMessage { Content = new StreamContent(new Endless()) };
        await hub.RefreshAsync();
        Assert.Equal((CalendarState.NotACalendar, 0), (hub.State, hub.Events.Count));
    }

    [Fact]
    public async Task Late_answer_after_turning_it_off_is_ignored()
    {
        using CalendarHub hub = Hub();
        await hub.ApplyAsync(true);
        _server.Hold = new TaskCompletionSource();
        Task<bool> slow = hub.SetLinkAsync(Link);
        await hub.ApplyAsync(false);
        _server.Hold.SetResult();
        await slow;
        Assert.Equal((CalendarState.NoLink, 0, false), (hub.State, hub.Events.Count, hub.HasTimer));
    }

    private CalendarHub Hub() => new(new Clock(), Dispatcher.CurrentDispatcher, new ProtectedFile(FilePath), _server);

    private sealed class Clock : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => new(2026, 5, 4, 8, 30, 0, TimeSpan.Zero);
    }

    private sealed class Server : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        public TaskCompletionSource? Hold { get; set; }

        public Func<HttpRequestMessage, HttpResponseMessage> Answer { get; set; } = _ =>
        {
            var response = new HttpResponseMessage { Content = new StringContent("""
                BEGIN:VCALENDAR
                BEGIN:VEVENT
                UID:1
                SUMMARY:Later
                DTSTART:20260504T100000Z
                END:VEVENT
                BEGIN:VEVENT
                UID:2
                SUMMARY:Now
                DTSTART:20260504T080000Z
                DTEND:20260504T090000Z
                END:VEVENT
                END:VCALENDAR
                """) };
            response.Headers.TryAddWithoutValidation("ETag", "\"v1\"");
            return response;
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (Hold is not null)
            {
                await Hold.Task;
            }

            return Answer(request);
        }

        protected override void Dispose(bool disposing)
        {
            // Shared by several hubs in one test.
        }
    }

    private sealed class Endless : MemoryStream
    {
        public override int Read(Span<byte> buffer) => buffer.Length;

        public override int Read(byte[] buffer, int offset, int count) => count;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => new(buffer.Length);
    }
}
