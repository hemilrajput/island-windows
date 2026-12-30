using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Island.Core.Presentation;

namespace Island.Desktop;

/// <summary>
/// A clock face that shows the day: what ran and waited in the last hours, and what comes in the next ones. Pulling
/// around the ring sets the timer, a full turn being an hour. The words in the middle belong to its owner.
/// </summary>
internal sealed class DayDial : FrameworkElement
{
    /// <summary>From 0 to 1 while the ring unrolls from the hand.</summary>
    private static readonly DependencyProperty RevealProperty = DependencyProperty.Register(
        "Reveal", typeof(double), typeof(DayDial), new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty AccentProperty = Colour("Accent"), TrackProperty = Colour("Track"), TileProperty = Colour("Tile"),
        TextProperty = Colour("Text"), QuietProperty = Colour("Quiet"), WaitingProperty = Colour("Waiting"), FailureProperty = Colour("Failure"),
        EventProperty = Colour("Event"), GoodProperty = Colour("Good");

    private const double Thick = 8, Room = 5, Touch = 13; // DIPs. The band that takes the pointer is wider than the ring.

    private readonly Loop _pulse;
    private IReadOnlyList<DayArc> _arcs = [];
    private double _hand;
    private double? _timer; // Minutes left.
    private bool _alive;
    private DayMark? _pointed;
    private Point? _pressed;
    private int? _pull;

    public DayDial()
    {
        foreach ((DependencyProperty property, string key) in new[]
        {
            (AccentProperty, "Active"), (TrackProperty, "Track"), (TileProperty, "Tile"), (TextProperty, "Text"), (QuietProperty, "Secondary"),
            (WaitingProperty, "Waiting"), (FailureProperty, "Failure"), (EventProperty, "FlowEnd"), (GoodProperty, "Good"),
        })
        {
            SetResourceReference(property, $"Island.{key}");
        }

        _pulse = new Loop(this);
        Cursor = Cursors.Hand;
        IsVisibleChanged += (_, _) =>
        {
            BeginAnimation(RevealProperty, IsVisible && this.MayMove()
                ? new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(900)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } } : null);
            Release();
        };
    }

    /// <summary>The pointer is on something, or on nothing any more.</summary>
    public event Action<DayMark?>? Pointed;

    /// <summary>The minutes while someone pulls. Null when they let go or gave up.</summary>
    public event Action<int?>? Pulling;

    /// <summary>Someone let go at this many minutes.</summary>
    public event Action<int>? Pulled;

    public event Action? Clicked;

    /// <summary>A timer can be set here.</summary>
    public bool CanPull { get; set; }

    internal IReadOnlyList<DayArc> Arcs => _arcs;

    internal bool IsPulsing => _pulse.IsRunning;

    private double Outer => Math.Max(0, (Math.Min(ActualWidth, ActualHeight) / 2) - Room);

    private Point Centre => new(ActualWidth / 2, ActualHeight / 2);

    /// <summary>A pulse at the hand says that something runs right now.</summary>
    public void Show(IReadOnlyList<DayArc> arcs, double hand, double? minutesLeft, bool alive)
    {
        if (_arcs.SequenceEqual(arcs) && (_hand, _timer, _alive) == (hand, minutesLeft, alive))
        {
            return;
        }

        (_arcs, _hand, _timer, _alive) = (arcs, hand, minutesLeft, alive);
        InvalidateVisual();
    }

    protected override HitTestResult? HitTestCore(PointHitTestParameters hit)
    {
        double away = (hit.HitPoint - Centre).Length;
        return away >= Outer - Thick - Touch && away <= Outer + Room ? new PointHitTestResult(this, hit.HitPoint) : null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Point at = e.GetPosition(this);
        if (_pressed is { } start)
        {
            Pull(start, at);
        }
        else
        {
            Point(at);
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (_pressed is null)
        {
            Point(null);
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _pressed = e.GetPosition(this);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        bool pressed = _pressed is not null;
        int? minutes = _pull;
        Release();
        e.Handled = true;
        if (minutes > 0)
        {
            Pulled?.Invoke(minutes.Value);
        }
        else if (pressed && minutes is null)
        {
            Clicked?.Invoke();
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e) => Release();

    /// <summary>What a pull from one point to another does. Moving back to the top, or into the middle, gives up.</summary>
    internal void Pull(Point start, Point at)
    {
        if (!CanPull || (_pull is null && (at - start).Length < 5))
        {
            return;
        }

        Vector from = at - Centre;
        int minutes = DayRing.Pull(_pull, DayRing.AngleOf(from.X, from.Y));
        minutes = from.Length < Outer * 0.4 ? 0 : minutes;
        if (_pull != minutes)
        {
            _pull = minutes;
            Pulling?.Invoke(minutes);
            InvalidateVisual();
        }
    }

    internal void Point(Point? at)
    {
        DayMark? mark = at is { } point ? DayRing.At(_arcs, DayRing.AngleOf(point.X - Centre.X, point.Y - Centre.Y)) : null;
        if (mark != _pointed)
        {
            _pointed = mark;
            Pointed?.Invoke(mark);
            InvalidateVisual();
        }
    }

    private void Release()
    {
        _pressed = null;
        if (IsMouseCaptured)
        {
            ReleaseMouseCapture();
        }

        if (_pull is not null)
        {
            _pull = null;
            Pulling?.Invoke(null);
            InvalidateVisual();
        }

        if (!IsVisible)
        {
            Point(null);
        }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        _pulse.Stop();
        double radius = Outer - (Thick / 2);
        if (radius <= Thick * 2)
        {
            return;
        }

        drawing.DrawEllipse(null, new Pen(Of(TrackProperty), Thick), Centre, radius, radius);
        if (Of(TrackProperty) is SolidColorBrush { Color: var track } && Of(TileProperty) is SolidColorBrush { Color: var tile } && track == tile)
        {
            drawing.DrawEllipse(null, new Pen(Of(QuietProperty), 1), Centre, radius, radius); // High contrast has no shades.
        }

        if (_pull is { } minutes)
        {
            Marks(drawing, radius, bright: 1);
            Arc(drawing, GoodProperty, radius, 0, minutes * 6.0, Thick);
            Knob(drawing, On(radius, minutes * 6.0), GoodProperty);
            return;
        }

        double reveal = (double)GetValue(RevealProperty);
        Tail(drawing, radius, reveal);
        foreach (DayArc arc in _arcs)
        {
            // Unrolls from the hand to both sides.
            double from = Signed(arc), to = from + arc.Sweep;
            (from, to) = (Math.Max(from, -DayRing.Behind.TotalHours * DayRing.PerHour * reveal), Math.Min(to, DayRing.Ahead.TotalHours * DayRing.PerHour * reveal));
            if (to >= from)
            {
                bool wide = arc.Mark == _pointed;
                double thickness = Thick + (wide ? 4 : 0);
                if (arc.Mark.Kind is DayKind.Event or DayKind.Reminder)
                {
                    Planned(drawing, radius, _hand + from, to - from, thickness);
                    continue;
                }

                Arc(drawing, TileProperty, radius, _hand + from, to - from, thickness + 4);
                Arc(drawing, ColourOf(arc.Mark.Kind), radius, _hand + from, to - from, thickness);
            }
        }

        if (_timer is { } left)
        {
            Arc(drawing, GoodProperty, Outer - Thick - 8, 0, Math.Min(left, DayRing.LongestPull) * 6, 3);
        }
        else
        {
            Marks(drawing, radius, bright: 0.55);
        }

        Point hand = On(radius, _hand);
        if (_alive && _pulse.Start(6, 15, TimeSpan.FromSeconds(1.8), new QuadraticEase()) is { } grow && _pulse.Start(0.5, 0, TimeSpan.FromSeconds(1.8)) is { } fade
            && Of(AccentProperty) is SolidColorBrush { Color: var glow })
        {
            var light = new SolidColorBrush(glow);
            light.ApplyAnimationClock(System.Windows.Media.Brush.OpacityProperty, fade);
            drawing.DrawEllipse(light, null, hand, null, 6, grow, 6, grow);
        }

        Knob(drawing, hand, TextProperty);
    }

    /// <summary>The last hours fade away behind the hand, so it is clear which way time goes.</summary>
    private void Tail(DrawingContext drawing, double radius, double reveal)
    {
        double sweep = DayRing.Behind.TotalHours * DayRing.PerHour * reveal;
        if (sweep > 1 && Of(AccentProperty) is SolidColorBrush { Color: var colour })
        {
            // Along the chord. That always runs forward, because the bow is shorter than half a turn.
            var fade = new LinearGradientBrush(
                [new GradientStop(With(0), 0), new GradientStop(With(0x30), 0.5), new GradientStop(With(0x90), 1)],
                On(radius, _hand - sweep), On(radius, _hand)) { MappingMode = BrushMappingMode.Absolute };
            fade.Freeze();
            drawing.DrawGeometry(null, new Pen(fade, Thick), Bow(radius, _hand - sweep, sweep));

            Color With(byte alpha) => Color.FromArgb(alpha, colour.R, colour.G, colour.B);
        }
    }

    private void Marks(DrawingContext drawing, double radius, double bright)
    {
        for (int i = 0; i < 12; i++)
        {
            bool main = i % 3 == 0;
            double outer = radius - (Thick / 2) - 5;
            drawing.PushOpacity(main ? bright : bright * 0.55);
            drawing.DrawLine(new Pen(Of(QuietProperty), 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, On(outer, i * 30), On(outer - (main ? 5 : 2.5), i * 30));
            drawing.Pop();
        }
    }

    private void Knob(DrawingContext drawing, Point at, DependencyProperty colour)
    {
        drawing.DrawEllipse(Of(TileProperty), null, at, 9, 9);
        drawing.DrawEllipse(Of(colour), null, at, 6, 6);
    }

    /// <summary>With round ends that stay inside the time it stands for. A moment becomes a dot.</summary>
    private void Arc(DrawingContext drawing, DependencyProperty colour, double radius, double start, double sweep, double thickness)
    {
        double cap = Thick / 2 / radius * 180 / Math.PI;
        if (sweep <= 2 * cap)
        {
            drawing.DrawEllipse(Of(colour), null, On(radius, start + (sweep / 2)), thickness / 2, thickness / 2);
        }
        else if (sweep >= 359.5)
        {
            drawing.DrawEllipse(null, new Pen(Of(colour), thickness), Centre, radius, radius);
        }
        else
        {
            drawing.DrawGeometry(null, new Pen(Of(colour), thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Bow(radius, start + cap, sweep - (2 * cap)));
        }
    }

    /// <summary>Hollow, because it did not happen yet. So it differs from the past by more than its colour.</summary>
    private void Planned(DrawingContext drawing, double radius, double start, double sweep, double thickness)
    {
        const double Line = 1.5;
        double cap = Thick / 2 / radius * 180 / Math.PI;
        var pen = new Pen(Of(EventProperty), Line);
        if (sweep <= 2 * cap)
        {
            Point at = On(radius, start + (sweep / 2));
            drawing.DrawEllipse(Of(TileProperty), pen, at, (thickness - Line) / 2, (thickness - Line) / 2);
            return;
        }

        Geometry shape = Bow(radius, start + cap, sweep - (2 * cap)).GetWidenedPathGeometry(
            new Pen(Brushes.Black, thickness - Line) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, 0.05, ToleranceType.Absolute);
        drawing.PushOpacity(0.35);
        drawing.DrawGeometry(Of(EventProperty), null, shape);
        drawing.Pop();
        drawing.DrawGeometry(null, pen, shape);
    }

    private StreamGeometry Bow(double radius, double start, double sweep)
    {
        var bow = new StreamGeometry();
        using (StreamGeometryContext path = bow.Open())
        {
            path.BeginFigure(On(radius, start), false, false);
            path.ArcTo(On(radius, start + sweep), new Size(radius, radius), 0, sweep > 180, SweepDirection.Clockwise, true, false);
        }

        bow.Freeze();
        return bow;
    }

    private Point On(double radius, double angle)
    {
        double turn = angle * Math.PI / 180;
        return new Point(Centre.X + (radius * Math.Sin(turn)), Centre.Y - (radius * Math.Cos(turn)));
    }

    /// <summary>Degrees from the hand to the start of an arc: negative for what is behind it.</summary>
    private double Signed(DayArc arc)
    {
        double ahead = ((arc.Start - _hand) % 360 + 360) % 360;
        return ahead > 226 ? ahead - 360 : ahead;
    }

    private Brush? Of(DependencyProperty colour) => (Brush?)GetValue(colour);

    private static DependencyProperty ColourOf(DayKind kind) => kind switch
    {
        DayKind.Working => AccentProperty,
        DayKind.Waiting => WaitingProperty,
        DayKind.Failed => FailureProperty,
        DayKind.Timer => GoodProperty,
        _ => EventProperty,
    };

    private static DependencyProperty Colour(string name) => DependencyProperty.Register(
        name + "Colour", typeof(Brush), typeof(DayDial), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
}
