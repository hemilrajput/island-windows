using System.IO;
using System.Windows.Threading;
using Island.Core.Capture;
using Island.Core.Displays;

namespace Island.Desktop;

/// <summary>Records one display into a file, without sound.</summary>
internal interface IRecorder
{
    /// <summary>
    /// Completes when the file is complete, after <paramref name="stop"/> or when the display goes away. It calls
    /// <paramref name="started"/> once, from any thread, when the first picture has arrived.
    /// </summary>
    Task RecordAsync(Surface surface, Stream file, Action started, CancellationToken stop);
}

/// <summary>Owns the one recording. Dispatcher-owned.</summary>
internal sealed class RecordingHub : IDisposable
{
    private readonly IRecorder _recorder;
    private readonly string _folder;
    private readonly TimeProvider _time;
    private readonly Func<string, long> _freeSpace;
    private readonly DispatcherTimer _tick;
    private CancellationTokenSource? _stop;
    private long _since;
    private bool _mirrored;

    public RecordingHub(IRecorder recorder, string folder, TimeProvider time, Dispatcher dispatcher, Func<string, long>? freeSpace = null)
    {
        (_recorder, _folder, _time) = (recorder, folder, time);
        _freeSpace = freeSpace ?? (path => new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!).AvailableFreeSpace);
        _tick = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _tick.Tick += (_, _) => Tick();
    }

    public event Action? Changed;

    /// <summary>Says on which display it ended and whether the file is complete.</summary>
    public event Action<SurfaceId, bool>? Finished;

    public RecordingStatus Status { get; private set; } = RecordingStatus.None;

    /// <summary>Completes when nothing is being written any more.</summary>
    internal Task Work { get; private set; } = Task.CompletedTask;

    public void Toggle(Surface surface)
    {
        if (Status.IsActive)
        {
            Stop();
        }
        else
        {
            _mirrored = surface.IsClone;
            Work = RunAsync(surface);
        }
    }

    /// <summary>Ends the recording and keeps what there is.</summary>
    public void Stop()
    {
        if (Status.CanStop)
        {
            _tick.Stop();
            Show(RecordingState.Saving);
            _stop!.Cancel();
        }
    }

    /// <summary>Ends it when its display is gone or shows something else.</summary>
    public void Keep(Topology topology)
    {
        if (Status.Surface is { } surface && topology.Screens.All(s => s.Id != surface || s.IsClone != _mirrored))
        {
            Stop();
        }
    }

    public void Dispose()
    {
        Changed = null;
        Finished = null;
        Stop();
        try
        {
            _ = Work.Wait(TimeSpan.FromSeconds(5)); // Leaving at once would lose the whole file.
        }
        catch (AggregateException)
        {
        }
    }

    private async Task RunAsync(Surface surface)
    {
        CancellationTokenSource stop = _stop = new CancellationTokenSource(); // Disposed only once nobody can press Stop.
        Status = new RecordingStatus(RecordingState.Starting, surface.Id, TimeSpan.Zero);
        Changed?.Invoke();
        string? path = null;
        bool complete = false;
        try
        {
            _ = Directory.CreateDirectory(_folder);
            if (_freeSpace(_folder) >= RecordingRules.SmallestFreeSpace)
            {
                DateTimeOffset begun = _time.GetLocalNow();
                await using FileStream file = Create(begun, out path);
                // The recorder must not need this thread, which waits for it while Island exits.
                await Task.Run(() => _recorder.RecordAsync(
                    surface, file, () => _tick.Dispatcher.BeginInvoke(OnStarted), stop.Token)).ConfigureAwait(false);
                complete = file.Length > 0;
            }
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Windows reports recording problems as many kinds of error. The user learns that there is no file.
        }

        if (!complete && path is not null)
        {
            Delete(path);
        }

        _ = _tick.Dispatcher.BeginInvoke(() => OnEnded(surface.Id, complete));
    }

    private void OnStarted()
    {
        if (Status.State == RecordingState.Starting)
        {
            _since = _time.GetTimestamp();
            Show(RecordingState.Recording);
            _tick.Start();
        }
    }

    private void OnEnded(SurfaceId surface, bool complete)
    {
        _tick.Stop();
        _stop?.Dispose();
        _stop = null;
        Status = RecordingStatus.None;
        Changed?.Invoke();
        Finished?.Invoke(surface, complete);
    }

    internal void Tick()
    {
        if (Status.State != RecordingState.Recording)
        {
            return;
        }

        Status = Status with { Elapsed = _time.GetElapsedTime(_since) };
        if (Status.Elapsed >= RecordingRules.Longest || !HasSpace())
        {
            Stop();
        }
        else
        {
            Changed?.Invoke();
        }
    }

    private bool HasSpace()
    {
        try
        {
            return _freeSpace(_folder) >= RecordingRules.SmallestFreeSpace;
        }
        catch (IOException)
        {
            return false; // The drive is gone.
        }
    }

    private void Show(RecordingState state)
    {
        Status = Status with { State = state };
        Changed?.Invoke();
    }

    private FileStream Create(DateTimeOffset begun, out string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            path = Path.Combine(_folder, CaptureName.For(begun, attempt, "mp4"));
            try
            {
                return new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite); // Never replaces a file.
            }
            catch (IOException) when (attempt < 100 && File.Exists(path))
            {
            }
        }
    }

    private static void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
    }
}
