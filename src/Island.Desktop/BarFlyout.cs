using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Island.Core.Geometry;
using Island.Core.Taskbar;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>
/// Opens above the bar: the windows of an app as live pictures, or a short list of actions. Windows draws the pictures.
/// A display that hides names shows neither pictures nor titles.
/// </summary>
internal sealed class BarFlyout : Window
{
    private const double PictureWidth = 208, PictureHeight = 118;

    private readonly StackPanel _windows = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _actions = new();
    private readonly List<(FrameworkElement Room, LiveThumbnail Picture)> _pictures = [];
    private readonly HwndSource _source;

    public BarFlyout()
    {
        Title = "Island taskbar windows";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = ShowActivated = Focusable = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
        FontSize = 13;
        SetResourceReference(BackgroundProperty, "Island.Surface");
        SetResourceReference(ForegroundProperty, "Island.Text");
        Content = new StackPanel { Margin = new Thickness(8), Children = { _windows, _actions } };
        Handle = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.MakePassive(Handle);
        OverlayWindow.RoundCorners(Handle);
        _source = HwndSource.FromHwnd(Handle);
        _source.AddHook(OnMessage);
    }

    public nint Handle { get; }

    public string? Key { get; private set; }

    public bool HasActions => _actions.Children.Count > 0;

    internal IEnumerable<BarButton> Buttons => _windows.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<BarButton>()).Concat(_actions.Children.OfType<BarButton>());

    internal int PictureCount => _pictures.Count;

    public event Action<long>? WindowChosen;

    public event Action<long>? CloseRequested;

    /// <summary>Returns false when there is nothing to show.</summary>
    public void Fill(BarApp? app, AppFace? face, bool details, IReadOnlyList<(string Glyph, string Text, Action Do)> actions)
    {
        Empty();
        Key = app?.Key;
        int number = 0;
        foreach (BarWindowInfo window in app?.Windows.Take(6) ?? [])
        {
            number++;
            string title = details ? AppWindows.Title(window.Window) : string.Empty;
            if (title.Length == 0)
            {
                title = app!.Windows.Count == 1 ? face!.Name : $"{face!.Name} {number}";
            }

            _windows.Children.Add(Tile(window, title, face!, details));
        }

        foreach ((string glyph, string text, Action act) in actions)
        {
            var words = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            TextBlock symbol = BarButton.Glyph(glyph, 15);
            symbol.Width = 18;
            var button = new BarButton { MinWidth = PictureWidth, Content = new StackPanel { Width = PictureWidth - 24, Orientation = Orientation.Horizontal, Children = { symbol, words } } };
            AutomationProperties.SetName(button, text);
            button.Click += (_, _) => act();
            _actions.Children.Add(button);
        }

        _actions.Margin = new Thickness(0, _windows.Children.Count > 0 && HasActions ? 6 : 0, 0, 0);
    }

    /// <summary>Above the bar, in the middle of what it belongs to, and always inside the display.</summary>
    public void Open(PixelRect work, int dpi, double middle)
    {
        var content = (FrameworkElement)Content;
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double scale = dpi / 96.0;
        int edge = (int)(8 * scale), width = (int)Math.Min(Math.Ceiling(content.DesiredSize.Width * scale), work.Width - (2 * edge));
        int height = (int)Math.Min(Math.Ceiling(content.DesiredSize.Height * scale), work.Height - (2 * edge));
        int left = (int)Math.Clamp(middle - (width / 2.0), work.Left + edge, work.Right - edge - width), top = work.Bottom - edge - height;
        var bounds = new PixelRect(left, top, left + width, top + height);
        OverlayWindow.Move(Handle, bounds);
        if (!IsVisible)
        {
            Show();
        }

        OverlayWindow.Move(Handle, bounds);
        OverlayWindow.PutOnTop(Handle);
        UpdateLayout();
        foreach ((FrameworkElement room, LiveThumbnail picture) in _pictures)
        {
            Rect r = room.TransformToAncestor(this).TransformBounds(new Rect(room.RenderSize));
            picture.Place(new PixelRect((int)(r.Left * scale), (int)(r.Top * scale), (int)(r.Right * scale), (int)(r.Bottom * scale)));
        }
    }

    public void Leave()
    {
        Empty();
        if (IsVisible)
        {
            Hide();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        Empty();
        _source.RemoveHook(OnMessage);
        base.OnClosed(e);
    }

    private void Empty()
    {
        foreach ((_, LiveThumbnail picture) in _pictures)
        {
            picture.Dispose();
        }

        _pictures.Clear();
        _windows.Children.Clear();
        _actions.Children.Clear();
        Key = null;
    }

    private Grid Tile(BarWindowInfo window, string title, AppFace face, bool details)
    {
        var icon = new AppPicture(16) { Margin = new Thickness(0, 0, 8, 0) };
        icon.Show(face.Picture);
        var words = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontSize = 12, FontWeight = FontWeights.SemiBold };
        var head = new DockPanel { Height = 28, Margin = new Thickness(0, 0, 30, 0), Children = { icon, words } };
        var body = new StackPanel { Width = PictureWidth, Margin = new Thickness(9, 3, 9, 9), Children = { head } };
        if (details)
        {
            var room = new Grid { Height = PictureHeight };
            if (!window.IsMinimized && LiveThumbnail.Show(Handle, window.Window) is { } picture)
            {
                _pictures.Add((room, picture));
            }
            else
            {
                var large = new AppPicture(48) { Opacity = 0.8 }; // Windows keeps no picture of a minimised window.
                large.Show(face.Picture);
                room.Children.Add(large);
            }

            body.Children.Add(room);
        }

        var open = new BarButton { Height = double.NaN, Content = body };
        AutomationProperties.SetName(open, title);
        open.Click += (_, _) => WindowChosen?.Invoke(window.Window);
        BarButton close = BarButton.Of("\uE711", $"Close {title}", () => CloseRequested?.Invoke(window.Window), 28);
        (close.Height, close.HorizontalAlignment, close.VerticalAlignment, close.Margin) = (26, HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 4, 5, 0));
        ((TextBlock)close.Content).FontSize = 11;
        return new Grid { Children = { open, close } };
    }

    private nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        handled = message == OverlayWindow.WmMouseActivate;
        return handled ? OverlayWindow.MaNoActivate : 0;
    }
}
