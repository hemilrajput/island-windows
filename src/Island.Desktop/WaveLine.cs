using System.Windows;
using System.Windows.Media;

namespace Island.Desktop;

/// <summary>
/// The part of a song that was played: a wave while it plays and a straight line while it rests. It gets longer with the
/// song and does not move otherwise, so it costs nothing between two seconds.
/// </summary>
internal sealed class WaveLine : FrameworkElement
{
    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(
        nameof(Brush), typeof(Brush), typeof(WaveLine), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Set on the slider, because the line is inside its template.</summary>
    public static readonly DependencyProperty IsWavyProperty = DependencyProperty.RegisterAttached(
        "IsWavy", typeof(bool), typeof(WaveLine),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    private const double Thickness = 3, Length = 18, Swing = 3, Settle = 9; // It is straight again where the knob sits.

    public static bool GetIsWavy(DependencyObject of) => (bool)of.GetValue(IsWavyProperty);

    public static void SetIsWavy(DependencyObject of, bool wavy) => of.SetValue(IsWavyProperty, wavy);

    public Brush? Brush
    {
        get => (Brush?)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double from = Thickness / 2, to = ActualWidth, middle = ActualHeight / 2;
        if (to <= from)
        {
            return;
        }

        var line = new StreamGeometry();
        using (StreamGeometryContext path = line.Open())
        {
            path.BeginFigure(new Point(from, middle), false, false);
            for (double x = from + 1; GetIsWavy(this) && x < to; x++)
            {
                double calm = Math.Min(1, Math.Min(x - from, to - x) / Settle);
                path.LineTo(new Point(x, middle - (Swing * calm * Math.Sin((x - from) * 2 * Math.PI / Length))), true, true);
            }

            path.LineTo(new Point(to, middle), true, true);
        }

        line.Freeze();
        drawing.DrawGeometry(null, new Pen(Brush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, line);
    }
}
