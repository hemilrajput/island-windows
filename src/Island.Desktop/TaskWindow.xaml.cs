using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Settings;
using Island.Core.Tasks;
using Island.Core.Time;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>Ordinary focusable window for keyboard users and displays too small for a card.</summary>
internal partial class TaskWindow : Window
{
    private static readonly Dip PreferredWidth = new(560);
    private static readonly Dip PreferredHeight = new(440);
    private static readonly Dip ProtectedWidth = new(480);
    private static readonly Dip ProtectedHeight = new(308);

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
        Tasks.SettingsRequested += () => SettingsRequested?.Invoke();
        Tasks.PersonalRequested += () => PersonalRequested?.Invoke();
        Tasks.TestRequested += () => TestRequested?.Invoke();
        Tasks.IntegrationsRequested += () => IntegrationsRequested?.Invoke();
    }

    /// <summary>The window may now touch a display with different privacy.</summary>
    public event Action? Moved;

    /// <summary>What a window with these bounds may show. Must be generic while displays are unsettled.</summary>
    public Func<PixelRect, PrivacyLevel> ResolvePrivacy { get; init; } = _ => PrivacyLevel.Generic;

    public PixelRect? NativeBounds => OverlayWindow.GetBounds(new WindowInteropHelper(this).Handle);

    public event Action? SettingsRequested;

    /// <summary>Someone wants the details withheld here shown on a display that allows them.</summary>
    public event Action? PersonalRequested;

    public event Action? TestRequested;

    public event Action? IntegrationsRequested;

    public void Explain(string text) => Tasks.Explain(text);

    /// <summary>Screen is the full bounds of the display this window is on, if known.</summary>
    public void Refresh(PrivacyReason reason, bool offersPersonal = false, PixelRect? screen = null, int displayNumber = 0)
    {
        reason = _held is null || reason != PrivacyReason.None ? reason : PrivacyReason.Unverified;
        _detailed = reason == PrivacyReason.None;
        TaskSnapshot snapshot = _tasks.Snapshot;
        Summary.Text = displayNumber > 0 ? $"Tasks · Display {displayNumber}" : "Tasks";
        SettingsButton.Visibility = _detailed ? Visibility.Visible : Visibility.Collapsed;
        StatusLine.Visibility = _detailed && snapshot.Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        Chips.Update(snapshot.Status, _detailed ? snapshot.Items.Count : 0);
        ReadAllButton.Visibility = _detailed ? Visibility.Visible : Visibility.Collapsed;
        Filter.Visibility = _detailed && snapshot.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ThisScreen.IsEnabled = screen is not null;
        Tasks.Update(
            _tasks, snapshot, reason, offersPersonal, new TaskOrigin(ThisScreen.IsChecked == true ? screen : null));
        ReadAllButton.IsEnabled = Tasks.UnreadKeys.Count > 0;
        TaskTotals? totals = _detailed ? snapshot.Totals : null;
        Totals.Visibility = totals is null ? Visibility.Collapsed : Visibility.Visible;
        Totals.Text = totals is null ? string.Empty
            : $"Since {Since(totals.Since)}: {totals.Ended} ended · {TaskTimeline.Length(totals.Worked)} working · {TaskTimeline.Length(totals.Waited)} waiting for you";

        string Since(DateTimeOffset at)
        {
            DateOnly day = TimeText.Day(at, _tasks.Zone);
            string clock = TimeText.Clock(at, _tasks.Zone);
            return day == TimeText.Day(_tasks.Now, _tasks.Zone) ? clock : $"{day.ToString("d MMM", CultureInfo.InvariantCulture)} {clock}";
        }
    }

    /// <summary>Shows and activates the window, centred in the chosen work area.</summary>
    public void Open(Surface screen, bool allowDetails)
    {
        // This hint affects only sizing. Refresh authorises content from the real bounds after the move.
        if (WindowState != WindowState.Normal)
        {
            WindowState = WindowState.Normal;
        }

        Dip w = allowDetails ? PreferredWidth : ProtectedWidth;
        Dip h = allowDetails ? PreferredHeight : ProtectedHeight;
        long width = Math.Min(w.ToPixels(screen.Dpi), screen.Work.Width);
        long height = Math.Min(h.ToPixels(screen.Dpi), screen.Work.Height);
        int left = (int)(screen.Work.Left + (screen.Work.Width - width) / 2);
        int top = (int)(screen.Work.Top + (screen.Work.Height - height) / 2);
        MoveTo(new PixelRect(left, top, (int)(left + width), (int)(top + height)));
        Show();
        Activate();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && IsKeyboardFocusWithin)
        {
            e.Handled = true;
            Close();
        }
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
            Refresh(PrivacyReason.Unverified);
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

    private void OnReadAll(object sender, RoutedEventArgs e)
    {
        if (_detailed)
        {
            _tasks.MarkRead(Tasks.UnreadKeys); // Only what the filter shows.
        }
    }

    private void OnFilter(object sender, RoutedEventArgs e) => Moved?.Invoke();

    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
