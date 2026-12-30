using System.Windows;
using System.Windows.Controls;

namespace Island.Desktop;

/// <summary>
/// A setting's text on the left and its control on the right. When they do not fit side by side, because the
/// window is narrow or the text is large, the control moves below. Needs one layout pass.
/// </summary>
internal sealed class SettingRow : Panel
{
    private const double Gap = 16, Below = 8, NarrowestText = 120;

    private bool _beside;

    protected override Size MeasureOverride(Size available)
    {
        if (InternalChildren.Count != 2)
        {
            throw new InvalidOperationException("A setting row holds one text and one control.");
        }

        UIElement text = InternalChildren[0], control = InternalChildren[1];
        control.Measure(new Size(available.Width, double.PositiveInfinity));
        double left = available.Width - control.DesiredSize.Width - Gap;
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        _beside = text.DesiredSize.Width <= left || left >= NarrowestText;
        text.Measure(new Size(_beside ? Math.Max(0, left) : available.Width, double.PositiveInfinity));
        Size a = text.DesiredSize, b = control.DesiredSize;
        double wide = double.IsInfinity(available.Width) ? a.Width + Gap + b.Width : available.Width;
        return _beside ? new Size(wide, Math.Max(a.Height, b.Height)) : new Size(wide, a.Height + Below + b.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        UIElement text = InternalChildren[0], control = InternalChildren[1];
        Size a = text.DesiredSize, b = control.DesiredSize;
        if (_beside)
        {
            text.Arrange(new Rect(0, (final.Height - a.Height) / 2, Math.Max(0, final.Width - b.Width - Gap), a.Height));
            control.Arrange(new Rect(final.Width - b.Width, (final.Height - b.Height) / 2, b.Width, b.Height));
        }
        else
        {
            text.Arrange(new Rect(0, 0, final.Width, a.Height));
            control.Arrange(new Rect(0, a.Height + Below, Math.Min(final.Width, b.Width), b.Height));
        }

        return final;
    }
}
