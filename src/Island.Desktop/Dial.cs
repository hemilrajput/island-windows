using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Island.Desktop;

/// <summary>A ring that fills with a share, around a symbol. The number itself is always written next to it.</summary>
internal sealed class Dial : FrameworkElement
{
    /// <summary>0 to 100. Not a number leaves the ring empty.</summary>
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(Dial), new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(Dial), new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(
        nameof(Brush), typeof(Brush), typeof(Dial), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(Dial), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Thickness = 3;
    private static readonly Typeface Icons = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    public Dial()
    {
        SetResourceReference(BrushProperty, "Island.Active");
        SetResourceReference(TrackProperty, "Island.Track");
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public Brush? Brush
    {
        get => (Brush?)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double side = Math.Min(ActualWidth, ActualHeight), radius = (side - Thickness) / 2;
        if (radius <= 0)
        {
            return;
        }

        var centre = new Point(ActualWidth / 2, ActualHeight / 2);
        drawing.DrawEllipse(null, new Pen(Track, Thickness), centre, radius, radius);
        double share = double.IsFinite(Value) ? Math.Clamp(Value / 100, 0, 1) : 0;
        var pen = new Pen(Brush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (share >= 0.995)
        {
            drawing.DrawEllipse(null, pen, centre, radius, radius);
        }
        else if (share > 0.005)
        {
            double angle = 2 * Math.PI * share;
            var arc = new StreamGeometry();
            using (StreamGeometryContext path = arc.Open())
            {
                path.BeginFigure(new Point(centre.X, centre.Y - radius), false, false);
                path.ArcTo(
                    new Point(centre.X + radius * Math.Sin(angle), centre.Y - radius * Math.Cos(angle)),
                    new Size(radius, radius), 0, share > 0.5, SweepDirection.Clockwise, true, false);
            }

            arc.Freeze();
            drawing.DrawGeometry(null, pen, arc);
        }

        var symbol = new FormattedText(
            Glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Icons, side * 0.42, Brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        drawing.DrawText(symbol, new Point(centre.X - symbol.Width / 2, centre.Y - symbol.Height / 2));
    }
}
