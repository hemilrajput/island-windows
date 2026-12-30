using System.Windows;
using System.Windows.Controls;

namespace Island.Desktop;

/// <summary>
/// Shows the first child that fits on one line, and only that one. The last child is for when nothing fits.
/// The others are hidden, which keeps them out of the automation tree too. Needs one layout pass.
/// </summary>
internal sealed class FirstFit : Panel
{
    private UIElement? _shown;

    protected override Size MeasureOverride(Size available)
    {
        _shown = null;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, available.Height));
            if (_shown is null && child.DesiredSize.Width <= available.Width)
            {
                _shown = child;
            }
        }

        if (_shown is null && InternalChildren.Count > 0)
        {
            _shown = InternalChildren[^1];
            _shown.Measure(available);
        }

        return _shown?.DesiredSize ?? default;
    }

    protected override Size ArrangeOverride(Size final)
    {
        foreach (UIElement child in InternalChildren)
        {
            child.Visibility = child == _shown ? Visibility.Visible : Visibility.Hidden; // Neither changes the layout.
            child.Arrange(new Rect(final));
        }

        return final;
    }
}
