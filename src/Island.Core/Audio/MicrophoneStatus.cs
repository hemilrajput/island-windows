namespace Island.Core.Audio;

/// <summary>One connected microphone. <see cref="Default"/> covers the ordinary and the calls default.</summary>
public sealed record Microphone(string Id, bool Muted, bool Default);

/// <summary>Microphones to change. The caller applies it and then reports what Windows really says.</summary>
public sealed record MicrophoneChange(bool Mute, IReadOnlyList<string> Ids);

/// <summary>
/// Decides what counts as muted and what a press of the button changes. A false "muted" is the worst
/// possible answer, so one live microphone is enough for "not muted".
/// </summary>
public sealed class MicrophoneStatus
{
    private readonly HashSet<string> _mutedHere = [];
    private IReadOnlyList<Microphone> _devices = [];
    private bool _holding;

    public bool IsAvailable => _devices.Count > 0;

    public bool IsMuted => _devices.Count > 0 && _devices.All(d => d.Muted);

    /// <summary>
    /// Takes the current state from Windows. While muted from here, a microphone that has just been connected
    /// is muted too. Unmuting one anywhere else ends that.
    /// </summary>
    public MicrophoneChange? Observe(IReadOnlyList<Microphone> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        Dictionary<string, bool> before = _devices.ToDictionary(d => d.Id, d => d.Muted);
        _devices = [.. devices.DistinctBy(d => d.Id)];
        if (_devices.Any(d => !d.Muted && before.TryGetValue(d.Id, out bool muted) && muted))
        {
            _holding = false;
            _mutedHere.Clear();
        }

        string[] connected = [.. _devices.Where(d => !d.Muted && !before.ContainsKey(d.Id)).Select(d => d.Id)];
        return _holding && connected.Length > 0 ? Mute(connected) : null;
    }

    public MicrophoneChange? Toggle()
    {
        if (!IsAvailable)
        {
            return null;
        }

        if (!IsMuted)
        {
            _holding = true;
            return Mute([.. _devices.Where(d => !d.Muted).Select(d => d.Id)]);
        }

        // One that was already muted stays so, unless apps use it by default or nothing was muted from here.
        string[] ids = [.. _devices.Where(d => _mutedHere.Count == 0 || d.Default || _mutedHere.Contains(d.Id)).Select(d => d.Id)];
        _holding = false;
        _mutedHere.Clear();
        return new MicrophoneChange(false, ids);
    }

    private MicrophoneChange Mute(string[] ids)
    {
        _mutedHere.UnionWith(ids);
        return new MicrophoneChange(true, ids);
    }
}
