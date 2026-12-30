using System.Runtime.InteropServices;
using System.Windows.Threading;
using Island.Core.Audio;
using Island.Windows.Audio;

namespace Island.Desktop;

/// <summary>One shared microphone state for every display. Holds nothing while off. Dispatcher-owned.</summary>
internal sealed class MicrophoneHub(Func<IMicrophones> open, Dispatcher dispatcher) : IDisposable
{
    private IMicrophones? _microphones;
    private MicrophoneStatus _status = new();
    private int _queued;

    public event Action? Changed;

    public bool IsAvailable { get; private set; }

    public bool IsMuted { get; private set; }

    /// <summary>Windows' sound service did not answer.</summary>
    public bool HasProblem { get; private set; }

    public void Apply(bool enabled)
    {
        if (enabled == _microphones is not null)
        {
            return;
        }

        if (!enabled)
        {
            Close();
            HasProblem = false;
            Publish(); // Never unmutes: someone could be in a call.
            return;
        }

        try
        {
            _microphones = open();
            _microphones.Changed += OnChanged;
            HasProblem = false;
            Refresh();
        }
        catch (Exception error) when (IsAudio(error))
        {
            Fail();
        }
    }

    public void Toggle()
    {
        if (_microphones is null)
        {
            return;
        }

        try
        {
            Refresh(); // Decide from what is true now, not from the last event.
            if (_status.Toggle() is { } change)
            {
                _microphones.SetMuted(change.Ids, change.Mute);
                Refresh();
            }
        }
        catch (Exception error) when (IsAudio(error))
        {
            Fail();
        }
    }

    public void Dispose() => Close();

    private void OnChanged()
    {
        // Moving a volume slider reports every step, so keep at most one read waiting.
        if (Interlocked.Exchange(ref _queued, 1) == 0)
        {
            dispatcher.BeginInvoke(() =>
            {
                Volatile.Write(ref _queued, 0);
                if (_microphones is null)
                {
                    return;
                }

                try
                {
                    Refresh();
                }
                catch (Exception error) when (IsAudio(error))
                {
                    Fail();
                }
            });
        }
    }

    private void Refresh()
    {
        if (_status.Observe(_microphones!.Read()) is { } change)
        {
            _microphones.SetMuted(change.Ids, change.Mute);
            _status.Observe(_microphones.Read());
        }

        Publish();
    }

    private void Fail()
    {
        Close();
        HasProblem = true;
        Publish(force: true); // Unknown is never shown as muted.
    }

    private void Close()
    {
        _microphones?.Dispose();
        _microphones = null;
        _status = new MicrophoneStatus();
    }

    private void Publish(bool force = false)
    {
        (bool available, bool muted) = (_status.IsAvailable, _status.IsMuted);
        if (force || (available, muted) != (IsAvailable, IsMuted))
        {
            (IsAvailable, IsMuted) = (available, muted);
            Changed?.Invoke();
        }
    }

    private static bool IsAudio(Exception error) =>
        error is COMException or InvalidCastException or UnauthorizedAccessException or System.IO.IOException;
}
