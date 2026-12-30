using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Notes;

namespace Island.Desktop;

/// <summary>An ordinary window to write things to do and the note, because the card never takes the keyboard.</summary>
internal partial class NotesWindow : Window
{
    private static readonly Dip PreferredWidth = new(420), PreferredHeight = new(440);

    private readonly NotesHub _notes;
    private readonly DispatcherTimer _save;

    public NotesWindow(NotesHub notes)
    {
        _notes = notes;
        InitializeComponent();
        _save = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(600) };
        _save.Tick += (_, _) => Keep();
        NoteInput.Text = notes.Book.Note.ReplaceLineEndings();
        _save.Stop(); // Filling the box is not typing.
        AddButton.IsEnabled = false;
        PreviewKeyDown += OnKey;
    }

    public void Open(Surface screen) => CentredWindow.Open(this, screen, PreferredWidth, PreferredHeight);

    protected override void OnClosing(CancelEventArgs e)
    {
        Keep();
        base.OnClosing(e);
    }

    /// <summary>Saves what was typed since the last time.</summary>
    internal void Keep()
    {
        if (_save.IsEnabled)
        {
            _save.Stop();
            _notes.Write(NoteInput.Text);
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    private void OnTyped(object sender, TextChangedEventArgs e) => AddButton.IsEnabled = !string.IsNullOrWhiteSpace(ToDoInput.Text);

    private void OnNote(object sender, TextChangedEventArgs e)
    {
        _save?.Stop(); // Null while the window is still being built.
        _save?.Start();
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (_notes.Add(ToDoInput.Text))
        {
            ToDoInput.Clear();
            Message.Text = $"Added. {_notes.Book.Open} to do.";
        }
        else
        {
            Message.Text = _notes.Book.IsFull ? $"The list is full with {NoteBook.Maximum}. Remove something first." : "Write what there is to do.";
        }

        IslandWindow.Announce(Message);
        ToDoInput.Focus(); // Ready for the next one.
    }
}

/// <summary>Where the small windows for writing appear.</summary>
internal static class CentredWindow
{
    /// <summary>Shows and activates the window, centred in the work area. One that is open already stays where it is.</summary>
    public static void Open(Window window, Surface screen, Dip preferredWidth, Dip preferredHeight)
    {
        if (!window.IsVisible)
        {
            long width = Math.Min(preferredWidth.ToPixels(screen.Dpi), screen.Work.Width);
            long height = Math.Min(preferredHeight.ToPixels(screen.Dpi), screen.Work.Height);
            int left = (int)(screen.Work.Left + (screen.Work.Width - width) / 2);
            int top = (int)(screen.Work.Top + (screen.Work.Height - height) / 2);
            var bounds = new PixelRect(left, top, (int)(left + width), (int)(top + height));
            nint handle = new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
            Island.Windows.Windowing.OverlayWindow.Move(handle, bounds);
            Island.Windows.Windowing.OverlayWindow.Move(handle, bounds); // Undo any resize suggested while crossing DPI boundaries.
            window.Show();
        }

        window.Activate(); // Asked for twice: keep what is written.
    }
}
