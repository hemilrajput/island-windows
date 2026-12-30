using System.Runtime.InteropServices;
using static Island.Windows.Audio.CoreAudio;

namespace Island.Windows.Audio;

public interface ISoundMeter : IDisposable
{
    /// <summary>The loudest moment just now, from 0 to 1.</summary>
    float Read();
}

/// <summary>
/// How loud the device is that Windows plays through. One number, never the sound itself, so nothing is recorded.
/// Follows a change of device. Use on one thread.
/// </summary>
public sealed class OutputMeter : ISoundMeter
{
    private readonly IMMDeviceEnumerator _enumerator = CreateEnumerator();
    private readonly EndpointListener _listener;
    private IAudioMeterInformation? _meter;
    private volatile bool _changed = true;

    public OutputMeter()
    {
        _listener = new EndpointListener(() => _changed = true);
        Marshal.ThrowExceptionForHR(_enumerator.RegisterEndpointNotificationCallback(_listener));
    }

    public float Read()
    {
        if (_changed)
        {
            _changed = false;
            _meter = _enumerator.GetDefaultAudioEndpoint(Render, CoreAudio.Console, out IMMDevice device) >= 0
                && device.Activate(typeof(IAudioMeterInformation).GUID, AllContexts, 0, out object? instance) >= 0
                    ? instance as IAudioMeterInformation : null;
        }

        return _meter is not null && _meter.GetPeakValue(out float peak) >= 0 && float.IsFinite(peak) ? Math.Clamp(peak, 0, 1) : 0;
    }

    public void Dispose()
    {
        _ = _enumerator.UnregisterEndpointNotificationCallback(_listener);
        _meter = null;
    }
}
