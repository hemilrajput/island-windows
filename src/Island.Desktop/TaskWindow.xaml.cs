using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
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

    private const int Minimised = -32000; // Where Windows parks a minimised window.

    private bool _detailed;
    private PixelRect? _held;
    private int _frames;
    private bool _exact; // The bounds being applied were calculated for the target display.
    private bool _heldExact;

    public TaskWindow(TaskHub tasks)
    {
        _tasks = tasks;
        InitializeComponent();
        LocationChanged += (_, _) => Moved?.Invoke();
        SizeChanged += (_, _) => Moved?.Invoke();
    }

    /// <summary>The window may now touch a display with different privacy.</summary>
    public event Action? Moved;

    /// <summary>What a window with these bounds may show. Must be generic while displays are unsettled.</summary>
    public Func<PixelRect, PrivacyLevel> ResolvePrivacy { get; init; } = _ => PrivacyLevel.Generic;

    public PixelRect? NativeBounds => OverlayWindow.GetBounds(new WindowInteropHelper(this).Handle);

    public event Action? SettingsRequested;

    public void Refresh(PrivacyLevel privacy)
    {
        privacy = _held is null ? privacy : PrivacyLevel.Generic;
        _detailed = privacy == PrivacyLevel.Details;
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
        MoveTo(new PixelRect(left, top, (int)(left + width), (int)(top + height)));
        Show();
        Activate();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(OnMessage);
    }

    protected override void OnClosed(EventArgs e)
    {
        CompositionTarget.Rendering -= OnFrame;
        base.OnClosed(e);
    }

    private void MoveTo(PixelRect bounds)
    {
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        _exact = true;
        OverlayWindow.Move(handle, bounds);
        OverlayWindow.Move(handle, bounds); // Undo any resize suggested while crossing DPI boundaries.
        _exact = false;
    }

    /// <summary>
    /// Windows asks before every move, drag, snap or resize. A window showing details is held in
    /// place until its redacted content is on screen, so no frame of them reaches another display.
    /// </summary>
    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != OverlayWindow.WmWindowPosChanging || (!_detailed && _held is null)
            || OverlayWindow.GetProposedBounds(hwnd, lParam) is not { } proposed)
        {
            return 0;
        }

        if (_held is null)
        {
            if (!IsVisible || proposed.Left <= Minimised || ResolvePrivacy(proposed) == PrivacyLevel.Details)
            {
                return 0;
            }

            _held = proposed;
            _frames = 0;
            Refresh(PrivacyLevel.Generic);
            UpdateLayout();
            CompositionTarget.Rendering += OnFrame;
        }

        _held = proposed;
        _heldExact = _exact;
        OverlayWindow.HoldPosition(lParam);
        return 0;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        // The first event precedes the redacted frame and the second follows its submission.
        if (++_frames < 3 || _held is not { } bounds)
        {
            return;
        }

        CompositionTarget.Rendering -= OnFrame;
        OverlayWindow.WaitForComposition();
        _held = null;
        if (_heldExact)
        {
            MoveTo(bounds);
        }
        else
        {
            // The user's own move: let Windows rescale it, or the window grows on every round trip.
            OverlayWindow.Move(new WindowInteropHelper(this).Handle, bounds);
        }

        Moved?.Invoke(); // Details return only if the final position allows them.
    }

    private void OnReadAll(object sender, RoutedEventArgs e) => _tasks.MarkAllRead();

    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
