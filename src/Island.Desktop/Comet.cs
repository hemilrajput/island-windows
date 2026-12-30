using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island.Desktop;

/// <summary>A light that runs along the lower edge of something that works. The words say that it does.</summary>
internal sealed class Comet : FrameworkElement
{
    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(
        nameof(Brush), typeof(Brush), typeof(Comet), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly Loop _loop;

    public Comet()
    {
        IsHitTestVisible = false;
        Height = 2;
        ClipToBounds = true;
        SetResourceReference(BrushProperty, "Island.Active");
        _loop = new Loop(this);
    }

    public Brush? Brush
    {
        get => (Brush?)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    internal bool IsMoving => _loop.IsRunning;

    protected override void OnRender(DrawingContext drawing)
    {
        _loop.Stop();
        if (Brush is not SolidColorBrush { Color: var colour } || ActualWidth <= 0)
        {
            return;
        }

        double length = ActualWidth * 0.45;
        Brush light = Brush;
        if (!SystemParameters.HighContrast)
        {
            Color none = Color.FromArgb(0, colour.R, colour.G, colour.B);
            light = new LinearGradientBrush([new GradientStop(none, 0), new GradientStop(colour, 0.85), new GradientStop(none, 1)], new Point(0, 0), new Point(1, 0));
            light.Freeze();
        }

        var place = new TranslateTransform((ActualWidth - length) / 2, 0); // In the middle where nothing may move.
        if (_loop.Start(-length, ActualWidth, TimeSpan.FromSeconds(2.4), new SineEase { EasingMode = EasingMode.EaseInOut }) is { } clock)
        {
            place.ApplyAnimationClock(TranslateTransform.XProperty, clock);
        }

        drawing.PushTransform(place);
        drawing.DrawRectangle(light, null, new Rect(0, 0, length, ActualHeight));
        drawing.Pop();
    }
}
