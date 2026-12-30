using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Island.Core.Media;

namespace Island.Desktop;

internal enum BlockerState { Off, Getting, Ready, Missing, Refused }

/// <summary>
/// Keeps a copy of uBlock Origin Lite for the web windows, while the user wants one. GitHub is asked when it is switched
/// on, and at most every few days after that, when a web window opens. Dispatcher-owned.
/// </summary>
internal sealed class AdBlocker : IDisposable
{
    /// <summary>What the websites change is answered within days, so an old copy soon lets something through.</summary>
    internal static readonly TimeSpan Fresh = TimeSpan.FromDays(3), Again = TimeSpan.FromMinutes(10);

    private const int MaximumFiles = 5_000;
    private const long MaximumUnpacked = 200L * 1024 * 1024;

    private readonly string _folder;
    private readonly TimeProvider _clock;
    private readonly HttpClient _client;
    private CancellationTokenSource? _getting;
    private DateTimeOffset? _asked;
    private bool _applied;

    public AdBlocker(string folder, TimeProvider clock, HttpMessageHandler? handler = null)
    {
        (_folder, _clock) = (folder, clock);

        // GitHub sends downloads to another address of its own. A redirect to plain http is never followed.
        _client = new HttpClient(handler ?? new SocketsHttpHandler { UseCookies = false, MaxAutomaticRedirections = 3, AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromMinutes(2), MaxResponseContentBufferSize = BlockerRelease.MaximumBytes,
        };
        _client.DefaultRequestHeaders.UserAgent.ParseAdd("app"); // GitHub wants a name. This one says nothing.
    }

    /// <summary>It was switched on or off, or a copy is here now.</summary>
    public event Action? Changed;

    public BlockerState State { get; private set; }

    /// <summary>The copy to use. Null while there is none.</summary>
    public string? Version { get; private set; }

    public string? Folder => Version is { } version ? Path.Combine(_folder, version) : null;

    /// <summary>The last request, for tests.</summary>
    internal Task Work { get; private set; } = Task.CompletedTask;

    private bool IsEnabled => State != BlockerState.Off;

    private string Note => Path.Combine(_folder, "version.txt"); // Its date is when GitHub was last asked.

    public void Apply(bool enabled)
    {
        if (IsEnabled == enabled && _applied)
        {
            return;
        }

        _applied = true;
        if (enabled)
        {
            Version = Find();
            State = Version is null ? BlockerState.Missing : BlockerState.Ready;
            _asked = null;
            if (Version is null)
            {
                Get();
            }
        }
        else
        {
            _getting?.Cancel();
            _getting = null;
            (State, Version) = (BlockerState.Off, null);
        }

        Changed?.Invoke();
        if (!enabled)
        {
            Delete(Note, File.Delete); // At once, so nothing takes a half deleted copy for a whole one.
            Work = ClearAsync(Work);
        }
    }

    /// <summary>A web window opens. Looks for a newer copy now and then, and for the first one if that failed before.</summary>
    public void Refresh()
    {
        if (IsEnabled && _getting is null && !(_asked is { } asked && _clock.GetUtcNow() - asked < Again)
            && (Version is null || _clock.GetUtcNow() - Date() >= Fresh))
        {
            Get();
        }
    }

    /// <summary>The engine did not take the copy. The websites work all the same.</summary>
    public void Refuse()
    {
        if (State == BlockerState.Ready)
        {
            State = BlockerState.Refused;
            Changed?.Invoke();
        }
    }

    public string Describe() => State switch
    {
        BlockerState.Getting => "Getting uBlock Origin Lite…",
        BlockerState.Ready => $"uBlock Origin Lite {Version} is ready.",
        BlockerState.Missing => "uBlock Origin Lite could not be downloaded. Island tries again when you open a player.",
        BlockerState.Refused => "Windows did not accept the ad blocker, so ads can appear.",
        _ => string.Empty,
    };

    public void Dispose()
    {
        _getting?.Cancel();
        _client.Dispose();
    }

    private void Get()
    {
        _asked = _clock.GetUtcNow();
        if (Version is null)
        {
            State = BlockerState.Getting;
        }

        Work = GetAsync(Work, (_getting = new CancellationTokenSource()).Token);
    }

    /// <summary>Files in use stay until the next start.</summary>
    private async Task ClearAsync(Task before)
    {
        await before;
        await Task.Run(() => Delete(_folder, Remove));
    }

    private async Task GetAsync(Task before, CancellationToken stop)
    {
        await before; // Two of them would work in the same folder.
        string? version = null;
        try
        {
            if (BlockerRelease.Read(await _client.GetByteArrayAsync(BlockerRelease.Latest, stop)) is { } release)
            {
                if (release.Version != Version)
                {
                    byte[] package = await _client.GetByteArrayAsync(release.Package, stop);
                    await Task.Run(() => Unpack(release, package), stop);
                }

                stop.ThrowIfCancellationRequested();
                File.WriteAllText(Note, release.Version);
                File.SetLastWriteTimeUtc(Note, _clock.GetUtcNow().UtcDateTime);
                version = release.Version;
            }
        }
        catch (Exception error) when (error is HttpRequestException or IOException or UnauthorizedAccessException or InvalidDataException or JsonException or OperationCanceledException)
        {
            // An older copy goes on working. Without one, the state says so.
        }

        if (stop.IsCancellationRequested)
        {
            return;
        }

        _getting = null;
        if (Version is null)
        {
            (Version, State) = (version, version is null ? BlockerState.Missing : BlockerState.Ready);
            Changed?.Invoke();
        }
        else if (version is not null && version != Version)
        {
            Version = version; // For the next window. The one that is open keeps what it has, so the music goes on.
            State = BlockerState.Ready;
            Changed?.Invoke();
        }
    }

    /// <summary>Only what has the published fingerprint is unpacked, and it takes its place in one step.</summary>
    private void Unpack(BlockerRelease release, byte[] package)
    {
        if (package.LongLength != release.Bytes || Convert.ToHexString(SHA256.HashData(package)) != release.Sha256)
        {
            throw new InvalidDataException("Not the published file.");
        }

        string incoming = Path.Combine(_folder, "incoming"), place = Path.Combine(_folder, release.Version);
        Remove(incoming);
        Remove(place);
        Directory.CreateDirectory(incoming);
        using (var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read))
        {
            if (zip.Entries.Count > MaximumFiles || zip.Entries.Sum(e => e.Length) > MaximumUnpacked)
            {
                throw new InvalidDataException("Too large.");
            }

            zip.ExtractToDirectory(incoming); // Refuses paths that lead out of the folder.
        }

        using (JsonDocument manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(incoming, "manifest.json"))))
        {
            if (!manifest.RootElement.TryGetProperty("version", out JsonElement version) || version.ToString() != release.Version)
            {
                throw new InvalidDataException("Another version.");
            }
        }

        Directory.Move(incoming, place);
    }

    /// <summary>The copy from an earlier run. Anything else in the folder is out of date.</summary>
    private string? Find()
    {
        try
        {
            string version = File.ReadAllText(Note).Trim();
            if (!BlockerRelease.IsVersion(version) || !File.Exists(Path.Combine(_folder, version, "manifest.json")))
            {
                return null;
            }

            foreach (string old in Directory.GetDirectories(_folder).Where(d => Path.GetFileName(d) != version))
            {
                Delete(old, Remove);
            }

            return version;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private DateTimeOffset Date()
    {
        try
        {
            return File.GetLastWriteTimeUtc(Note);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return DateTimeOffset.MinValue;
        }
    }

    private static void Remove(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
    }

    private static void Delete(string path, Action<string> how)
    {
        try
        {
            how(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
