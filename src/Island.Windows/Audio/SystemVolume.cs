using System.Runtime.InteropServices;
using Island.Core.Controls;
using static Island.Windows.Audio.CoreAudio;

namespace Island.Windows.Audio;

public interface IOutputVolume : IDisposable
{
    /// <summary>Raised on any thread, sometimes many times for one change.</summary>
    event Action? Changed;

    /// <summary>Null when nothing can play sound.</summary>
    VolumeState? Read();

    void SetPercent(int percent);

    void SetMuted(bool muted);
}

/// <summary>Volume of the device Windows plays through. Follows a change of device. Use on one thread.</summary>
public sealed class SystemVolume : IOutputVolume
{
    private readonly IMMDeviceEnumerator _enumerator = CreateEnumerator();
    private readonly EndpointListener _listener;
    private IAudioEndpointVolume? _volume;
    private string? _id;

    public SystemVolume()
    {
        _listener = new EndpointListener(() => Changed?.Invoke());
        Marshal.ThrowExceptionForHR(_enumerator.RegisterEndpointNotificationCallback(_listener));
    }

    public event Action? Changed;

    public VolumeState? Read()
    {
        if (_enumerator.GetDefaultAudioEndpoint(Render, CoreAudio.Console, out IMMDevice device) < 0
            || device.GetId(out string? id) < 0 || id is null)
        {
            Release();
            return null;
        }

        if (id != _id)
        {
            Release();
            if (device.Activate(typeof(IAudioEndpointVolume).GUID, AllContexts, 0, out object? instance) < 0
                || instance is not IAudioEndpointVolume volume)
            {
                return null;
            }

            _ = volume.RegisterControlChangeNotify(_listener);
            (_volume, _id) = (volume, id);
        }

        return _volume!.GetMasterVolumeLevelScalar(out float level) >= 0 && _volume.GetMute(out bool muted) >= 0
            ? new VolumeState((int)Math.Round(level * 100), muted) : null;
    }

    public void SetPercent(int percent) =>
        _ = _volume?.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, Guid.Empty);

    public void SetMuted(bool muted) => _ = _volume?.SetMute(muted, Guid.Empty);

    public void Dispose()
    {
        Changed = null;
        _ = _enumerator.UnregisterEndpointNotificationCallback(_listener);
        Release();
    }

    private void Release()
    {
        _ = _volume?.UnregisterControlChangeNotify(_listener);
        (_volume, _id) = (null, null);
    }
}
