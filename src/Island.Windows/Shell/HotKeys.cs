using System.Runtime.InteropServices;
using Island.Core.Settings;

namespace Island.Windows.Shell;

/// <summary>System-wide shortcuts delivered to one HWND. Never overrides another application's binding.</summary>
public sealed partial class HotKeys(nint hwnd) : IDisposable
{
    public const int Message = 0x0312;
    private const uint NoRepeat = 0x4000;
    private const int Probe = 0xBFFF; // The highest ID an application may use.
    private readonly HashSet<int> _registered = [];

    /// <summary>Replaces the binding for an ID. Returns false when another application owns the chord.</summary>
    public bool Register(int id, Chord? chord)
    {
        if (_registered.Remove(id))
        {
            _ = UnregisterHotKey(hwnd, id);
        }

        if (chord is null)
        {
            return true;
        }

        if (!RegisterHotKey(hwnd, id, (uint)chord.Modifiers | NoRepeat, (uint)chord.Key))
        {
            return false;
        }

        _registered.Add(id);
        return true;
    }

    /// <summary>Whether a shortcut could be registered right now. One of our own counts as in use.</summary>
    public bool IsFree(Chord chord)
    {
        bool free = Register(Probe, chord);
        _ = Register(Probe, null);
        return free;
    }

    public void Dispose()
    {
        foreach (int id in _registered)
        {
            _ = UnregisterHotKey(hwnd, id);
        }

        _registered.Clear();
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hwnd, int id);
}
