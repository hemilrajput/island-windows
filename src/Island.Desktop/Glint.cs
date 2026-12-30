using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island.Desktop;

/// <summary>
/// A soft light that follows the pointer over the edges of every block, as if the card were made of glass. It only
/// decorates, so high contrast and people who switched animation off do not get it.
/// </summary>
internal sealed class Glint : FrameworkElement
{
    /// <summary>Set by the styles of blocks.</summary>
    public static readonly DependencyProperty ShinesProperty = DependencyProperty.RegisterAttached("Shines", typeof(bool), typeof(Glint));

    private static readonly DependencyProperty LightProperty = DependencyProperty.Register(
        "Light", typeof(Brush), typeof(Glint), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((Glint)d).Mix()));

    private const double Reach = 150;

    private readonly RadialGradientBrush _edge = Beam(), _face = Beam();
    private readonly Stopwatch _age = Stopwatch.StartNew();
    private IReadOnlyList<(Rect Place, double Radius)> _blocks = [];

    public Glint()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        Opacity = 0;
        SetResourceReference(LightProperty, "Island.EdgeHover");
        IsVisibleChanged += (_, _) => _blocks = [];
    }

    public static bool GetShines(DependencyObject of) => (bool)of.GetValue(ShinesProperty);

    public static void SetShines(DependencyObject of, bool shines) => of.SetValue(ShinesProperty, shines);

    internal int Blocks => _blocks.Count;

    /// <summary>Follows the pointer over this element.</summary>
    public void Follow(FrameworkElement area)
    {
        area.MouseMove += (_, e) => Light(area, e.GetPosition(this));
        area.MouseLeave += (_, _) => BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)));
        area.MouseEnter += (_, _) =>
        {
            if (!SystemParameters.HighContrast && this.MayMove())
            {
                BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
            }
        };
    }

    internal void Light(FrameworkElement area, Point at)
    {
        (_edge.Center, _edge.GradientOrigin, _face.Center, _face.GradientOrigin) = (at, at, at, at);
        if (_blocks.Count == 0 || _age.ElapsedMilliseconds > 250) // Blocks come, go and scroll.
        {
            _age.Restart();
            var blocks = new List<(Rect, double)>();
            Collect(area, blocks);
            if (!_blocks.SequenceEqual(blocks))
            {
                _blocks = blocks;
                InvalidateVisual();
            }
        }
    }

    private void Collect(DependencyObject parent, List<(Rect, double)> blocks)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            if (VisualTreeHelper.GetChild(parent, i) is not UIElement { Visibility: Visibility.Visible } child)
            {
                continue;
            }

            if (child is Border border && GetShines(border))
            {
                Rect place = border.TransformToVisual(this).TransformBounds(new Rect(border.RenderSize));
                place.Inflate(-0.5, -0.5);
                blocks.Add((place, border.CornerRadius.TopLeft));
            }

            Collect(child, blocks);
        }
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var pen = new Pen(_edge, 1);
        foreach ((Rect place, double radius) in _blocks)
        {
            drawing.DrawRoundedRectangle(_face, pen, place, radius, radius);
        }
    }

    private void Mix()
    {
        if (GetValue(LightProperty) is SolidColorBrush { Color: var light })
        {
            Set(_edge, 0xC0);
            Set(_face, 0x14);

            void Set(RadialGradientBrush beam, byte strength) =>
                (beam.GradientStops[0].Color, beam.GradientStops[1].Color) = (Color.FromArgb(strength, light.R, light.G, light.B), Color.FromArgb(0, light.R, light.G, light.B));
        }
    }

    private static RadialGradientBrush Beam() => new([new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Transparent, 1)])
    {
        MappingMode = BrushMappingMode.Absolute, RadiusX = Reach, RadiusY = Reach,
    };
}
