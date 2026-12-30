using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Island.Core.Notes;

namespace Island.Desktop;

/// <summary>Things to do and the note. Both are private, so only a display that may show details has this page.</summary>
internal partial class NotesView : UserControl
{
    private const int FirstRows = 4, MoreRows = 10; // With a short note the page needs no scrolling.

    private readonly ObservableCollection<ToDoRow> _rows = [];
    private NotesHub? _hub;
    private int _limit = FirstRows;

    public NotesView()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
        IsVisibleChanged += (_, _) => _limit = FirstRows;
    }

    /// <summary>The card cannot take the keyboard, so writing needs a window.</summary>
    public event Action? WriteRequested;

    /// <summary>More rows are shown, so the card may need more room.</summary>
    public event Action? Grown;

    /// <summary>Call only while the page is open.</summary>
    public void Update(NotesHub hub)
    {
        _hub = hub;
        NoteBook book = hub.Book;
        ToDo[] all = [.. book.Arranged], shown = [.. all.Take(_limit)];
        Rows.Synchronise(_rows, shown, r => r.Id, i => i.Id, i => new ToDoRow(i.Id), (row, item, _) => row.Update(item));
        ListHeading.Text = book.Open == 0 ? "To do" : $"To do · {book.Open}";
        MoreButton.Visibility = Show(all.Length > shown.Length);
        MoreButton.Content = $"Show {Math.Min(all.Length - shown.Length, MoreRows)} more";
        ClearButton.Visibility = Show(all.Any(i => i.IsDone));
        AddButton.IsEnabled = !book.IsFull;
        NothingText.Visibility = Show(all.Length == 0);
        string note = book.Note.Trim();
        NoteText.Text = note;
        NoteBox.Visibility = Show(note.Length > 0);
        NoNote.Visibility = Show(note.Length == 0);
        EditButton.Content = note.Length == 0 ? "Write" : "Edit";
        AutomationProperties.SetName(EditButton, note.Length == 0 ? "Write a note" : "Edit note");
        Problem.Visibility = Show(hub.HasProblem);
    }

    /// <summary>Nothing private stays behind when the page is left.</summary>
    public void Clear()
    {
        _hub = null;
        _rows.Clear();
        NoteText.Text = string.Empty;
    }

    private void OnWrite(object sender, RoutedEventArgs e) => WriteRequested?.Invoke();

    private void OnClear(object sender, RoutedEventArgs e) => _hub?.ClearDone();

    private void OnMore(object sender, RoutedEventArgs e)
    {
        _limit += MoreRows;
        if (_hub is { } hub)
        {
            Update(hub);
            Grown?.Invoke();
        }
    }

    private void OnAction(object sender, RoutedEventArgs e)
    {
        if (_hub is { } hub && sender is Button { DataContext: ToDoRow row, Tag: string action })
        {
            if (action == "Toggle")
            {
                hub.Toggle(row.Id);
            }
            else
            {
                hub.Remove(row.Id);
            }
        }
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}

internal sealed class ToDoRow(Guid id) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; } = id;

    public string Text { get; private set; } = string.Empty;

    public bool IsDone { get; private set; }

    public string Glyph => IsDone ? "\uE930" : "\uEA3A";

    public string Action => IsDone ? "Not done yet" : "Done";

    public string ToggleName => IsDone ? $"Done: {Text}. Mark as not done" : $"Mark as done: {Text}";

    public string RemoveName => $"Remove {Text}";

    public void Update(ToDo item)
    {
        if ((Text, IsDone) != (item.Text, item.IsDone))
        {
            (Text, IsDone) = (item.Text, item.IsDone);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        }
    }
}
