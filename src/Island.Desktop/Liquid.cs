using System.Windows;
using System.Windows.Media;

namespace Island.Desktop;

/// <summary>
/// A level like water in a glass. It swings when the level changes or the pointer comes in, settles within two seconds
/// and then costs nothing. The number stands on top of it, so assistive technology skips this.
/// </summary>
internal sealed class Liquid : FrameworkElement
{
    /// <summary>0 to 100. Not a number means empty.</summary>
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(Liquid), new FrameworkPropertyMetadata(double.NaN, (d, _) => ((Liquid)d).Stir(4)));

    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(
        nameof(Brush), typeof(Brush), typeof(Liquid), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(
        nameof(Radius), typeof(double), typeof(Liquid), new FrameworkPropertyMetadata(13.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Calm = 1.4, Fade = 0.55, Follow = 5; // The wave at rest in DIPs, and how fast things happen per second.

    private double _shown, _speed, _energy, _lift, _phase = 0.6;
    private FrameworkElement? _rider;
    private TimeSpan? _last;
    private bool _moves;

    public Liquid()
    {
        IsHitTestVisible = false;
        SetResourceReference(BrushProperty, "Island.Active");
        IsVisibleChanged += (_, _) =>
        {
            Halt();
            (_shown, _speed) = (0, 0); // It fills again the next time.
            Stir(4);
        };
        Unloaded += (_, _) => Halt();
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public Brush? Brush
    {
        get => (Brush?)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    public double Radius
    {
        get => (double)GetValue(RadiusProperty);
        set => SetValue(RadiusProperty, value);
    }

    /// <summary>
    /// Stands at the bottom. It floats on a low level, so the surface never runs through its text. Give it a bottom margin.
    /// </summary>
    public FrameworkElement? Rider
    {
        get => _rider;
        set
        {
            _rider = value;
            if (value is not null)
            {
                value.RenderTransform = new TranslateTransform();
                value.SizeChanged += (_, _) => Settle();
            }
        }
    }

    internal bool IsMoving => _moves;

    /// <summary>The share of the height that is drawn as full.</summary>
    internal double Shown => _shown;

    private double Target => double.IsFinite(Value) ? Math.Clamp(Value / 100, 0, 1) : 0;

    /// <summary>Makes a wave this high.</summary>
    public void Stir(double height)
    {
        if (!IsVisible || !this.MayMove())
        {
            Halt();
            Rest();
            InvalidateVisual();
            return;
        }

        _energy = Math.Max(_energy, height);
        if (!_moves)
        {
            _moves = true;
            _last = null;
            CompositionTarget.Rendering += OnFrame;
        }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0 || (_shown <= 0.001 && Target <= 0))
        {
            return;
        }

        double level = Surface(_shown);
        drawing.PushClip(new RectangleGeometry(new Rect(0, 0, width, height), Radius, Radius));
        if (Brush is SolidColorBrush { Color: var colour } && !SystemParameters.HighContrast)
        {
            var deep = new LinearGradientBrush(Color.FromArgb(0x5C, colour.R, colour.G, colour.B), Color.FromArgb(0x24, colour.R, colour.G, colour.B), 90);
            deep.Freeze();
            var behind = new SolidColorBrush(Color.FromArgb(0x2B, colour.R, colour.G, colour.B));
            behind.Freeze();
            drawing.DrawGeometry(behind, null, Wave(level - 1.5, 2.1, 0.8, closed: true));
            drawing.DrawGeometry(deep, null, Wave(level, 0, 1, closed: true));
        }

        drawing.DrawGeometry(null, new Pen(Brush, 1.5), Wave(level, 0, 1, closed: false));
        drawing.Pop();

        Geometry Wave(double at, double shift, double strength, bool closed)
        {
            double swing = (Calm + _energy) * strength, step = 3;
            var shape = new StreamGeometry();
            using (StreamGeometryContext path = shape.Open())
            {
                path.BeginFigure(closed ? new Point(0, height) : Along(0), closed, closed);
                for (double x = 0; x < width + step; x += step)
                {
                    path.LineTo(Along(x), !closed, true);
                }

                if (closed)
                {
                    path.LineTo(new Point(width + step, height), false, false);
                }
            }

            shape.Freeze();
            return shape;

            Point Along(double x) => new(x, at - (swing * Math.Sin(_phase + shift + (x / Math.Max(width, 1) * 5))));
        }
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        TimeSpan now = ((RenderingEventArgs)e).RenderingTime;
        if (_last == now)
        {
            return; // Windows may ask twice for one frame.
        }

        double passed = Math.Min((now - (_last ?? now)).TotalSeconds, 0.05);
        _last = now;
        _phase += passed * 5.5;
        _energy *= Math.Exp(-passed / Fade);
        _speed += ((Target - _shown) * Follow * Follow * passed) - (_speed * 2 * 0.75 * Follow * passed); // A soft spring.
        _shown = Math.Clamp(_shown + (_speed * passed), 0, 1);
        _lift += (Lift() - _lift) * (1 - Math.Exp(-passed * 9));
        if (_energy < 0.15 && Math.Abs(Target - _shown) < 0.002 && Math.Abs(_speed) < 0.01 && Math.Abs(Lift() - _lift) < 0.3)
        {
            Rest();
            Halt();
        }

        Carry();

        InvalidateVisual();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        Settle();
    }

    /// <summary>Distance of the surface from the top. Almost nothing is still a puddle, and almost everything leaves room for the wave.</summary>
    private double Surface(double share) => ActualHeight - Math.Clamp(share * ActualHeight, 5, Math.Max(5, ActualHeight - 5));

    /// <summary>How far the text rises. Zero where it is under water, or where there is no room above.</summary>
    private double Lift()
    {
        if (_rider is not { ActualHeight: > 0 } text || ActualHeight <= 0 || !double.IsFinite(Value))
        {
            return 0;
        }

        const double Air = 2;
        double goal = Surface(Target), bottom = ActualHeight - text.Margin.Bottom;
        bool floats = goal - Air < bottom && goal < ActualHeight && goal > bottom - text.ActualHeight && goal - Air - text.ActualHeight >= ActualHeight * 0.3;
        return floats ? Math.Min(0, Surface(_shown) - Air - bottom) : 0;
    }

    private void Rest()
    {
        (_shown, _speed, _energy) = (Target, 0, 0);
        _lift = Lift();
        Carry();
    }

    private void Settle()
    {
        if (!_moves)
        {
            _lift = Lift();
            Carry();
        }
    }

    private void Carry()
    {
        if (_rider?.RenderTransform is TranslateTransform place)
        {
            place.Y = _lift;
        }
    }

    private void Halt()
    {
        if (_moves)
        {
            _moves = false;
            CompositionTarget.Rendering -= OnFrame;
        }
    }
}
