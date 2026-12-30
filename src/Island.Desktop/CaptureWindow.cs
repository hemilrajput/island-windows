using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Island.Core.Capture;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Presentation;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>Covers one display with a still picture of it, to mark an area or pick a colour by pointer or keys.</summary>
internal sealed class CaptureWindow : Window
{
    private const int ZoomPixels = 11, ZoomSize = 110;

    private readonly CaptureKind _kind;
    private readonly ScreenPicture _picture;
    private readonly PixelRect _bounds;
    private readonly Grid _root = new();
    private readonly Canvas _marks = new();
    private readonly System.Windows.Shapes.Path _shade = new() { Fill = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0)) };
    private readonly Rectangle _outer = new() { Stroke = Brushes.Black, StrokeThickness = 1 };
    private readonly Rectangle _inner = new() { Stroke = Brushes.White, StrokeThickness = 1 };
    private readonly Border _label = new() { CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 8, 14, 8), BorderThickness = new Thickness(1) };
    private readonly TextBlock _text = new() { FontSize = 13 };
    private readonly Rectangle _swatch = new() { Width = 16, Height = 16, RadiusX = 4, RadiusY = 4, Margin = new Thickness(0, 0, 8, 0) };
    private readonly ImageBrush _zoom;
    private readonly Border _lens;

    public CaptureWindow(CaptureKind kind, Surface surface, ScreenPicture picture)
    {
        (_kind, SurfaceId, _bounds, _picture) = (kind, surface.Id, surface.Bounds, picture);
        Pick = new ScreenPick(picture.Width, picture.Height);
        BitmapSource image = ToImage(picture);
        _zoom = new ImageBrush(image) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(_zoom, BitmapScalingMode.NearestNeighbor);
        double cell = (double)ZoomSize / ZoomPixels;
        _lens = new Border
        {
            Width = ZoomSize, Height = ZoomSize, CornerRadius = new CornerRadius(12), Background = _zoom,
            BorderBrush = Brushes.White, BorderThickness = new Thickness(2),
            Child = new Border // Dark around light, so it shows on any colour.
            {
                Width = cell + 2, Height = cell + 2, BorderBrush = Brushes.Black, BorderThickness = new Thickness(1),
                Child = new Border { BorderBrush = Brushes.White, BorderThickness = new Thickness(1) },
            },
        };

        Title = kind == CaptureKind.Picture ? "Take a screenshot" : "Pick a colour";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        Cursor = Cursors.Cross;
        Focusable = true;
        FocusVisualStyle = null;
        AutomationProperties.SetHelpText(this, Hint);

        var still = new Image { Source = image, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(still, BitmapScalingMode.NearestNeighbor);
        _text.SetResourceReference(TextBlock.ForegroundProperty, "Island.Text");
        _label.SetResourceReference(Border.BackgroundProperty, "Island.Surface");
        _label.SetResourceReference(Border.BorderBrushProperty, "Island.Border");
        AutomationProperties.SetLiveSetting(_text, AutomationLiveSetting.Polite);
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(_swatch);
        line.Children.Add(_text);
        _label.Child = line;
        _swatch.Visibility = _lens.Visibility = kind == CaptureKind.Color ? Visibility.Visible : Visibility.Collapsed;
        _shade.Visibility = kind == CaptureKind.Picture ? Visibility.Visible : Visibility.Collapsed;
        foreach (UIElement mark in new UIElement[] { _shade, _outer, _inner, _lens, _label })
        {
            _marks.Children.Add(mark);
        }

        _root.Children.Add(still);
        _root.Children.Add(_marks);
        _root.SizeChanged += (_, _) => Draw();
        Content = _root;
    }

    /// <summary>The user chose an area or a point on this display.</summary>
    public event Action<CaptureWindow>? Chosen;

    public event Action? Cancelled;

    public SurfaceId SurfaceId { get; }

    public ScreenPick Pick { get; }

    public ScreenPicture Picture => _picture;

    internal string Label => _text.Text;

    private string Hint => _kind == CaptureKind.Picture
        ? "Drag to choose an area. Click for the whole screen. Esc cancels."
        : "Click to copy a colour. Esc cancels.";

    public void Open(bool takeFocus)
    {
        ShowActivated = takeFocus;
        nint handle = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.Move(handle, _bounds);
        OverlayWindow.Move(handle, _bounds); // The first move can change the DPI, which resizes the window.
        Show();
        if (OverlayWindow.GetBounds(handle) != _bounds)
        {
            OverlayWindow.Move(handle, _bounds);
        }

        Draw();
    }

    /// <summary>Keys go to the display the pointer is on.</summary>
    public void TakeKeys()
    {
        _ = Activate();
        _ = Focus();
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (ShowActivated && !IsActive)
        {
            TakeKeys();
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        PointTo(e.GetPosition(_root));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        PointTo(e.GetPosition(_root));
        Press();
        _ = CaptureMouse(); // A drag that leaves the display still ends here.
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        ReleaseMouseCapture();
        PointTo(e.GetPosition(_root));
        Release();
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonUp(e);
        Cancelled?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        e.Handled = OnKey(e.Key, (e.KeyboardDevice.Modifiers & ModifierKeys.Shift) != 0);
    }

    internal void PointTo(Point point)
    {
        if (_root.ActualWidth > 0 && _root.ActualHeight > 0)
        {
            Pick.MoveTo((int)Math.Floor(point.X / _root.ActualWidth * _picture.Width), (int)Math.Floor(point.Y / _root.ActualHeight * _picture.Height));
            Draw();
        }
    }

    internal void Press() => Pick.Start();

    internal void Release()
    {
        if (Pick.IsMarking) // Esc may have dropped the area while the button was down.
        {
            Chosen?.Invoke(this);
        }
    }

    internal bool OnKey(Key key, bool far = false)
    {
        int step = far ? 20 : 1;
        switch (key)
        {
            case Key.Left: Pick.MoveBy(-step, 0); break;
            case Key.Right: Pick.MoveBy(step, 0); break;
            case Key.Up: Pick.MoveBy(0, -step); break;
            case Key.Down: Pick.MoveBy(0, step); break;
            case Key.Enter or Key.Space:
                if (_kind == CaptureKind.Color || Pick.IsMarking)
                {
                    Chosen?.Invoke(this);
                    return true;
                }

                Pick.Start();
                break;
            case Key.Escape:
                if (!Pick.Undo())
                {
                    Cancelled?.Invoke();
                    return true;
                }

                break;
            default:
                return false;
        }

        Draw();
        IslandWindow.Announce(_text);
        return true;
    }

    private void Draw()
    {
        if (_root.ActualWidth <= 0 || _root.ActualHeight <= 0)
        {
            return;
        }

        double x = _root.ActualWidth / _picture.Width, y = _root.ActualHeight / _picture.Height;
        var whole = new Rect(0, 0, _root.ActualWidth, _root.ActualHeight);
        PixelRect? marked = _kind == CaptureKind.Picture ? Pick.Marked : null;
        Rect area = marked is { } m ? new Rect(m.Left * x, m.Top * y, m.Width * x, m.Height * y) : whole;
        _shade.Data = marked is null ? null : new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(whole), new RectangleGeometry(area));
        _outer.Visibility = _inner.Visibility = marked is null ? Visibility.Collapsed : Visibility.Visible;
        Put(_outer, new Rect(area.X - 1, area.Y - 1, area.Width + 2, area.Height + 2));
        Put(_inner, area);

        if (_kind == CaptureKind.Color)
        {
            Rgb color = _picture[Pick.X, Pick.Y];
            _swatch.Fill = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
            _text.Text = $"{ColorText.Hex(color)}  ·  {ColorText.Rgb(color)}";
            _zoom.Viewbox = new Rect(Pick.X - ZoomPixels / 2, Pick.Y - ZoomPixels / 2, ZoomPixels, ZoomPixels);
        }
        else
        {
            _text.Text = marked is { } size ? $"{size.Width} × {size.Height}" : Hint;
        }

        _label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Size label = _label.DesiredSize;
        if (_kind == CaptureKind.Color)
        {
            // Beside the pointer, on whichever side has room.
            double px = (Pick.X + 0.5) * x, py = (Pick.Y + 0.5) * y, block = ZoomSize + 8 + label.Height;
            double left = px + 20 + Math.Max(ZoomSize, label.Width) <= _root.ActualWidth ? px + 20 : px - 20 - Math.Max(ZoomSize, label.Width);
            double top = py + 20 + block <= _root.ActualHeight ? py + 20 : py - 20 - block;
            Place(_lens, left, top);
            Place(_label, left, top + ZoomSize + 8);
        }
        else if (marked is null)
        {
            Place(_label, (_root.ActualWidth - label.Width) / 2, Math.Min(48, Math.Max(0, _root.ActualHeight - label.Height)));
        }
        else
        {
            double below = area.Bottom + 8;
            Place(
                _label, Math.Clamp(area.X, 0, Math.Max(0, _root.ActualWidth - label.Width)),
                below + label.Height <= _root.ActualHeight ? below : Math.Max(0, area.Bottom - label.Height - 8));
        }
    }

    private static void Put(Rectangle shape, Rect area)
    {
        Place(shape, area.X, area.Y);
        (shape.Width, shape.Height) = (area.Width, area.Height);
    }

    private static void Place(UIElement element, double left, double top)
    {
        Canvas.SetLeft(element, left);
        Canvas.SetTop(element, top);
    }

    internal static BitmapSource ToImage(ScreenPicture picture)
    {
        var image = BitmapSource.Create(
            picture.Width, picture.Height, 96, 96, PixelFormats.Bgr32, null, picture.Pixels.ToArray(), picture.Width * 4);
        image.Freeze();
        return image;
    }
}
