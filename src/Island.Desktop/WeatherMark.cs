using System.Windows;
using System.Windows.Media;
using Island.Core.Weather;

namespace Island.Desktop;

/// <summary>
/// The sky as a line drawing, because the icon font of Windows has a sun, a moon and one cloud. The words next to it say
/// the same.
/// </summary>
internal sealed class WeatherMark : FrameworkElement
{
    public static readonly DependencyProperty SkyProperty = DependencyProperty.Register(
        nameof(Sky), typeof(Sky), typeof(WeatherMark), new FrameworkPropertyMetadata(Sky.Cloudy, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsNightProperty = DependencyProperty.Register(
        nameof(IsNight), typeof(bool), typeof(WeatherMark), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CloudProperty = Brushes("Cloud");
    public static readonly DependencyProperty LightProperty = Brushes("Light");
    public static readonly DependencyProperty WaterProperty = Brushes("Water");

    /// <summary>Everything is drawn in a square of this size and scaled.</summary>
    private const double Side = 24, Line = 1.7;

    private static readonly Geometry Cloud = Union(
        new EllipseGeometry(new Point(9.2, 11.8), 4.4, 4.4), new EllipseGeometry(new Point(14.6, 10.6), 5.2, 5.2),
        new RectangleGeometry(new Rect(2.6, 11.2, 19, 6.8), 3.4, 3.4));

    private static readonly Geometry Moon = Frozen(Geometry.Combine(
        new EllipseGeometry(new Point(11.5, 12.5), 8, 8), new EllipseGeometry(new Point(16.2, 8.6), 7, 7), GeometryCombineMode.Exclude, null));

    private static readonly Geometry Bolt = Frozen(Geometry.Parse("M12.8,13.2 L10,17.6 L13.4,17.6 L11,21.8"));

    public WeatherMark()
    {
        SetResourceReference(CloudProperty, "Island.Text");
        SetResourceReference(LightProperty, "Island.Waiting");
        SetResourceReference(WaterProperty, "Island.Active");
    }

    public Sky Sky
    {
        get => (Sky)GetValue(SkyProperty);
        set => SetValue(SkyProperty, value);
    }

    public bool IsNight
    {
        get => (bool)GetValue(IsNightProperty);
        set => SetValue(IsNightProperty, value);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double side = Math.Min(ActualWidth, ActualHeight);
        if (side <= 0)
        {
            return;
        }

        Pen cloud = PenOf(CloudProperty), light = PenOf(LightProperty), water = PenOf(WaterProperty);
        drawing.PushTransform(new TranslateTransform((ActualWidth - side) / 2, (ActualHeight - side) / 2));
        drawing.PushTransform(new ScaleTransform(side / Side, side / Side));
        switch (Sky)
        {
            case Sky.Clear when IsNight:
                drawing.DrawGeometry(null, light, Moon);
                break;
            case Sky.Clear:
                DrawSun(drawing, light, new Point(12, 12), 4.4);
                break;
            case Sky.PartlyCloudy:
                // The cloud stands in front, with a little air around it.
                Geometry front = Moved(1.6, 2.6, 0.86), air = front.GetWidenedPathGeometry(new Pen(null, 4.2));
                drawing.PushClip(Geometry.Combine(
                    new RectangleGeometry(new Rect(-1, -1, Side + 2, Side + 2)), Union(front, air), GeometryCombineMode.Exclude, null));
                if (IsNight)
                {
                    drawing.PushTransform(new MatrixTransform(0.62, 0, 0, 0.62, 1.2, 0.4));
                    drawing.DrawGeometry(null, new Pen(light.Brush, Line / 0.62), Moon);
                    drawing.Pop();
                }
                else
                {
                    DrawSun(drawing, light, new Point(8, 8.4), 3.4);
                }

                drawing.Pop();
                drawing.DrawGeometry(null, cloud, front);
                break;
            case Sky.Cloudy:
                drawing.DrawGeometry(null, cloud, Moved(0, 0.6, 1));
                break;
            default:
                drawing.DrawGeometry(null, cloud, Moved(1.6, -2.4, 0.87));
                DrawFalling(drawing, cloud, light, water);
                break;
        }

        drawing.Pop();
        drawing.Pop();
    }

    private void DrawFalling(DrawingContext drawing, Pen cloud, Pen light, Pen water)
    {
        switch (Sky)
        {
            case Sky.Fog:
                drawing.DrawLine(cloud, new Point(5, 17.6), new Point(19, 17.6));
                drawing.DrawLine(cloud, new Point(7.5, 21.2), new Point(16.5, 21.2));
                break;
            case Sky.Thunder:
                drawing.DrawGeometry(null, light, Bolt);
                break;
            case Sky.Snow:
                foreach (Point flake in (Point[])[new(7.4, 17.6), new(12, 21), new(16.6, 17.6)])
                {
                    drawing.DrawEllipse(water.Brush, null, flake, 1.25, 1.25);
                }

                break;
            default:
                foreach (double x in (double[])[8, 12.6, 17.2])
                {
                    drawing.DrawLine(water, new Point(x, 17), new Point(x - 1.6, 21));
                }

                break;
        }
    }

    private static void DrawSun(DrawingContext drawing, Pen pen, Point centre, double radius)
    {
        drawing.DrawEllipse(null, pen, centre, radius, radius);
        for (int i = 0; i < 8; i++)
        {
            var way = new Vector(Math.Cos(i * Math.PI / 4), Math.Sin(i * Math.PI / 4));
            drawing.DrawLine(pen, centre + (way * (radius + 3)), centre + (way * (radius + 5)));
        }
    }

    private Pen PenOf(DependencyProperty brush) =>
        new((Brush?)GetValue(brush), Line) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

    private static Geometry Moved(double x, double y, double scale)
    {
        Geometry cloud = Cloud.Clone();
        cloud.Transform = new MatrixTransform(scale, 0, 0, scale, x, y + (12 * (1 - scale)));
        return Frozen(cloud);
    }

    private static Geometry Union(params Geometry[] parts) =>
        Frozen(parts.Aggregate((a, b) => Geometry.Combine(a, b, GeometryCombineMode.Union, null)));

    private static Geometry Frozen(Geometry geometry)
    {
        geometry.Freeze();
        return geometry;
    }

    private static DependencyProperty Brushes(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(WeatherMark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
}
