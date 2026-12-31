using System.Windows;
using System.Windows.Controls;

namespace Island.Desktop;

/// <summary>
/// One large tile with four small ones beside it: squares, or lower where there is a lot of width. A narrow card has the large one across its width and the small ones
/// in a row below.
/// </summary>
internal sealed class HeroGrid : Panel
{
    public static readonly DependencyProperty IsNarrowProperty = DependencyProperty.Register(
        nameof(IsNarrow), typeof(bool), typeof(HeroGrid), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private const double Gap = 8, NarrowHeight = 196, Tallest = 92;

    public bool IsNarrow
    {
        get => (bool)GetValue(IsNarrowProperty);
        set => SetValue(IsNarrowProperty, value);
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 430 : available.Width, bottom = 0;
        foreach ((UIElement tile, Rect place) in Lay(width))
        {
            tile.Measure(place.Size);
            bottom = place.Bottom;
        }

        return new Size(width, bottom);
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach ((UIElement tile, Rect place) in Lay(final.Width))
        {
            tile.Arrange(place);
        }

        return final;
    }

    private IEnumerable<(UIElement Tile, Rect Place)> Lay(double width)
    {
        double side = Math.Max(0, (width - (Gap * 3)) / 4), step = side + Gap, height = Math.Min(side, Tallest), down = height + Gap;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            int small = i - 1;
            yield return (InternalChildren[i], IsNarrow
                ? i == 0 ? new Rect(0, 0, width, NarrowHeight) : new Rect(small * step, NarrowHeight + Gap, side, side)
                : i == 0 ? new Rect(0, 0, side + step, height + down) : new Rect((2 + (small % 2)) * step, small / 2 * down, side, height));
        }
    }
}
