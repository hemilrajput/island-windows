using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Island.Core.Presentation;

namespace Island.Desktop;

/// <summary>
/// Announces the notification of an app in the app's own colours: rings spread from its picture as from a drop, and the
/// ring around the picture runs down with the time the banner has left. Decoration only, the words say the rest.
/// </summary>
internal sealed class Herald : FrameworkElement
{
    private static readonly DependencyProperty AgeProperty = DependencyProperty.Register(
        "Age", typeof(double), typeof(Herald), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Ring = 22, Reach = 330, Spread = 1.9, Apart = 0.22, Typing = 1.5; // DIPs, and seconds.

    private FrameworkElement? _around;
    private IReadOnlyList<Color> _colours = [];
    private double _length;

    public Herald()
    {
        IsHitTestVisible = false;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Those of the shape it lies in.</summary>
    public CornerRadius Corners { get; set; }

    /// <summary>Of the ring and the bubble, for a low banner.</summary>
    public double Scale { get; set; } = 1;

    internal IReadOnlyList<Color> Colours => _colours;

    internal bool IsMoving => HasAnimatedProperties;

    /// <param name="around">The app's picture, or what stands for it.</param>
    /// <param name="surface">What the banner is drawn on.</param>
    public void Show(FrameworkElement around, ImageSource? logo, Color surface, Color otherwise, TimeSpan length)
    {
        (_around, _length) = (around, length.TotalSeconds);
        _colours = logo is BitmapSource picture ? ColoursOf(picture, new Rgb(surface.R, surface.G, surface.B)) : [];
        if (_colours.Count == 0)
        {
            _colours = [otherwise];
        }

        Visibility = Visibility.Visible;
        BeginAnimation(AgeProperty, this.MayMove() ? new DoubleAnimation(0, _length, length) : null);
        InvalidateVisual();
    }

    public void Hide()
    {
        BeginAnimation(AgeProperty, null);
        Visibility = Visibility.Collapsed;
        _around = null;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (_around is null || SystemParameters.HighContrast || ActualWidth <= 0 || !_around.IsDescendantOf((Visual)Parent))
        {
            return;
        }

        double age = (double)GetValue(AgeProperty);
        bool moves = IsMoving;
        Point middle = _around.TranslatePoint(new Point(_around.ActualWidth / 2, _around.ActualHeight / 2), this);
        drawing.PushClip(Outline());
        double strength = moves ? Math.Min(1, age / 0.35) : 1;
        Color first = _colours[0];
        var glow = new RadialGradientBrush([new GradientStop(Fade(first, 0.34 * strength), 0), new GradientStop(Fade(first, 0.1 * strength), 0.5), new GradientStop(Fade(first, 0), 1)])
        {
            MappingMode = BrushMappingMode.Absolute, Center = middle, GradientOrigin = middle, RadiusX = 190, RadiusY = 95,
        };
        drawing.DrawRectangle(glow, null, new Rect(RenderSize));
        for (int i = 0; moves && i < 4; i++)
        {
            double share = (age - 0.1 - (i * Apart)) / Spread;
            if (share is > 0 and < 1)
            {
                double gone = 1 - Math.Pow(1 - share, 2.2); // Fast at first.
                double radius = (Ring * Scale) + (gone * (Reach - (Ring * Scale)));
                drawing.DrawEllipse(null, new Pen(new SolidColorBrush(Fade(_colours[i % _colours.Count], 0.75 * Math.Pow(1 - share, 1.6))), 1.8), middle, radius, radius);
            }
        }

        drawing.Pop();
        double left = moves ? Math.Clamp(1 - (age / _length), 0, 1) : 1, part = 360.0 / _colours.Count;
        drawing.PushTransform(new ScaleTransform(Scale, Scale, middle.X, middle.Y));
        for (int i = 0; i < _colours.Count; i++)
        {
            Arc(i * part, Math.Min((i + 1) * part, 360 * left), _colours[i]);
        }

        Bubble();
        drawing.Pop();

        void Arc(double from, double to, Color colour)
        {
            double gap = _colours.Count > 1 ? 7 : 0;
            (from, to) = (from + gap, to - gap);
            if (to - from < 1)
            {
                return;
            }

            var pen = new Pen(new SolidColorBrush(colour), 2.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (to - from >= 359.5)
            {
                drawing.DrawEllipse(null, pen, middle, Ring, Ring);
                return;
            }

            var shape = new StreamGeometry();
            using (StreamGeometryContext path = shape.Open())
            {
                path.BeginFigure(On(from), false, false);
                path.ArcTo(On(to), new Size(Ring, Ring), 0, to - from > 180, SweepDirection.Clockwise, true, false);
            }

            drawing.DrawGeometry(null, pen, shape);

            Point On(double angle) => new(middle.X + (Ring * Math.Sin(angle * Math.PI / 180)), middle.Y - (Ring * Math.Cos(angle * Math.PI / 180)));
        }

        // Someone writes for a moment, and then it is there.
        void Bubble()
        {
            double grown = moves ? Math.Clamp((age - 0.25) / 0.3, 0, 1) : 1;
            grown = 1 - Math.Pow(1 - grown, 3);
            if (grown <= 0)
            {
                return;
            }

            var at = new Point(middle.X + 16, middle.Y + 15);
            drawing.PushTransform(new ScaleTransform(grown, grown, at.X - 6, at.Y + 6));
            Color fill = _colours[^1];
            var brush = new SolidColorBrush(fill);
            var box = new Rect(at.X - 11, at.Y - 7.5, 22, 15);
            var tail = new StreamGeometry();
            using (StreamGeometryContext path = tail.Open())
            {
                path.BeginFigure(new Point(box.Left, box.Bottom - 7), true, true);
                path.LineTo(new Point(box.Left - 1, box.Bottom + 2), true, true);
                path.LineTo(new Point(box.Left + 8, box.Bottom), true, true);
            }

            Geometry shape = Geometry.Combine(new RectangleGeometry(box, 7.5, 7.5), tail, GeometryCombineMode.Union, null);
            drawing.DrawGeometry(brush, new Pen(TryFindResource("Island.Surface") as Brush ?? Brushes.Black, 2), shape);
            drawing.DrawGeometry(brush, null, shape);
            bool light = new Rgb(fill.R, fill.G, fill.B).Luminance > 0.18;
            for (int i = 0; i < 3; i++)
            {
                double jump = moves && age < Typing ? Math.Max(0, Math.Sin((age * 9) - (i * 0.9))) * 2.4 : 0;
                drawing.DrawEllipse(light ? Brushes.Black : Brushes.White, null, new Point(at.X - 5 + (i * 5), at.Y + 0.8 - jump), 1.5, 1.5);
            }

            drawing.Pop();
        }
    }

    private StreamGeometry Outline()
    {
        double right = ActualWidth, bottom = ActualHeight;
        var shape = new StreamGeometry();
        using StreamGeometryContext path = shape.Open();
        path.BeginFigure(new Point(Corners.TopLeft, 0), true, true);
        path.LineTo(new Point(right - Corners.TopRight, 0), true, false);
        Turn(new Point(right, Corners.TopRight), Corners.TopRight);
        path.LineTo(new Point(right, bottom - Corners.BottomRight), true, false);
        Turn(new Point(right - Corners.BottomRight, bottom), Corners.BottomRight);
        path.LineTo(new Point(Corners.BottomLeft, bottom), true, false);
        Turn(new Point(0, bottom - Corners.BottomLeft), Corners.BottomLeft);
        path.LineTo(new Point(0, Corners.TopLeft), true, false);
        Turn(new Point(Corners.TopLeft, 0), Corners.TopLeft);
        return shape;

        void Turn(Point to, double radius) => path.ArcTo(to, new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
    }

    private static Color Fade(Color colour, double share) => Color.FromArgb((byte)(Math.Clamp(share, 0, 1) * 255), colour.R, colour.G, colour.B);

    private static Color[] ColoursOf(BitmapSource picture, Rgb surface)
    {
        BitmapSource plain = picture.Format == PixelFormats.Bgra32 ? picture : new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        int stride = plain.PixelWidth * 4;
        var pixels = new byte[stride * plain.PixelHeight];
        plain.CopyPixels(pixels, stride, 0);
        return [.. LogoColours.Of(pixels, plain.PixelWidth, plain.PixelHeight, stride, surface).Select(c => Color.FromRgb(c.R, c.G, c.B))];
    }
}
