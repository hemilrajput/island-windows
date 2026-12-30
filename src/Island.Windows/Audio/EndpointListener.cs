using static Island.Windows.Audio.CoreAudio;

namespace Island.Windows.Audio;

/// <summary>Called on Windows' own threads. It only passes the news on, because calling back in can deadlock.</summary>
internal sealed class EndpointListener(Action changed) : IMMNotificationClient, IAudioEndpointVolumeCallback
{
    public void OnDeviceStateChanged(string id, int state) => changed();

    public void OnDeviceAdded(string id) => changed();

    public void OnDeviceRemoved(string id) => changed();

    public void OnDefaultDeviceChanged(int flow, int role, string? id) => changed();

    public void OnPropertyValueChanged(string id, PropertyKey key)
    {
    }

    public void OnNotify(nint data) => changed();
}
