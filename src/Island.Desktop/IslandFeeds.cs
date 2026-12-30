using System.Windows.Threading;

namespace Island.Desktop;

/// <summary>Everything an island shows. One set is shared by every display.</summary>
internal sealed record IslandFeeds(
    TaskHub Tasks, MediaHub Media, MicrophoneHub Microphone, SensorHub Sensors, ControlsHub Controls)
{
    /// <summary>Anything left out stays switched off.</summary>
    public static IslandFeeds Create(
        TaskHub tasks, MediaHub? media = null, MicrophoneHub? microphone = null, SensorHub? sensors = null,
        ControlsHub? controls = null)
    {
        Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        return new IslandFeeds(
            tasks, media ?? new MediaHub(TimeProvider.System),
            microphone ?? new MicrophoneHub(() => throw new InvalidOperationException("Off"), dispatcher),
            sensors ?? new SensorHub(() => throw new InvalidOperationException("Off"), dispatcher),
            controls ?? new ControlsHub(null, dispatcher));
    }
}
