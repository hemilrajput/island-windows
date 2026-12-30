using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Island.Core.Settings;

namespace Island.Desktop;

/// <summary>Shows one shortcut and records a new one from the keyboard while it has focus.</summary>
internal partial class ShortcutBox : UserControl
{
    private const string Help =
        "Hold two or more of Ctrl, Alt, Shift and Win, then press a letter, number or F key. Esc cancels. "
        + "If nothing happens, another app uses that shortcut.";

    private Chord? _chord;
    private bool _taken;

    public ShortcutBox() => InitializeComponent();

    /// <summary>Applies a choice and returns why it was refused, or null. A null chord turns the shortcut off.</summary>
    public Func<Chord?, string?> Choose { get; set; } = _ => null;

    public string Title
    {
        get => TitleText.Text;
        set => TitleText.Text = value;
    }

    public bool IsRecording { get; private set; }

    public void Show(Chord? chord, bool taken)
    {
        _chord = chord;
        _taken = taken;
        if (!IsRecording) // An unrelated update must not interrupt.
        {
            ShowCurrent();
        }
    }

    /// <summary>Also called for a shortcut Island itself owns, because Windows sends those as an action and not as keys.</summary>
    public void Submit(Chord chord)
    {
        if (Choose(chord) is { } problem)
        {
            Say(problem);
            Record.Content = "Press another shortcut…";
        }
        else
        {
            Stop();
        }
    }

    private void OnRecord(object sender, RoutedEventArgs e)
    {
        if (IsRecording)
        {
            Stop();
            return;
        }

        Record.Focus(); // Assistive technology can click without moving the keyboard.
        IsRecording = true;
        Record.Content = "Press the new shortcut…";
        AutomationProperties.SetName(Record, $"{Title}. Press the new shortcut");
        Say(Help);
    }

    private void OnOff(object sender, RoutedEventArgs e)
    {
        IsRecording = false;
        _ = Choose(null);
        ShowCurrent();
    }

    private void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (IsRecording)
        {
            Stop();
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (!IsRecording)
        {
            return;
        }

        Key key = e.Key switch
        {
            Key.System => e.SystemKey, // Any combination with Alt.
            Key.ImeProcessed => e.ImeProcessedKey,
            Key.DeadCharProcessed => e.DeadCharProcessedKey,
            _ => e.Key,
        };
        ModifierKeys held = Keyboard.Modifiers;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin))
        {
            held |= ModifierKeys.Windows;
        }

        if (key == Key.Tab && held is ModifierKeys.None or ModifierKeys.Shift)
        {
            return; // Moves on, which also cancels.
        }

        e.Handled = true;
        if (e.IsRepeat || key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
        {
            return;
        }

        if (key == Key.Escape && held == ModifierKeys.None)
        {
            Stop();
        }
        else if (Chord.TryCreate((ChordModifiers)held, KeyInterop.VirtualKeyFromKey(key), out Chord? chord)) // Same bits.
        {
            Submit(chord);
        }
        else
        {
            Say(Help);
        }
    }

    private void Stop()
    {
        IsRecording = false;
        ShowCurrent();
    }

    private void ShowCurrent()
    {
        string text = _chord?.ToString() ?? "Off";
        Record.Content = text;
        AutomationProperties.SetName(Record, $"{Title}: {text}. Change");
        AutomationProperties.SetName(Off, $"Turn off {Title}");
        Off.Visibility = _chord is null ? Visibility.Collapsed : Visibility.Visible;
        Say(_taken ? "Another app uses this shortcut, so it doesn’t work here. Choose a different one." : string.Empty);
    }

    private void Say(string text)
    {
        bool changed = Message.Text != text;
        Message.Text = text;
        Message.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (changed && text.Length > 0)
        {
            IslandWindow.Announce(Message);
        }
    }
}
