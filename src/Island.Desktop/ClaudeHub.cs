using System.IO;
using Island.Windows.Agents;

namespace Island.Desktop;

internal enum ClaudeState
{
    /// <summary>Not looked yet, or Claude Code was never used on this PC.</summary>
    Missing,
    Off,
    On,
}

/// <summary>
/// Whether Claude Code tells Island what its sessions do, and the one click that changes it. Its settings files are only
/// written after that click. Dispatcher-owned.
/// </summary>
internal sealed class ClaudeHub(Func<ClaudeSettings> find, string executable)
{
    private bool _receives, _looked;
    private ClaudeFolders _folders;
    private string _problem = string.Empty;

    public event Action? Changed;

    /// <summary>The user wants Island to listen (true) or not. The owner changes the setting.</summary>
    public event Action<bool>? ReceiveRequested;

    public ClaudeState State => _receives && _folders.Connected > 0 ? ClaudeState.On
        : _folders.Found > 0 ? ClaudeState.Off : ClaudeState.Missing;

    public bool IsBusy { get; private set; }

    /// <summary>A line for the card and for Settings.</summary>
    public string Note => IsBusy ? "One moment…"
        : _problem.Length > 0 ? _problem
        : State switch
        {
            ClaudeState.On when _folders.Connected < _folders.Found =>
                $"Claude is connected in {_folders.Connected} of {_folders.Found} settings folders. New sessions show up here.",
            ClaudeState.On => "Claude is connected. New sessions show up here.",
            ClaudeState.Off => "See when Claude works, waits or is done.",
            _ => "Claude Code was not found on this PC.",
        };

    /// <summary>Some folders can still be connected.</summary>
    public bool OffersMore => State != ClaudeState.Missing && !(_receives && _folders.Connected == _folders.Found);

    /// <summary>The last work, for tests.</summary>
    internal Task Work { get; private set; } = Task.CompletedTask;

    public void Apply(bool receives)
    {
        if (_receives != receives || !_looked)
        {
            _receives = receives;
            Look();
        }
    }

    /// <summary>Reads again, because the files belong to Claude Code and others change them too.</summary>
    public void Look()
    {
        _looked = true;
        Work = LookAsync();
    }

    public void Connect() => Start(() =>
    {
        if (!File.Exists(executable))
        {
            return "A part of Island is missing. Install Island again.";
        }

        int failed = find().Connect(executable).Count;
        return failed == 0 ? string.Empty : "Claude Code's settings file could not be changed. Run island claude --connect in a terminal to see why.";
    }, true);

    public void Disconnect() => Start(() =>
        find().Disconnect().Count == 0 ? string.Empty : "Claude Code's settings file could not be changed.", false);

    private void Start(Func<string> change, bool receive)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        Changed?.Invoke();
        Work = ChangeAsync(change, receive);
    }

    private async Task ChangeAsync(Func<string> change, bool receive)
    {
        _problem = await Task.Run(change);
        _folders = await Task.Run(() => find().Read());
        IsBusy = false;
        if (receive == (_folders.Connected > 0))
        {
            ReceiveRequested?.Invoke(receive);
        }

        Changed?.Invoke();
    }

    private async Task LookAsync()
    {
        ClaudeFolders folders = await Task.Run(() => find().Read());
        if (!IsBusy)
        {
            _folders = folders;
            Changed?.Invoke();
        }
    }
}
