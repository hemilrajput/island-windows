using System.IO;
using System.Windows.Threading;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Windows.Shell;

namespace Island.Desktop;

/// <summary>Everything an island shows. One set is shared by every display.</summary>
internal sealed record IslandFeeds(
    TaskHub Tasks, MediaHub Media, MicrophoneHub Microphone, SensorHub Sensors, ControlsHub Controls,
    TimeHub Time, ShelfHub Shelf, ClipboardHub Clips, CalendarHub Calendar, WallpaperHub Wallpaper, PcHub Pc,
    RecordingHub? Recording = null, LyricsHub? Lyrics = null, WeatherHub? Weather = null, NotesHub? Notes = null, SitesHub? Sites = null, ClaudeHub? Claude = null)
{
    /// <summary>
    /// What a display can open now. Without details there are no notes and no clipboard page, and a calendar alone leaves nothing to show.
    /// </summary>
    public CardContent Offers(PrivacyReason reason)
    {
        bool details = reason == PrivacyReason.None;
        return new CardContent
        {
            Home = Pc.IsEnabled,
            Music = Media.Current is not null || OffersPlayers(reason),
            Time = Time.IsEnabled || Time.Clocks.Count > 0 || (details && Calendar.IsEnabled),
            Notes = details && Notes?.IsEnabled == true,
            Shelf = Shelf.IsEnabled,
            Clipboard = details && Clips.IsEnabled,
            Controls = Controls.IsEnabled,
        };
    }

    /// <summary>
    /// A player shows an account, so it is not offered on mirrored displays, where others may be watching. While Windows
    /// may be about to mirror, <see cref="App"/> refuses to open it.
    /// </summary>
    public bool OffersPlayers(PrivacyReason reason) =>
        Media.HasPlayers && reason != PrivacyReason.Mirrored;

    /// <summary>
    /// A song names no project, so the user can allow it on displays that hide names. A mirrored display and one that is
    /// not settled yet stay out of that, because others may be watching.
    /// </summary>
    public PrivacyLevel SongPrivacy(PrivacyReason reason) =>
        reason == PrivacyReason.None || (Media.NamesEverywhere && MayNameSongs(reason)) ? PrivacyLevel.Details : PrivacyLevel.Generic;

    /// <summary>Whether the choice makes a difference on such a display.</summary>
    public static bool MayNameSongs(PrivacyReason reason) => reason is PrivacyReason.Unsaved or PrivacyReason.CountsOnly;

    /// <summary>Anything left out stays switched off.</summary>
    public static IslandFeeds Create(
        TaskHub tasks, MediaHub? media = null, MicrophoneHub? microphone = null, SensorHub? sensors = null,
        ControlsHub? controls = null, TimeHub? time = null, ShelfHub? shelf = null, ClipboardHub? clips = null,
        CalendarHub? calendar = null, WallpaperHub? wallpaper = null, PcHub? pc = null, RecordingHub? recording = null,
        LyricsHub? lyrics = null, WeatherHub? weather = null, NotesHub? notes = null, SitesHub? sites = null, ClaudeHub? claude = null)
    {
        Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        var nowhere = new ProtectedFile(Path.Combine(Path.GetTempPath(), "Island-unused"));
        return new IslandFeeds(
            tasks, media ?? new MediaHub(TimeProvider.System),
            microphone ?? new MicrophoneHub(() => throw new InvalidOperationException("Off"), dispatcher),
            sensors ?? new SensorHub(() => throw new InvalidOperationException("Off"), dispatcher),
            controls ?? new ControlsHub(null, dispatcher),
            time ?? new TimeHub(TimeProvider.System, dispatcher, nowhere), shelf ?? new ShelfHub(),
            clips ?? new ClipboardHub(TimeProvider.System, dispatcher, nowhere),
            calendar ?? new CalendarHub(TimeProvider.System, dispatcher, nowhere), wallpaper ?? new WallpaperHub(),
            pc ?? new PcHub(null, dispatcher), recording, lyrics, weather, notes, sites, claude);
    }
}
