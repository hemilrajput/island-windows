using System.Windows;
using System.Windows.Interop;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Presentation;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>Ordinary focusable window for keyboard users and displays too small for a card.</summary>
internal partial class TaskWindow : Window
{
    private static readonly Dip PreferredWidth = new(560);
    private static readonly Dip PreferredHeight = new(440);

    public TaskWindow() => InitializeComponent();

    public event Action? SettingsRequested;

    public void SetStatus(IslandStatus status)
    {
        Summary.Text = status.GenericText;
        Counts.Text = $"Active: {status.Active}\nWaiting for you: {status.Waiting}\nUnread: {status.Unread}";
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

    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
