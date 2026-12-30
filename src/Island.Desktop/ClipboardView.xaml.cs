using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Clips;
using Island.Core.Files;
using Island.Core.Tasks;

namespace Island.Desktop;

/// <summary>
/// What was copied lately. Everything here is personal, so only a display that shows details has this page, and
/// nothing stays in it once the page is left.
/// </summary>
internal partial class ClipboardView : UserControl
{
    private readonly ObservableCollection<ClipRow> _rows = [];
    private readonly DispatcherTimer _ages = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(30) }; // As in the task list.
    private readonly TimeProvider _clock = TimeProvider.System;
    private ClipboardHub? _hub;
    private string? _notice;
    private int _shown = 5;

    public ClipboardView()
    {
        InitializeComponent();
        List.ItemsSource = _rows;
        _ages.Tick += (_, _) => ShowRows();
        IsVisibleChanged += (_, _) =>
        {
            _notice = null;
            Schedule();
        };
    }

    internal bool HasTimer => _ages.IsEnabled;

    internal int RowCount => _rows.Count;

    /// <summary>Call only while the page is open on a display that shows details.</summary>
    public void Update(ClipboardHub hub)
    {
        _hub = hub;
        ShowRows();
        Schedule();
    }

    public void Clear()
    {
        _hub = null;
        _rows.Clear();
        Message.Text = string.Empty;
        Schedule();
    }

    /// <summary>A longer list scrolls after this many rows.</summary>
    public void SetRows(int count)
    {
        _shown = count;
        List.MaxHeight = Rows.Height(this, count, _rows.Count(r => r.Header.Length > 0));
    }

    private void ShowRows()
    {
        if (_hub is not { } hub)
        {
            return;
        }

        IReadOnlyList<ClipItem> items = hub.History.Find(null);
        bool pinned = items.Count > 0 && items[0].IsPinned;
        DateTimeOffset now = _clock.GetUtcNow();
        Rows.Synchronise(_rows, items, r => r.Id, i => i.Id, i => new ClipRow(i.Id), (row, item, i) => row.Update(
            item, TaskText.Age(now - item.CopiedAt),
            !pinned ? string.Empty : i == 0 ? "Pinned" : !item.IsPinned && items[i - 1].IsPinned ? "Recent" : string.Empty,
            i == items.Count - 1));
        Filled.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Visibility = items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        ClearButton.IsEnabled = items.Any(i => !i.IsPinned);
        Message.Text = _notice ?? (hub.HasProblem ? "Island couldn't save your pinned items, so they will be gone after a restart." : "Click an item to copy it again");
        SetRows(_shown);
    }

    private void Schedule() => _ages.IsEnabled = IsVisible && _rows.Count > 0;

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row && _hub is { } hub)
        {
            _notice = hub.PutBack(row.Id) ? "Copied. Paste it where you want it." : "Another app is using the clipboard. Try again.";
            Message.Text = _notice;
            IslandWindow.Announce(Message);
        }
    }

    private void OnPin(object sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row)
        {
            _hub?.Pin(row.Id, !row.IsPinned);
        }
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row)
        {
            _hub?.Remove(row.Id);
        }
    }

    private void OnClear(object sender, RoutedEventArgs e) => _hub?.Clear();

    private static ClipRow? Row(object sender) => (sender as FrameworkElement)?.DataContext as ClipRow;
}

internal sealed class ClipRow(Guid id) : INotifyPropertyChanged
{
    private const int LongestSide = 192; // Sharp at 300%, also when a wide picture is cropped to a square.

    /// <summary>One at a time, because a copied picture can have many millions of pixels.</summary>
    private static readonly SemaphoreSlim Decoding = new(1);

    private ClipItem? _item;
    private string _age = string.Empty;
    private bool _requested;

    public event PropertyChangedEventHandler? PropertyChanged;

    public Guid Id { get; } = id;

    public bool IsPinned => _item?.IsPinned == true;

    public string Header { get; private set; } = string.Empty;

    public Visibility HeaderVisibility => Header.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    public Thickness Gap { get; private set; }

    public string Preview => _item switch
    {
        null => string.Empty,
        { Kind: ClipKind.Picture } => "Picture",
        { Preview.Length: 0 } => "Text without visible characters",
        _ => _item.Preview,
    };

    /// <summary>A path is cut at the end, so files show their name instead.</summary>
    public string Title
    {
        get
        {
            if (_item is not { Kind: ClipKind.Files } files)
            {
                return Preview;
            }

            int more = files.Text.AsSpan().Count('\n');
            string name = new ShelfItem(Guid.Empty, files.Text.Split('\n', 2)[0], false).Name;
            return more == 0 ? name : $"{name} and {more} more";
        }
    }

    public string Note => _item?.Kind == ClipKind.Picture ? $"{_item.Text} · {_age}" : _age;

    public string Kind => _item?.Kind switch
    {
        ClipKind.Link => "Link", ClipKind.Files => "Files", ClipKind.Picture => "Picture", _ => "Text",
    };

    public string Glyph => _item?.Kind switch
    {
        ClipKind.Link => "\uE71B", ClipKind.Files => "\uE8A5", ClipKind.Picture => "\uE8B9", _ => "\uE8E4",
    };

    private string Short => Title.Length > 60 ? Title[..60] + "…" : Title;

    public string CopyName => $"Copy {Short}, {Note}";

    public string PinGlyph => IsPinned ? "\uE77A" : "\uE718";

    public string PinTip => IsPinned ? "Unpin" : "Pin, so it stays";

    public string PinName => IsPinned ? $"Unpin {Short}" : $"Pin {Short}";

    public string RemoveName => $"Remove {Short}";

    public Visibility ThumbnailVisibility => _thumbnail is null ? Visibility.Collapsed : Visibility.Visible;

    private ImageSource? _thumbnail;

    /// <summary>Only a row that is drawn asks for this, so pictures further down are never decoded.</summary>
    public ImageSource? Thumbnail
    {
        get
        {
            if (!_requested && _item is { Kind: ClipKind.Picture } picture)
            {
                _requested = true;
                _ = LoadAsync(picture.Picture);
            }

            return _thumbnail;
        }
    }

    internal bool IsThumbnailRequested => _requested;

    public void Update(ClipItem item, string age, string header, bool last)
    {
        var gap = new Thickness(0, 0, 0, last ? 0 : 6);
        if (_item == item && (_age, Header, Gap) == (age, header, gap))
        {
            return;
        }

        (_item, _age, Header, Gap) = (item, age, header, gap);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    private async Task LoadAsync(ReadOnlyMemory<byte> png)
    {
        await Decoding.WaitAsync();
        try
        {
            _thumbnail = await Task.Run(() => Decode(png));
        }
        finally
        {
            Decoding.Release();
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Thumbnail)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ThumbnailVisibility)));
    }

    private static BitmapImage? Decode(ReadOnlyMemory<byte> png)
    {
        try
        {
            using var source = new MemoryStream(png.ToArray());
            BitmapFrame frame = BitmapDecoder.Create(source, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            bool wide = frame.PixelWidth >= frame.PixelHeight;
            source.Position = 0;
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = wide ? Math.Min(frame.PixelWidth, LongestSide) : 0; // Never the full size.
            image.DecodePixelHeight = wide ? 0 : Math.Min(frame.PixelHeight, LongestSide);
            image.StreamSource = source;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception error) when (error is NotSupportedException or FileFormatException or IOException or ArgumentException
            or InvalidOperationException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return null; // The symbol stays.
        }
    }
}
