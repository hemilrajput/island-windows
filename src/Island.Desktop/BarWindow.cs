using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Pc;
using Island.Core.Taskbar;
using Island.Core.Time;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>
/// Island's own taskbar on one display. It lies exactly over the one of Windows, which stays there and keeps its room.
/// </summary>
internal sealed class BarWindow : Window
{
    /// <summary>Of every block on the bar, the island's too.</summary>
    public const int BlockHeight = 40, Corner = 13;

    private const double StartWidth = 40;

    private readonly TimeProvider _clock;
    private readonly StackPanel _apps = new() { Orientation = Orientation.Horizontal };
    private readonly Border _dock, _tools;
    private readonly Canvas _room = new();
    private readonly BarButton _hidden;
    private readonly TextBlock _time, _date, _network, _battery, _percent;
    private readonly Ticker _minute;
    private readonly HwndSource _source;

    public BarWindow(TimeProvider clock)
    {
        _clock = clock;
        Title = "Island taskbar";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = ShowActivated = Focusable = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
        FontSize = 13;
        SetResourceReference(BackgroundProperty, "Island.Surface");
        SetResourceReference(ForegroundProperty, "Island.Text");

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(BarButton.Of("\uF0E2", "Start", () => OpenPanel(ShellKeys.OpenStart), StartWidth));
        row.Children.Add(BarButton.Of("\uE721", "Search", () => OpenPanel(ShellKeys.OpenSearch), StartWidth));
        var line = new Border { Width = 1, Margin = new Thickness(5, 9, 5, 9) };
        line.SetResourceReference(Border.BackgroundProperty, "Island.TileEdge");
        row.Children.Add(line);
        row.Children.Add(_apps);
        _dock = Capsule(row);

        _hidden = BarButton.Of("\uE70E", "Hidden icons", () => HiddenIconsRequested?.Invoke(), 30);
        (_network, _battery) = (BarButton.Glyph(string.Empty, 15), BarButton.Glyph(string.Empty, 17));
        _battery.Margin = new Thickness(8, 0, 5, 0);
        _percent = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var state = new BarButton
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 10, 0), Children = { _network, _battery, _percent } },
            ToolTip = "Quick settings",
        };
        AutomationProperties.SetName(state, "Quick settings");
        state.Click += (_, _) => ControlsRequested?.Invoke(this);
        State = state;
        _time = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
        _date = new TextBlock { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right };
        _date.SetResourceReference(ForegroundProperty, "Island.Secondary");
        Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);
        Clock = new BarButton { Content = new StackPanel { Margin = new Thickness(10, 0, 10, 1), Children = { _time, _date } } };
        Clock.Click += (_, _) => OpenPanel(ShellKeys.OpenNotifications);
        var end = new StackPanel { Orientation = Orientation.Horizontal, Children = { _hidden, state, Clock } };
        _tools = Capsule(end);

        // The last pixels of the display show the desktop, where people expect it.
        var desktop = new Border { Width = 6, HorizontalAlignment = HorizontalAlignment.Right, Background = Brushes.Transparent, ToolTip = "Show desktop" };
        desktop.MouseEnter += (_, _) => desktop.SetResourceReference(Border.BackgroundProperty, "Island.FillHover");
        desktop.MouseLeave += (_, _) => desktop.Background = Brushes.Transparent;
        desktop.MouseLeftButtonUp += (_, _) => ShellKeys.ShowDesktop();
        var edge = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Top };
        edge.SetResourceReference(Border.BackgroundProperty, "Island.Border");

        _room.Children.Add(_dock);
        _room.Children.Add(_tools);
        Content = new Grid { Background = Brushes.Transparent, Children = { _room, edge, desktop } };
        MouseRightButtonUp += (_, e) =>
        {
            if (!e.Handled)
            {
                MenuRequested?.Invoke(this);
            }
        };
        _minute = new Ticker(_time, () => TimeText.UntilNextMinute(_clock.GetLocalNow()), ShowTime);

        Handle = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.MakePassive(Handle);
        _source = HwndSource.FromHwnd(Handle);
        _source.AddHook(OnMessage);
    }

    /// <summary>Everything that is not free, in pixels of the screen, so the island finds its place.</summary>
    public IReadOnlyList<PixelRect> Taken { get; private set; } = [];

    public nint Handle { get; }

    internal BarButton Clock { get; }

    internal BarButton State { get; }

    internal IEnumerable<AppButton> Apps => _apps.Children.OfType<AppButton>();

    internal FrameworkElement Dock => _dock;

    internal FrameworkElement ToolsPart => _tools;

    public event Action<BarWindow, AppButton>? AppClicked;

    /// <summary>The middle button, which starts another one.</summary>
    public event Action<AppButton>? AnotherRequested;

    public event Action<BarWindow, AppButton>? AppEntered;

    public event Action? AppLeft;

    public event Action<BarWindow, AppButton>? AppMenuRequested;

    public event Action<BarWindow>? MenuRequested;

    public event Action? HiddenIconsRequested;

    public event Action<BarWindow>? ControlsRequested;

    /// <summary>A panel of Windows is about to open, where a card may be now.</summary>
    public event Action? PanelOpening;

    /// <summary>Buttons are kept where the app stays, so nothing flickers under the pointer.</summary>
    public void Show(IReadOnlyList<BarApp> apps, Func<BarApp, AppFace> face)
    {
        AppButton[] before = [.. Apps];
        for (int i = 0; i < apps.Count; i++)
        {
            AppButton button = before.FirstOrDefault(b => b.App.Key == apps[i].Key) ?? Create();
            int at = _apps.Children.IndexOf(button);
            if (at != i)
            {
                if (at >= 0)
                {
                    _apps.Children.RemoveAt(at);
                }

                _apps.Children.Insert(i, button);
            }

            button.Show(apps[i], face(apps[i]));
        }

        _apps.Children.RemoveRange(apps.Count, _apps.Children.Count - apps.Count);
        Arrange();
    }

    public void Show(PcStatus status, bool hasHiddenIcons)
    {
        _hidden.Visibility = hasHiddenIcons ? Visibility.Visible : Visibility.Collapsed;
        _network.Text = status == PcStatus.Unknown ? "\uE713" : PcGlyphs.Network(status.Network);
        _battery.Text = PcGlyphs.Battery(status);
        _battery.Visibility = _percent.Visibility = status.Battery is null ? Visibility.Collapsed : Visibility.Visible;
        _battery.SetResourceReference(ForegroundProperty, PcGlyphs.BatteryBrush(status));
        _percent.Text = status.Battery is { } percent ? $"{percent}%" : string.Empty;
        AutomationProperties.SetName(State, $"Quick settings. {status.DescribeNetwork()}. {status.DescribeBattery()}".TrimEnd(' ', '.'));
        Arrange();
    }

    public void Place(PixelRect strip)
    {
        if (OverlayWindow.GetBounds(Handle) != strip)
        {
            OverlayWindow.Move(Handle, strip);
            OverlayWindow.Move(Handle, strip); // Undo any resize suggested while crossing DPI boundaries.
        }

        Arrange();
    }

    /// <summary>The middle of a part, in pixels of the screen.</summary>
    public double MiddleOf(FrameworkElement part) =>
        part.IsDescendantOf(this) ? Find(part) is var r ? (r.Left + (double)r.Right) / 2 : 0 : 0;

    protected override void OnClosed(EventArgs e)
    {
        _source.RemoveHook(OnMessage);
        base.OnClosed(e);
    }

    private static Border Capsule(UIElement content)
    {
        var capsule = new Border { Height = BlockHeight, CornerRadius = new CornerRadius(Corner), BorderThickness = new Thickness(1), Padding = new Thickness(3, 1, 3, 1), Child = content };
        capsule.SetResourceReference(Border.BackgroundProperty, "Island.Tile");
        capsule.SetResourceReference(Border.BorderBrushProperty, "Island.TileEdge");
        return capsule;
    }

    private AppButton Create()
    {
        var button = new AppButton();
        button.Click += (_, _) => AppClicked?.Invoke(this, button);
        button.MouseEnter += (_, _) => AppEntered?.Invoke(this, button);
        button.MouseLeave += (_, _) => AppLeft?.Invoke();
        button.MouseUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                AnotherRequested?.Invoke(button);
            }
        };
        button.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            AppMenuRequested?.Invoke(this, button);
        };
        return button;
    }

    private void OpenPanel(Action open)
    {
        PanelOpening?.Invoke();
        open();
    }

    private void ShowTime()
    {
        DateTimeOffset now = _clock.GetLocalNow();
        _time.Text = TimeText.ShortClock(now, _clock.LocalTimeZone);
        _date.Text = now.ToString("ddd d MMM", CultureInfo.CurrentCulture);
        Clock.ToolTip = now.ToString("D", CultureInfo.CurrentCulture);
        AutomationProperties.SetName(Clock, $"{_time.Text}, {Clock.ToolTip}. Notifications and calendar");
        Arrange();
    }

    private void Arrange()
    {
        if (OverlayWindow.GetBounds(Handle) is not { } strip || OverlayWindow.GetDpi(Handle) is not (> 0 and var dpi))
        {
            return;
        }

        double scale = dpi / 96.0, width = strip.Width / scale, height = strip.Height / scale;
        UpdateLayout(); // A new text deep inside reaches the size of its part only through layout.
        double right = _tools.DesiredSize.Width + BarLayout.Gap + 4;
        double app = BarLayout.AppWidth(width, right, (2 * StartWidth) + 11 + 8, _apps.Children.Count);
        foreach (AppButton button in Apps)
        {
            button.Width = app;
        }

        UpdateLayout();
        Put(_dock, BarLayout.DockStart(width, right, _dock.DesiredSize.Width), height);
        Put(_tools, width - right, height);
        UpdateLayout();
        Taken = IsLoaded || IsVisible ? [Find(_dock), Find(_tools)] : Taken;
    }

    private static void Put(FrameworkElement part, double left, double height)
    {
        Canvas.SetLeft(part, left);
        Canvas.SetTop(part, Math.Max(0, (height - part.DesiredSize.Height) / 2));
    }

    private PixelRect Find(FrameworkElement part)
    {
        PixelRect at = OverlayWindow.GetBounds(Handle)!.Value;
        double scale = OverlayWindow.GetDpi(Handle) / 96.0;
        Rect r = part.TransformToAncestor(this).TransformBounds(new Rect(part.RenderSize));
        return new PixelRect(at.Left + (int)Math.Floor(r.Left * scale), at.Top, at.Left + (int)Math.Ceiling(r.Right * scale), at.Bottom);
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        handled = message == OverlayWindow.WmMouseActivate;
        return handled ? OverlayWindow.MaNoActivate : 0;
    }
}
