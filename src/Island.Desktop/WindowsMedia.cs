using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Island.Desktop;

/// <summary>
/// Reads the media session Windows considers current. Works from events only, and holds nothing while off.
/// Its events arrive on other threads, so every one is handed to the dispatcher first.
/// </summary>
internal sealed class WindowsMedia : IDisposable
{
    private const ulong MaximumArtwork = 8 * 1024 * 1024;

    private readonly MediaHub _hub;
    private readonly Dispatcher _dispatcher;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private (string Title, string Artist, ImageSource? Artwork) _track = (string.Empty, string.Empty, null);
    private bool _enabled;
    private bool _reading;
    private bool _sessionChanged;
    private bool _trackChanged;
    private bool _changed;

    public WindowsMedia(MediaHub hub, Dispatcher dispatcher)
    {
        _hub = hub;
        _dispatcher = dispatcher;
        _hub.Requested += OnRequested;
    }

    /// <summary>Windows refused access, so nothing can be shown.</summary>
    public bool HasProblem { get; private set; }

    public event Action? ProblemChanged;

    public void Apply(bool enabled)
    {
        if (_enabled == enabled)
        {
            return;
        }

        _enabled = enabled;
        if (enabled)
        {
            _sessionChanged = true;
            Refresh();
        }
        else
        {
            Release();
        }
    }

    public void Dispose()
    {
        _enabled = false;
        _hub.Requested -= OnRequested;
        Release();
    }

    private void Release()
    {
        Detach();
        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnSession;
            _manager = null;
        }

        _hub.Publish(null, null);
    }

    private void Detach()
    {
        if (_session is { } session)
        {
            session.MediaPropertiesChanged -= OnTrack;
            session.PlaybackInfoChanged -= OnPlayback;
            session.TimelinePropertiesChanged -= OnTimeline;
        }

        _session = null;
        _track = (string.Empty, string.Empty, null);
    }

    private void OnSession(object sender, CurrentSessionChangedEventArgs e) => Post(() => _sessionChanged = true);

    private void OnTrack(object sender, MediaPropertiesChangedEventArgs e) => Post(() => _trackChanged = true);

    private void OnPlayback(object sender, PlaybackInfoChangedEventArgs e) => Post(() => { });

    private void OnTimeline(object sender, TimelinePropertiesChangedEventArgs e) => Post(() => { });

    private void Post(Action mark) => _dispatcher.BeginInvoke(() =>
    {
        mark();
        Refresh();
    });

    /// <summary>One read at a time. Changes that arrive meanwhile cause exactly one more.</summary>
    private async void Refresh()
    {
        _changed = true;
        if (_reading)
        {
            return;
        }

        _reading = true;
        bool problem = false;
        while (_changed && _enabled)
        {
            _changed = false;
            try
            {
                await ReadAsync();
                problem = false;
            }
            catch (Exception) // A player can close at any point, and each fails in its own way.
            {
                problem = _manager is null;
                Detach();
                _hub.Publish(null, null);
            }
        }

        _reading = false;
        if (HasProblem != problem)
        {
            HasProblem = problem;
            ProblemChanged?.Invoke();
        }
    }

    private async Task ReadAsync()
    {
        if (_manager is null)
        {
            var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (!_enabled || _manager is not null)
            {
                return;
            }

            _manager = manager;
            _manager.CurrentSessionChanged += OnSession;
        }

        if (_sessionChanged)
        {
            _sessionChanged = false;
            Detach();
            _session = _manager.GetCurrentSession();
            if (_session is not null)
            {
                _session.MediaPropertiesChanged += OnTrack;
                _session.PlaybackInfoChanged += OnPlayback;
                _session.TimelinePropertiesChanged += OnTimeline;
                _trackChanged = true;
            }
        }

        if (_session is not { } session)
        {
            _hub.Publish(null, null);
            return;
        }

        if (_trackChanged)
        {
            _trackChanged = false;
            var track = await session.TryGetMediaPropertiesAsync();
            ImageSource? artwork = await ReadArtworkAsync(track.Thumbnail);
            if (!_enabled || _session != session)
            {
                return;
            }

            _track = (NowPlaying.Clean(track.Title), NowPlaying.Clean(track.Artist), artwork);
        }

        var info = session.GetPlaybackInfo();
        var line = session.GetTimelineProperties();
        var controls = info.Controls;
        bool active = info.PlaybackStatus is GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
            or GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused
            or GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing;
        if (!active || _track.Title.Length == 0)
        {
            _hub.Publish(null, null);
            return;
        }

        TimeSpan duration = line.EndTime - line.StartTime;
        _hub.Publish(
            new NowPlaying(
                _track.Title, _track.Artist,
                info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                controls.IsPlayPauseToggleEnabled || controls.IsPlayEnabled || controls.IsPauseEnabled,
                controls.IsPreviousEnabled, controls.IsNextEnabled,
                controls.IsPlaybackPositionEnabled && duration > TimeSpan.Zero,
                line.Position - line.StartTime, duration < TimeSpan.Zero ? TimeSpan.Zero : duration, line.LastUpdatedTime),
            _track.Artwork);
    }

    private static async Task<ImageSource?> ReadArtworkAsync(IRandomAccessStreamReference? reference)
    {
        if (reference is null)
        {
            return null;
        }

        try
        {
            using IRandomAccessStreamWithContentType source = await reference.OpenReadAsync();
            if (source.Size is 0 or > MaximumArtwork)
            {
                return null;
            }

            using var copy = new MemoryStream();
            using (Stream stream = source.AsStreamForRead())
            {
                await stream.CopyToAsync(copy);
            }

            copy.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = 112; // 56 DIPs at 200%.
            image.StreamSource = copy;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception) // Missing or broken artwork must not hide the song.
        {
            return null;
        }
    }

    private async void OnRequested(MediaCommand command, TimeSpan position)
    {
        if (_session is not { } session)
        {
            return;
        }

        try
        {
            _ = command switch
            {
                MediaCommand.Previous => await session.TrySkipPreviousAsync(),
                MediaCommand.Next => await session.TrySkipNextAsync(),
                MediaCommand.Seek => await session.TryChangePlaybackPositionAsync(
                    (session.GetTimelineProperties().StartTime + position).Ticks),
                _ => await session.TryTogglePlayPauseAsync(),
            };
        }
        catch (Exception)
        {
            _sessionChanged = true; // The player went away.
            Refresh();
        }
    }
}
