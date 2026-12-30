using System.IO;
using System.Windows.Threading;
using Island.Core.Settings;

namespace Island.Desktop;

/// <summary>
/// Owns the current settings. Edits apply in memory at once; writes happen in order on a background
/// thread, debounced unless the edit affects privacy. Dispatcher-owned.
/// </summary>
internal sealed class SettingsService : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan FinalFlush = TimeSpan.FromSeconds(2);

    private readonly SettingsStore _store;
    private readonly DispatcherTimer _timer;
    private readonly bool _canSave;
    private Task _writes = Task.CompletedTask;
    private bool _dirty;

    public SettingsService(SettingsStore store, Dispatcher dispatcher)
    {
        _store = store;
        SettingsLoad load = store.Load();
        Current = load.Settings;
        _canSave = load.CanSave;
        LoadNotice = load.Status switch
        {
            SettingsLoadStatus.RecoveredBackup =>
                "Settings were damaged and restored from a backup. Project details and integrations are off until you turn them on again.",
            SettingsLoadStatus.UnreadableDefaults =>
                "Settings could not be read, so Island is using safe defaults. The damaged file is kept.",
            SettingsLoadStatus.NewerSchema =>
                "These settings belong to a newer version of Island. This version uses safe defaults and will not save changes.",
            _ => null,
        };
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = Debounce };
        _timer.Tick += (_, _) => Flush();
    }

    public event Action? Changed;

    public IslandSettings Current { get; private set; }

    public string? LoadNotice { get; }

    public bool SaveFailed { get; private set; }

    public void Update(Func<IslandSettings, IslandSettings> edit, bool prompt = false)
    {
        IslandSettings next = edit(Current);
        if (ReferenceEquals(next, Current))
        {
            return;
        }

        Current = next;
        _dirty = true;
        _timer.Stop();
        if (prompt)
        {
            Flush();
        }
        else
        {
            _timer.Start();
        }

        Changed?.Invoke();
    }

    public void Retry()
    {
        _dirty = true;
        Flush();
    }

    public void Dispose()
    {
        Flush();
        _ = _writes.Wait(FinalFlush);
        Changed = null;
    }

    private void Flush()
    {
        _timer.Stop();
        if (!_dirty || !_canSave)
        {
            return;
        }

        _dirty = false;
        IslandSettings snapshot = Current;
        _writes = _writes.ContinueWith(_ => Write(snapshot), TaskScheduler.Default);
    }

    private void Write(IslandSettings snapshot)
    {
        bool failed = false;
        try
        {
            _store.Save(snapshot);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            failed = true;
        }

        _timer.Dispatcher.BeginInvoke(() =>
        {
            if (SaveFailed != failed)
            {
                SaveFailed = failed;
                Changed?.Invoke();
            }
        });
    }
}
