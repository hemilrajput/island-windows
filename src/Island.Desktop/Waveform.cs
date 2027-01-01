using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Island.Windows.Audio;

namespace Island.Desktop;

/// <summary>
/// Bars that follow how loud the PC is, newest in the middle and older ones toward both ends. It moves only while it
/// can be seen, something plays and motion is allowed. Otherwise it is a still picture and nothing runs.
/// </summary>
internal sealed class Waveform : FrameworkElement
{
    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(
        nameof(Brush), typeof(Brush), typeof(Waveform), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Width of a bar and of the gap after it.</summary>
    public static readonly DependencyProperty BarProperty = DependencyProperty.Register(
        nameof(Bar), typeof(double), typeof(Waveform), new FrameworkPropertyMetadata(3.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Still = 0.85, Paused = 0.3, Fall = 0.8;

    // Neighbouring bars differ, as in a drawn wave.
    private static readonly double[] Grain = [1, 0.56, 0.84, 0.42, 0.7, 0.94, 0.5, 0.64, 0.34, 0.5, 0.24, 0.36, 0.18, 0.26];

    private readonly double[] _levels = new double[Grain.Length];
    private readonly DrawingGroup _picture = new(); // Redrawn alone, so a step of the wave asks for no new layout.
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
    private Func<ISoundMeter>? _open;
    private ISoundMeter? _meter;
    private bool _playing;

    public Waveform()
    {
        SetResourceReference(BrushProperty, "Island.Flow");
        _timer.Tick += (_, _) => Advance();
        IsVisibleChanged += (_, _) => Follow();
        Rest();
    }

    public Brush? Brush
    {
        get => (Brush?)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    public double Bar
    {
        get => (double)GetValue(BarProperty);
        set => SetValue(BarProperty, value);
    }

    internal bool IsMoving => _timer.IsEnabled;

    /// <summary>Without a meter the wave stays still.</summary>
    public void Update(bool playing, Func<ISoundMeter>? meter)
    {
        if (_playing != playing || _open != meter)
        {
            (_playing, _open) = (playing, meter);
            Follow();
        }
    }

    private void Follow()
    {
        bool moves = IsVisible && _playing && _open is not null && IslandHost.SystemAllowsMotion();
        if (moves == _timer.IsEnabled)
        {
            if (!moves)
            {
                Rest();
            }

            return;
        }

        _timer.IsEnabled = moves;
        if (moves)
        {
            _timer.Interval = TimeSpan.FromMilliseconds(Bar < 3 ? 90 : 50); // The small one may run for hours.
            try
            {
                _meter = _open!();
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                _timer.Stop(); // No sound service. The still picture remains.
            }
        }
        else
        {
            _meter?.Dispose();
            _meter = null;
            Rest();
        }
    }

    private void Rest()
    {
        Array.Fill(_levels, _playing ? Still : Paused);
        InvalidateVisual();
    }

    private void Advance()
    {
        double level = Math.Pow(_meter?.Read() ?? 0, 0.7); // Quiet passages stay visible.
        double newest = Math.Max(level, _levels[0] * Fall);
        if (newest < 0.02 && _levels.All(l => l < 0.02))
        {
            return; // Silence needs no new picture.
        }

        Array.Copy(_levels, 0, _levels, 1, _levels.Length - 1);
        _levels[0] = newest;
        Draw();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        Draw();
        drawing.DrawDrawing(_picture);
    }

    private void Draw()
    {
        using DrawingContext drawing = _picture.Open();
        double step = 2 * Bar, middle = ActualWidth / 2;
        int side = Math.Min(Grain.Length - 1, (int)((middle - Bar / 2) / step));
        if (side < 0 || ActualHeight <= 0)
        {
            return;
        }

        var bars = new StreamGeometry();
        using (StreamGeometryContext path = bars.Open())
        {
            for (int i = -side; i <= side; i++)
            {
                int age = Math.Abs(i);
                double taper = 1 - 0.5 * age / (side + 1);
                double half = Math.Max(Bar / 2, _levels[age] * Grain[age] * taper * ActualHeight / 2) - Bar / 2;
                double x = middle + i * step, centre = ActualHeight / 2;
                var round = new Size(Bar / 2, Bar / 2);
                path.BeginFigure(new Point(x - Bar / 2, centre - half), true, true);
                path.ArcTo(new Point(x + Bar / 2, centre - half), round, 0, false, SweepDirection.Clockwise, false, false);
                path.LineTo(new Point(x + Bar / 2, centre + half), false, false);
                path.ArcTo(new Point(x - Bar / 2, centre + half), round, 0, false, SweepDirection.Clockwise, false, false);
            }
        }

        bars.Freeze();
        drawing.DrawGeometry(Brush, null, bars); // One shape, so the colours run across the whole wave.
    }
}
