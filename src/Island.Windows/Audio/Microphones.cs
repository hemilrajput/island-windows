using System.Runtime.InteropServices;
using Island.Core.Audio;
using static Island.Windows.Audio.CoreAudio;

namespace Island.Windows.Audio;

public interface IMicrophones : IDisposable
{
    /// <summary>Raised on any thread, sometimes many times for one change. Read again on the owning thread.</summary>
    event Action? Changed;

    IReadOnlyList<Microphone> Read();

    void SetMuted(IReadOnlyList<string> ids, bool muted);
}

/// <summary>
/// Reads and mutes connected microphones. Never records or opens an audio stream, and never reads device names.
/// Create, use and dispose on one thread.
/// </summary>
public sealed class Microphones : IMicrophones
{
    private readonly IMMDeviceEnumerator _enumerator = CreateEnumerator();
    private readonly EndpointListener _listener;
    private readonly Dictionary<string, IAudioEndpointVolume> _volumes = [];

    public Microphones()
    {
        _listener = new EndpointListener(() => Changed?.Invoke());
        Marshal.ThrowExceptionForHR(_enumerator.RegisterEndpointNotificationCallback(_listener));
    }

    public event Action? Changed;

    public IReadOnlyList<Microphone> Read()
    {
        Marshal.ThrowExceptionForHR(_enumerator.EnumAudioEndpoints(Capture, Active, out IMMDeviceCollection devices));
        Marshal.ThrowExceptionForHR(devices.GetCount(out uint count));
        string?[] defaults = [DefaultId(CoreAudio.Console), DefaultId(Communications)];
        var found = new List<Microphone>();
        var present = new HashSet<string>();
        for (uint i = 0; i < count; i++)
        {
            // A device can disappear between any two of these calls.
            if (devices.Item(i, out IMMDevice device) < 0 || device.GetId(out string? id) < 0 || id is null
                || device.GetState(out int state) < 0 || state != Active)
            {
                continue;
            }

            present.Add(id);
            if (!_volumes.TryGetValue(id, out IAudioEndpointVolume? volume))
            {
                Guid type = typeof(IAudioEndpointVolume).GUID;
                if (device.Activate(type, AllContexts, 0, out object? instance) < 0 || instance is not IAudioEndpointVolume opened)
                {
                    found.Add(new Microphone(id, false, defaults.Contains(id))); // Unknown counts as live.
                    continue;
                }

                volume = opened;
                _ = volume.RegisterControlChangeNotify(_listener);
                _volumes.Add(id, volume);
            }

            bool muted = volume.GetMute(out bool value) >= 0 && value;
            found.Add(new Microphone(id, muted, defaults.Contains(id)));
        }

        foreach (string gone in _volumes.Keys.Where(k => !present.Contains(k)).ToArray())
        {
            Release(gone);
        }

        return found;
    }

    public void SetMuted(IReadOnlyList<string> ids, bool muted)
    {
        foreach (string id in ids)
        {
            if (_volumes.TryGetValue(id, out IAudioEndpointVolume? volume))
            {
                _ = volume.SetMute(muted, Guid.Empty); // Read tells whether it worked.
            }
        }
    }

    public void Dispose()
    {
        Changed = null;
        _ = _enumerator.UnregisterEndpointNotificationCallback(_listener);
        foreach (string id in _volumes.Keys.ToArray())
        {
            Release(id);
        }
    }

    private string? DefaultId(int role) =>
        _enumerator.GetDefaultAudioEndpoint(Capture, role, out IMMDevice device) >= 0 && device.GetId(out string? id) >= 0
            ? id : null;

    private void Release(string id)
    {
        _volumes.Remove(id, out IAudioEndpointVolume? volume);
        _ = volume!.UnregisterControlChangeNotify(_listener);
    }
}
