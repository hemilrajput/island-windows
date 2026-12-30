using System.IO;
using System.Net;
using System.Net.Http;

namespace Island.Desktop;

/// <summary>Small questions to public services that need no account.</summary>
internal static class WebAnswers
{
    private const int MaximumBytes = 1024 * 1024;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    /// <summary>Without cookies, a referrer or a name for this app. Redirects would send the question somewhere else.</summary>
    public static HttpClient Open(HttpMessageHandler? handler) => new(handler ?? new SocketsHttpHandler
    {
        UseCookies = false, AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All,
    })
    { Timeout = Patience, MaxResponseContentBufferSize = MaximumBytes };

    /// <summary>The body is null when the service has no answer for this. Everything is null when it did not reply.</summary>
    public static async Task<(HttpStatusCode Status, byte[]? Body)?> AskAsync(this HttpClient client, Uri question, CancellationToken stop)
    {
        try
        {
            using HttpResponseMessage response = await client.GetAsync(question, stop);
            return response.IsSuccessStatusCode ? (response.StatusCode, await response.Content.ReadAsByteArrayAsync(stop))
                : response.StatusCode == HttpStatusCode.NotFound ? (response.StatusCode, null) : null;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException)
        {
            return null; // The message can contain the question, so it is dropped here.
        }
    }
}
