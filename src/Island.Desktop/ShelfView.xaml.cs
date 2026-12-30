using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Island.Core.Files;
using Island.Core.Settings;

namespace Island.Desktop;

/// <summary>
/// Files kept at hand. Only references are kept, so nothing here moves, changes or opens a file. Without details the
/// rows are left out, not hidden, and only a count remains.
/// </summary>
internal partial class ShelfView : UserControl
{
    /// <summary>The target decides between these two. Moving is never offered, because Island must not make files disappear.</summary>
    public const DragDropEffects Offered = DragDropEffects.Copy | DragDropEffects.Link;

    private readonly ObservableCollection<ShelfRow> _rows = [];
    private ShelfHub? _hub;
    private PrivacyLevel _privacy;
    private (Point At, Guid Id)? _pressed;
    private string? _notice; // What just happened, until the shelf changes again.
    private bool _over;
    private HashSet<Guid> _selected = [];

    public ShelfView()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
        Drag = (data, effects) => Mouse.LeftButton == MouseButtonState.Pressed ? DragDrop.DoDragDrop(this, data, effects) : DragDropEffects.None;
        IsVisibleChanged += (_, _) => (_notice, _selected) = (null, []);
    }

    /// <summary>Hands the files to Windows. Returns when the drag ends. Replaced in tests.</summary>
    internal Func<DataObject, DragDropEffects, DragDropEffects> Drag { get; set; }

    /// <summary>A file from this shelf is being dragged out.</summary>
    public bool IsDragging { get; private set; }

    internal int RowCount => _rows.Count;

    /// <summary>Call only while the page is open.</summary>
    public void Update(ShelfHub hub, PrivacyLevel privacy)
    {
        (_hub, _privacy) = (hub, privacy);
        bool details = privacy == PrivacyLevel.Details, empty = hub.Shelf.Items.Count == 0;
        IReadOnlyList<ShelfItem> items = details ? hub.Shelf.Items : [];
        Rows.Synchronise(_rows, items, r => r.Id, i => i.Id, i => new ShelfRow(i), (row, _, i) => row.SetLast(i == items.Count - 1));
        _selected.IntersectWith(items.Select(i => i.Id));
        ShowSelection();
        List.Visibility = Show(details);
        Filled.Visibility = Show(!empty);
        Empty.Visibility = Show(empty);
        ShowMessage();
    }

    public void Clear()
    {
        _hub = null;
        _rows.Clear();
        _selected.Clear();
        Message.Text = string.Empty;
    }

    /// <summary>A longer list scrolls after this many rows.</summary>
    public void SetRows(int count) => List.MaxHeight = Rows.Height(this, count);

    /// <summary>Shows that letting go here adds the files.</summary>
    public void ShowTarget(bool over)
    {
        _over = over;
        Target.Visibility = Show(over);
        ShowMessage();
    }

    /// <summary>Tells how a drop went. Says nothing about files that arrived, because they are in sight.</summary>
    public void Explain(int refused)
    {
        _notice = refused == 0 ? null
            : _hub?.Shelf.Items.Count >= Shelf.Maximum ? $"The shelf is full. It holds {Shelf.Maximum} files."
            : refused == 1 ? "1 item couldn't be added." : $"{refused} items couldn't be added.";
        ShowMessage();
    }

    /// <summary>One click selects a file, another lets go of it.</summary>
    internal void Toggle(Guid id)
    {
        if (!_selected.Remove(id))
        {
            _selected.Add(id);
        }

        _notice = null;
        ShowSelection();
    }

    private void ShowSelection()
    {
        foreach (ShelfRow row in _rows)
        {
            row.SetSelected(_selected.Contains(row.Id));
        }

        bool all = _selected.Count > 0 && _selected.Count == _rows.Count;
        SelectButton.Visibility = Show(_rows.Count > 1);
        SelectButton.Content = all ? "Select none" : "Select all";
        ShowMessage();
    }

    private void OnSelectAll(object sender, RoutedEventArgs e)
    {
        _selected = _selected.Count == _rows.Count ? [] : [.. _rows.Select(r => r.Id)];
        _notice = null;
        ShowSelection();
    }

    /// <summary>
    /// Takes the whole selection when this file is a part of it, otherwise this file alone. Looks first whether they
    /// still exist, away from the dispatcher.
    /// </summary>
    internal async Task DragOutAsync(Guid id)
    {
        if (IsDragging || _hub is not { } hub)
        {
            return;
        }

        HashSet<Guid> chosen = _selected.Contains(id) ? [.. _selected] : [id];
        IsDragging = true;
        try
        {
            string[] paths = await hub.TakeAsync(chosen);
            if (paths.Length == 0)
            {
                _notice = chosen.Count == 1 ? "That file is no longer there." : "Those files are no longer there.";
                ShowMessage();
                return;
            }

            var files = new StringCollection();
            files.AddRange(paths);
            var data = new DataObject();
            data.SetFileDropList(files);
            if (Drag(data, Offered) != DragDropEffects.None && _selected.Count > 0)
            {
                _selected.Clear(); // They have arrived. Ready for the next ones.
                ShowSelection();
            }
        }
        catch (ExternalException)
        {
            // The other app failed to take it. The file and the shelf are as they were.
        }
        finally
        {
            IsDragging = false;
            Mouse.Synchronize(); // Windows kept the pointer to itself during the drag.
        }
    }

    private void ShowMessage() => Message.Text = _hub is null ? string.Empty
        : _over ? "Drop to add"
        : _notice ?? (_hub.Shelf.Items.Count == 0 ? string.Empty
            : _selected.Count > 0 ? $"{_selected.Count} of {_rows.Count} selected"
            : _hub.Shelf.Describe(PrivacyLevel.Generic)); // The name is on its row already.

    private void OnRowDown(object sender, MouseButtonEventArgs e) =>
        _pressed = sender is FrameworkElement { DataContext: ShelfRow row } ? (e.GetPosition(this), row.Id) : null;

    private void OnRowUp(object sender, MouseButtonEventArgs e)
    {
        // Still pressed means that it did not become a drag.
        if (_pressed is { } pressed && sender is FrameworkElement { DataContext: ShelfRow row } && row.Id == pressed.Id)
        {
            _pressed = null;
            Toggle(row.Id);
        }
    }

    private async void OnListMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _pressed = null;
        }
        else if (_pressed is { } from)
        {
            Vector moved = e.GetPosition(this) - from.At;
            if (Math.Abs(moved.X) >= SystemParameters.MinimumHorizontalDragDistance
                || Math.Abs(moved.Y) >= SystemParameters.MinimumVerticalDragDistance)
            {
                _pressed = null;
                await DragOutAsync(from.Id); // Even when a fast hand is over the next row already.
            }
        }
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ShelfRow row })
        {
            _hub?.Remove(row.Id);
        }
    }

    private void OnClear(object sender, RoutedEventArgs e) => _hub?.Clear();

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}

internal sealed class ShelfRow(ShelfItem item) : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public Guid Id => item.Id;

    public string Title => item.Name;

    public string Path => item.Path;

    /// <summary>Only the folder's own name. The whole path is in the tooltip.</summary>
    public string Folder => System.IO.Path.GetDirectoryName(item.Path) is { Length: > 0 } folder
        ? new ShelfItem(Guid.Empty, folder, true).Name : "Drive";

    public string Glyph => item.IsFolder ? "\uE8B7" : "\uE8A5";

    public string Kind => item.IsFolder ? "Folder" : "File";

    public string RemoveName => $"Remove {Title} from the shelf";

    public bool IsSelected { get; private set; }

    public Tone Tone => IsSelected ? Tone.Active : Tone.Neutral;

    public string Status => IsSelected ? "Selected" : string.Empty;

    public void SetSelected(bool selected)
    {
        if (IsSelected != selected)
        {
            IsSelected = selected;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(string.Empty));
        }
    }

    public Thickness Gap { get; private set; } = new(0, 0, 0, 6);

    public void SetLast(bool last)
    {
        var gap = new Thickness(0, 0, 0, last ? 0 : 6);
        if (Gap != gap)
        {
            Gap = gap;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Gap)));
        }
    }
}
