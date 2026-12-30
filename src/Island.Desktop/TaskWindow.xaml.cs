using System.Windows;
using System.Windows.Interop;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>Ordinary focusable window for keyboard users and displays too small for a card.</summary>
internal partial class TaskWindow : Window
{
    private static readonly Dip PreferredWidth = new(560);
    private static readonly Dip PreferredHeight = new(440);

    private readonly TaskHub _tasks;

    public TaskWindow(TaskHub tasks)
    {
        _tasks = tasks;
        InitializeComponent();
        LocationChanged += (_, _) => Moved?.Invoke();
        SizeChanged += (_, _) => Moved?.Invoke();
    }

    /// <summary>The window may now touch a display with different privacy.</summary>
    public event Action? Moved;

    public PixelRect? NativeBounds => OverlayWindow.GetBounds(new WindowInteropHelper(this).Handle);

    public event Action? SettingsRequested;

    public void Refresh(PrivacyLevel privacy)
    {
        TaskSnapshot snapshot = _tasks.Snapshot;
        Summary.Text = snapshot.Status.GenericText;
        ReadAllButton.IsEnabled = snapshot.Status.Unread > 0;
        Tasks.Update(_tasks, snapshot, privacy);
    }

    /// <summary>Shows and activates the window, centred in the chosen work area.</summary>
    public void Open(Surface screen)
    {
        long width = Math.Min(PreferredWidth.ToPixels(screen.Dpi), screen.Work.Width);
        long height = Math.Min(PreferredHeight.ToPixels(screen.Dpi), screen.Work.Height);
        int left = (int)(screen.Work.Left + (screen.Work.Width - width) / 2);
        int top = (int)(screen.Work.Top + (screen.Work.Height - height) / 2);
        var bounds = new PixelRect(left, top, (int)(left + width), (int)(top + height));

        nint handle = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.Move(handle, bounds);
        OverlayWindow.Move(handle, bounds); // Undo any resize suggested while crossing DPI boundaries.
        Show();
        Activate();
    }

    private void OnReadAll(object sender, RoutedEventArgs e) => _tasks.MarkAllRead();

    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
