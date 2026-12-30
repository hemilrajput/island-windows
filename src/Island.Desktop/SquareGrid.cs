using System.Windows;
using System.Windows.Controls;

namespace Island.Desktop;

/// <summary>
/// Square tiles in rows that are always full. When a row has fewer tiles than columns, the first ones are wider, so
/// nothing looks as if it were missing.
/// </summary>
internal sealed class SquareGrid : Panel
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(SquareGrid), new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Where squares would take too much height.</summary>
    public static readonly DependencyProperty TallestProperty = DependencyProperty.Register(
        nameof(Tallest), typeof(double), typeof(SquareGrid), new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public const double Gap = 8;

    public int Columns
    {
        get => (int)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    public double Tallest
    {
        get => (double)GetValue(TallestProperty);
        set => SetValue(TallestProperty, value);
    }

    /// <summary>The columns that each of so many tiles takes.</summary>
    internal static IReadOnlyList<int> Spans(int tiles, int columns)
    {
        var spans = new int[tiles];
        for (int i = 0; i < tiles; i++)
        {
            int first = i / columns * columns, inRow = Math.Min(columns, tiles - first), place = i - first;
            spans[i] = (columns / inRow) + (place < columns % inRow ? 1 : 0);
        }

        return spans;
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 400 : available.Width;
        foreach ((UIElement tile, Rect place) in Lay(width))
        {
            tile.Measure(place.Size);
        }

        return new Size(width, Lay(width).Select(p => p.Place.Bottom).DefaultIfEmpty(0).Max());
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
        UIElement[] tiles = [.. InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed)];
        IReadOnlyList<int> spans = Spans(tiles.Length, Columns);
        double side = Math.Max(0, (width - (Gap * (Columns - 1))) / Columns), height = Math.Min(side, Tallest);
        int column = 0, row = 0;
        for (int i = 0; i < tiles.Length; i++)
        {
            yield return (tiles[i], new Rect(column * (side + Gap), row * (height + Gap), (side * spans[i]) + (Gap * (spans[i] - 1)), height));
            column += spans[i];
            if (column >= Columns)
            {
                (column, row) = (0, row + 1);
            }
        }
    }
}
