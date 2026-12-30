using System.Windows;
using System.Windows.Threading;
using Island.Core.Clips;
using Island.Windows.Shell;

namespace Island.Desktop;

/// <summary>
/// Clipboard history shared by every display. Off by default. SECURITY.md owns the rules: unpinned items stay in
/// memory, pinned ones are encrypted, and content another app marked as excluded is never read. Dispatcher-owned.
/// </summary>
internal sealed class ClipboardHub : IDisposable
{
    public const int FileBytes = 24 * 1024 * 1024;

    /// <summary>One copy often arrives as several messages.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(120), LongestWait = TimeSpan.FromMinutes(15);

    private readonly TimeProvider _clock;
    private readonly ProtectedFile _file;
    private readonly Func<ClipboardContent?> _read;
    private readonly Func<DataObject, bool> _write;
    private readonly DispatcherTimer _settle, _expire;
    private int _session;
    private bool _reading, _changedAgain;

    public ClipboardHub(
        TimeProvider clock, Dispatcher dispatcher, ProtectedFile pinned, Func<ClipboardContent?>? read = null,
        Func<DataObject, bool>? write = null)
    {
        _clock = clock;
        _file = pinned;
        _read = read ?? (() => ClipboardReader.Read(ClipItem.MaximumText, ClipItem.MaximumPicture));
        _write = write ?? ClipData.TryWrite;
        _settle = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = Settle };
        _settle.Tick += async (_, _) => await ReadAsync();
        _expire = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
        _expire.Tick += (_, _) => Refresh();
    }

    public event Action? Changed;

    public bool IsEnabled { get; private set; }

    /// <summary>The last change to the pinned items could not be saved.</summary>
    public bool HasProblem { get; private set; }

    public ClipHistory History { get; private set; } = ClipHistory.Empty;

    internal bool HasTimer => _expire.IsEnabled || _settle.IsEnabled;

    public void Apply(bool enabled)
    {
        if (IsEnabled == enabled)
        {
            return;
        }

        IsEnabled = enabled;
        _session++; // A read that is still running must not bring anything back.
        _settle.Stop();
        HasProblem = false;
        Set(enabled ? Load() : ClipHistory.Empty);
    }

    /// <summary>Call for each clipboard message.</summary>
    public void OnCopied()
    {
        if (IsEnabled)
        {
            _settle.Stop();
            _settle.Start();
        }
    }

    /// <summary>Puts a chosen item on the clipboard, ready to paste. False when that was not possible.</summary>
    public bool PutBack(Guid id) => History.Items.FirstOrDefault(i => i.Id == id) is { } item && _write(ClipData.Create(item));

    public void Pin(Guid id, bool pinned)
    {
        ClipHistory next = History.Pin(id, pinned);
        if (!next.Items.SequenceEqual(History.Items))
        {
            Set(next);
            Save();
        }
    }

    public void Remove(Guid id)
    {
        bool pinned = History.Items.Any(i => i.Id == id && i.IsPinned);
        Set(History.Remove(id));
        if (pinned)
        {
            Save();
        }
    }

    /// <summary>Pinned items stay.</summary>
    public void Clear()
    {
        _session++;
        Set(History.Clear());
    }

    /// <summary>Call after the PC woke up or the clock changed.</summary>
    public void Refresh() => Set(History.Expire(_clock.GetUtcNow()));

    public void Dispose()
    {
        _session++;
        _settle.Stop();
        _expire.Stop();
    }

    internal async Task ReadAsync()
    {
        _settle.Stop();
        if (_reading)
        {
            _changedAgain = true; // One at a time. Another app can block a read for seconds.
            return;
        }

        _reading = true;
        try
        {
            do
            {
                _changedAgain = false;
                int session = _session;
                DateTimeOffset now = _clock.GetUtcNow();
                ClipItem? item = await Task.Run(() => _read() is { } content ? Create(content, now) : null);
                if (item is not null && IsEnabled && session == _session)
                {
                    Set(History.Add(item));
                }
            }
            while (_changedAgain && IsEnabled);
        }
        finally
        {
            _reading = false;
        }
    }

    private static ClipItem? Create(ClipboardContent content, DateTimeOffset now) =>
        content.Files is { } files ? ClipItem.FromFiles(files, now)
        : content.Text is { } text ? ClipItem.FromText(text, now)
        : content.Png is { } png ? ClipPicture.FromPng(png, now)
        : content.Bitmap is { } bitmap ? ClipPicture.FromBitmap(bitmap, now)
        : null;

    private void Set(ClipHistory history)
    {
        _expire.Stop();
        if (IsEnabled && history.NextExpiry is { } next)
        {
            TimeSpan wait = next - _clock.GetUtcNow() + TimeSpan.FromMilliseconds(1);
            _expire.Interval = wait > LongestWait ? LongestWait : wait > TimeSpan.Zero ? wait : TimeSpan.FromMilliseconds(1);
            _expire.Start();
        }

        if (!history.Items.SequenceEqual(History.Items))
        {
            History = history;
            Changed?.Invoke();
        }
    }

    private void Save()
    {
        HasProblem = !_file.TryWrite(History.WritePinned());
        Changed?.Invoke();
    }

    private ClipHistory Load()
    {
        ProtectedFileState state = _file.TryRead(out byte[] content);
        ClipHistory? pinned = state == ProtectedFileState.Read ? ClipHistory.ReadPinned(content) : null;
        HasProblem = pinned is null && state != ProtectedFileState.Missing;
        if (HasProblem)
        {
            _file.SetAside();
        }

        return pinned ?? ClipHistory.Empty;
    }
}
