namespace Island.Windows.Shell;

/// <summary>
/// Session-scoped single-instance lock. A second launch can only ask the first to show settings.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _showSettings;
    private RegisteredWaitHandle? _wait;

    private SingleInstance(Mutex mutex, EventWaitHandle showSettings)
    {
        _mutex = mutex;
        _showSettings = showSettings;
    }

    /// <summary>Returns null, after signalling the running instance, when one already exists.</summary>
    public static SingleInstance? TryAcquire(string name = "Island.Desktop")
    {
        // Existence of the Local\ object is the lock, so no thread has to own the mutex.
        var mutex = new Mutex(false, $@"Local\{name}.Instance", out bool createdNew);
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.ShowSettings");
        if (createdNew)
        {
            return new SingleInstance(mutex, signal);
        }

        signal.Set();
        signal.Dispose();
        mutex.Dispose();
        return null;
    }

    /// <summary>The callback runs on a thread-pool thread.</summary>
    public void OnShowSettings(Action callback) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(
            _showSettings, (_, _) => callback(), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _wait?.Unregister(null);
        _showSettings.Dispose();
        _mutex.Dispose();
    }
}
