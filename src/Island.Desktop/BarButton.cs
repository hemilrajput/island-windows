using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Island.Core.Presentation;
using Island.Core.Taskbar;

namespace Island.Desktop;

/// <summary>A symbol on the bar: quiet at rest, a soft block under the pointer. Never takes the keyboard.</summary>
internal class BarButton : Button
{
    private static readonly ControlTemplate Plain = Build();

    public BarButton()
    {
        Template = Plain;
        Focusable = false;
        Height = 36;
        Background = Brushes.Transparent;
        Cursor = Cursors.Arrow;
        SetResourceReference(ForegroundProperty, "Island.Text");
    }

    /// <summary>A symbol of Windows' own font.</summary>
    public static BarButton Of(string glyph, string name, Action click, double width = 38)
    {
        var button = new BarButton { Width = width, ToolTip = name, Content = Glyph(glyph) };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    public static TextBlock Glyph(string glyph, double size = 16) => new()
    {
        Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        ShowState();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        ShowState();
    }

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        ShowState();
    }

    protected virtual void ShowState()
    {
        if (IsPressed || IsMouseOver)
        {
            SetResourceReference(BackgroundProperty, IsPressed ? "Island.FillPressed" : "Island.FillHover");
        }
        else
        {
            Background = Brushes.Transparent; // Not nothing, so the whole button can be hit.
        }
    }

    private static ControlTemplate Build()
    {
        var back = new FrameworkElementFactory(typeof(Border));
        back.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
        back.SetBinding(Border.BackgroundProperty, new Binding(nameof(Background)) { RelativeSource = RelativeSource.TemplatedParent });
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        back.AppendChild(content);
        var template = new ControlTemplate(typeof(BarButton)) { VisualTree = back };
        template.Seal();
        return template;
    }
}

/// <summary>An app on the bar. The light below it has the app's own colour and says whether it runs and is in front.</summary>
internal sealed class AppButton : BarButton
{
    private readonly AppPicture _picture = new(24);
    private readonly TranslateTransform _lift = new();
    private readonly AppLight _light = new();
    private Color _colour = Colors.Gray;

    public AppButton()
    {
        _picture.RenderTransform = _lift;
        _picture.Margin = new Thickness(0, 0, 0, 3);
        Content = new Grid { Width = 30, Height = 36, Children = { _light, _picture } };
    }

    public BarApp App { get; private set; } = new(string.Empty, null, null, []);

    internal Color Colour => _colour;

    internal AppPicture Picture => _picture;

    public void Show(BarApp app, AppFace face)
    {
        App = app;
        _picture.Show(face.Picture);
        _colour = face.Colour;
        _light.Show(app.Windows.Count, app.IsActive, _colour);
        string state = app.Windows.Count switch { 0 => "pinned", 1 => "running", int n => $"{n} windows" };
        AutomationProperties.SetName(this, $"{face.Name}, {state}{(app.IsActive ? ", active" : string.Empty)}");
        ShowState();
    }

    protected override void ShowState()
    {
        double share = IsPressed ? 0.30 : IsMouseOver ? 0.24 : App.IsActive ? 0.16 : 0;
        Background = share == 0 ? Brushes.Transparent : Theme.Frozen(Color.FromArgb((byte)(share * 255), _colour.R, _colour.G, _colour.B));
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
        double lift = IsMouseOver && !IsPressed && !SystemParameters.HighContrast ? -Math.Round(2 * scale) / scale : 0; // Whole pixels, or it would blur.
        if (this.MayMove())
        {
            _lift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(lift, TimeSpan.FromMilliseconds(260)) { EasingFunction = new SpringEase() });
        }
        else
        {
            _lift.BeginAnimation(TranslateTransform.YProperty, null);
            _lift.Y = lift;
        }
    }

    /// <summary>Nothing for a pinned app, a dot for each window up to three, a line for the one in front.</summary>
    private sealed class AppLight : FrameworkElement
    {
        private static readonly DependencyProperty LengthProperty = DependencyProperty.Register(
            "Length", typeof(double), typeof(AppLight), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        private int _windows;
        private bool _active;
        private Brush _brush = Brushes.Gray;
        private Brush? _glow;

        public void Show(int windows, bool active, Color colour)
        {
            (_windows, _brush) = (windows, Theme.Frozen(colour));
            if (_active != active)
            {
                _active = active;
                double length = active ? 16 : 4;
                BeginAnimation(LengthProperty, this.MayMove() ? new DoubleAnimation(length, TimeSpan.FromMilliseconds(300)) { EasingFunction = new SpringEase() } : null);
                SetValue(LengthProperty, length);
            }

            _glow = null;
            if (active && !SystemParameters.HighContrast)
            {
                _glow = new RadialGradientBrush(Color.FromArgb(120, colour.R, colour.G, colour.B), Color.FromArgb(0, colour.R, colour.G, colour.B)) { RadiusX = 0.6, RadiusY = 0.9 };
                _glow.Freeze();
            }

            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            double middle = ActualWidth / 2, y = ActualHeight - 4;
            if (_glow is not null)
            {
                drawing.DrawEllipse(_glow, null, new Point(middle, y - 1), 15, 6);
            }

            if (_active)
            {
                double length = Math.Max(4, (double)GetValue(LengthProperty));
                drawing.DrawRoundedRectangle(_brush, null, new Rect(middle - (length / 2), y - 1.5, length, 3), 1.5, 1.5);
                return;
            }

            int dots = Math.Min(_windows, 3);
            for (int i = 0; i < dots; i++)
            {
                drawing.DrawEllipse(_brush, null, new Point(middle + ((i - ((dots - 1) / 2.0)) * 6), y), 2, 2);
            }
        }
    }
}

/// <summary>How an app looks on the bar. Shared by every display.</summary>
internal sealed record AppFace(string Name, ImageSource? Picture, Color Colour)
{
    /// <summary>Enough for the largest place at 200%, and little to keep.</summary>
    public const int Side = 96;

    /// <summary>For an app that has no picture, so its place is never empty.</summary>
    public static ImageSource Unknown { get; } = DrawUnknown();

    private static DrawingImage DrawUnknown()
    {
        var drawing = new DrawingGroup();
        Brush brush = Theme.Frozen(Color.FromRgb(0x8A, 0x92, 0x9B));
        drawing.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 24, 24))));
        drawing.Children.Add(new GeometryDrawing(null, new Pen(brush, 1.8), new RectangleGeometry(new Rect(3, 4, 18, 16), 3, 3)));
        drawing.Children.Add(new GeometryDrawing(brush, null, new RectangleGeometry(new Rect(3, 4, 18, 4.5), 2, 2)));
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }

    /// <summary>A dark symbol would leave no light, so then it is a plain one.</summary>
    public static Color ColourOf(byte[] pixels, int width, int height)
    {
        IReadOnlyList<Rgb> colours = LogoColours.Of(pixels, width, height, width * 4, new Rgb(0x14, 0x15, 0x17));
        return colours.Count > 0 ? Color.FromRgb(colours[0].R, colours[0].G, colours[0].B) : Color.FromRgb(0xC6, 0xCB, 0xD0);
    }
}
