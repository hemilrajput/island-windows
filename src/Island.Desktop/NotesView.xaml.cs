using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Island.Core.Notes;

namespace Island.Desktop;

/// <summary>Things to do and the note. Both are private, so only a display that may show details has this page.</summary>
internal partial class NotesView : UserControl
{
    private const int FirstRows = 4, MoreRows = 10; // With a short note the page needs no scrolling.

    private readonly ObservableCollection<ToDoRow> _rows = [];
    private readonly DispatcherTimer _save;
    private NotesHub? _hub;
    private int _limit = FirstRows;
    private string _draft = string.Empty; // Something to do that was not added yet, while the page is closed.
    private bool _filling;

    public NotesView()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
        IsVisibleChanged += (_, _) => _limit = FirstRows;
        _save = new DispatcherTimer(DispatcherPriority.Background, Dispatcher) { Interval = TimeSpan.FromMilliseconds(600) };
        _save.Tick += (_, _) => Keep();
        NoteInput.LostKeyboardFocus += (_, _) => Keep();
        NoteBox.SizeChanged += (_, _) => Grown?.Invoke();
        AddInput.TextChanged += (_, _) => Say(string.Empty);
        AddInput.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Add();
            }
        };
    }

    /// <summary>Someone wants to write, so the card needs the keyboard.</summary>
    public event Action? WritingRequested;

    /// <summary>There is more to show, so the card may need more room.</summary>
    public event Action? Grown;

    /// <summary>Call only while the page is open.</summary>
    public void Update(NotesHub hub)
    {
        if (_hub is null)
        {
            AddInput.Text = _draft;
        }

        _hub = hub;
        NoteBook book = hub.Book;
        ToDo[] all = [.. book.Arranged], shown = [.. all.Take(_limit)];
        Rows.Synchronise(_rows, shown, r => r.Id, i => i.Id, i => new ToDoRow(i.Id), (row, item, _) => row.Update(item));
        ListHeading.Text = book.Open == 0 ? "To do" : $"To do · {book.Open}";
        MoreButton.Visibility = Show(all.Length > shown.Length);
        MoreButton.Content = $"Show {Math.Min(all.Length - shown.Length, MoreRows)} more";
        ClearButton.Visibility = Show(all.Any(i => i.IsDone));
        if (!_save.IsEnabled && !NoteInput.IsKeyboardFocusWithin) // Never under the hands of someone who types.
        {
            Fill(book.Note);
        }

        Problem.Visibility = Show(hub.HasProblem);
    }

    /// <summary>Nothing private stays behind when the page is left. The last words of the note are saved.</summary>
    public void Clear()
    {
        if (_hub is null)
        {
            return;
        }

        Keep();
        if (_hub is null)
        {
            return; // Saving told the card, which left the page already.
        }

        _hub = null;
        _rows.Clear();
        _draft = AddInput.Text;
        AddInput.Text = string.Empty;
        Fill(string.Empty);
        foreach (TextBox box in new[] { AddInput, NoteInput })
        {
            box.IsUndoEnabled = false; // Forgets what could be brought back.
            box.IsUndoEnabled = true;
        }
    }

    /// <summary>Saves what was typed since the last time.</summary>
    public void Keep()
    {
        if (_save.IsEnabled)
        {
            _save.Stop();
            _hub?.Write(NoteInput.Text);
        }
    }

    private void Fill(string note)
    {
        string text = note.ReplaceLineEndings();
        if (NoteInput.Text != text)
        {
            _filling = true; // Not typing.
            NoteInput.Text = text;
            _filling = false;
        }
    }

    private void OnNote(object sender, TextChangedEventArgs e)
    {
        if (!_filling && _hub is not null)
        {
            _save.Stop();
            _save.Start();
        }
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(AddInput.Text))
        {
            WritingRequested?.Invoke();
            AddInput.Focus();
        }
        else
        {
            Add();
        }
    }

    private void Add()
    {
        if (_hub is not { } hub)
        {
            return;
        }

        if (hub.Add(AddInput.Text))
        {
            AddInput.Clear(); // Ready for the next one.
            Grown?.Invoke();
        }
        else if (hub.Book.IsFull)
        {
            Say($"The list is full with {NoteBook.Maximum}. Remove something first.");
        }
    }

    private void Say(string words)
    {
        if (Message.Text != words)
        {
            Message.Text = words;
            Message.Visibility = Show(words.Length > 0);
            Grown?.Invoke();
            if (words.Length > 0)
            {
                IslandWindow.Announce(Message);
            }
        }
    }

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
