using System.Windows;
using System.Windows.Controls;

namespace Island.Desktop;

/// <summary>
/// Spreads its children over one line. When they do not all fit, the least important ones are left out, so nothing is
/// ever cut. A child left out is hidden, which keeps it out of the automation tree too.
/// </summary>
internal sealed class SpreadRow : Panel
{
    /// <summary>Lower stays longer. A negative rank leaves the child out altogether.</summary>
    public static readonly DependencyProperty RankProperty = DependencyProperty.RegisterAttached(
        "Rank", typeof(int), typeof(SpreadRow), new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    private const double Narrowest = 7, Widest = 22;
    private readonly HashSet<UIElement> _shown = [];

    public static int GetRank(DependencyObject child) => (int)child.GetValue(RankProperty);

    public static void SetRank(DependencyObject child, int rank) => child.SetValue(RankProperty, rank);

    protected override Size MeasureOverride(Size available)
    {
        _shown.Clear();
        double width = 0, height = 0;
        bool full = false;
        foreach (UIElement child in InternalChildren.Cast<UIElement>().OrderBy(GetRank))
        {
            child.Measure(new Size(double.PositiveInfinity, available.Height));
            double needed = child.DesiredSize.Width + (_shown.Count > 0 ? Narrowest : 0);
            if (GetRank(child) < 0 || full)
            {
                continue;
            }

            if (width + needed > available.Width)
            {
                full = true;
                continue;
            }

            _shown.Add(child);
            width += needed;
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double used = _shown.Sum(c => c.DesiredSize.Width);
        double gap = _shown.Count < 2 ? 0 : Math.Clamp((final.Width - used) / (_shown.Count - 1), 0, Widest);
        double x = Math.Max(0, (final.Width - used - gap * (_shown.Count - 1)) / 2);
        foreach (UIElement child in InternalChildren)
        {
            bool shown = _shown.Contains(child);
            child.Visibility = shown ? Visibility.Visible : Visibility.Hidden; // Neither changes the layout.
            child.Arrange(new Rect(shown ? x : 0, 0, child.DesiredSize.Width, final.Height));
            x += shown ? child.DesiredSize.Width + gap : 0;
        }

        return final;
    }
}
