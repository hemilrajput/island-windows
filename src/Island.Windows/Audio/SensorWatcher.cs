using System.Runtime.InteropServices;
using System.Security;
using Island.Core.Audio;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Island.Windows.Audio;

public interface ISensorWatcher : IDisposable
{
    /// <summary>Raised on a pool thread. Read again on the owning thread, which also asks for the next change.</summary>
    event Action? Changed;

    SensorUse Read();
}

/// <summary>
/// Reads which apps Windows says are using the microphone or camera, from the records behind its own privacy page.
/// Their layout is not documented, so anything unexpected counts as not in use. Never opens either device.
/// </summary>
public sealed partial class SensorWatcher : ISensorWatcher
{
    public const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";

    private const uint Names = 1, Values = 4, AnyThread = 0x10000000;

    private readonly Kind[] _kinds;

    public SensorWatcher(string store = Store) => _kinds = [new(this, $@"{store}\microphone"), new(this, $@"{store}\webcam")];

    public event Action? Changed;

    /// <summary>False when Windows keeps no such records here, so the sign can never appear.</summary>
    public bool IsSupported => _kinds.All(k => k.Key is not null);

    public SensorUse Read() => new(_kinds[0].Read(), _kinds[1].Read());

    public void Dispose()
    {
        Changed = null;
        foreach (Kind kind in _kinds)
        {
            kind.Dispose();
        }
    }

    [LibraryImport("advapi32.dll")]
    private static partial int RegNotifyChangeKeyValue(
        SafeRegistryHandle key, [MarshalAs(UnmanagedType.Bool)] bool subtree, uint filter, SafeWaitHandle signal,
        [MarshalAs(UnmanagedType.Bool)] bool asynchronous);

    private sealed class Kind : IDisposable
    {
        private readonly AutoResetEvent _signal = new(false);
        private readonly RegisteredWaitHandle _wait;
        private bool _armed;

        public Kind(SensorWatcher owner, string path)
        {
            try
            {
                Key = Registry.CurrentUser.OpenSubKey(path);
            }
            catch (SecurityException)
            {
            }

            _wait = ThreadPool.RegisterWaitForSingleObject(
                _signal,
                (_, _) =>
                {
                    Volatile.Write(ref _armed, false);
                    owner.Changed?.Invoke();
                },
                null, Timeout.Infinite, executeOnlyOnce: false);
        }

        public RegistryKey? Key { get; }

        public string? Read()
        {
            if (Key is null)
            {
                return null;
            }

            if (!Volatile.Read(ref _armed)) // Ask first, so a change during the read is not missed.
            {
                Volatile.Write(ref _armed, true);
                if (RegNotifyChangeKeyValue(Key.Handle, true, Names | Values | AnyThread, _signal.SafeWaitHandle, true) != 0)
                {
                    Volatile.Write(ref _armed, false);
                }
            }

            try
            {
                using RegistryKey? desktop = Key.OpenSubKey("NonPackaged");
                return SensorUse.Summarise([.. InUse(Key, true), .. desktop is null ? [] : InUse(desktop, false)]);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
            {
                return null; // The records changed while being read; another notification follows.
            }
        }

        public void Dispose()
        {
            _wait.Unregister(null);
            Key?.Dispose();
            _signal.Dispose();
        }

        private static List<string> InUse(RegistryKey parent, bool packaged)
        {
            var apps = new List<string>();
            foreach (string name in parent.GetSubKeyNames())
            {
                using RegistryKey? app = parent.OpenSubKey(name);
                if (app?.GetValue("LastUsedTimeStart") is long and > 0 && app.GetValue("LastUsedTimeStop") is 0L)
                {
                    apps.Add(SensorUse.AppName(name, packaged));
                }
            }

            return apps;
        }
    }
}
