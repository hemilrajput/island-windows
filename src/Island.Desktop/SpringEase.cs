using System.Windows;
using System.Windows.Media.Animation;
using Island.Core.Presentation;

namespace Island.Desktop;

/// <summary>Lets WPF animate along <see cref="Spring"/>.</summary>
internal sealed class SpringEase : EasingFunctionBase
{
    public SpringEase() => EasingMode = EasingMode.EaseIn; // The curve as it is, not turned around.

    protected override double EaseInCore(double normalizedTime) => Spring.At(normalizedTime);

    protected override Freezable CreateInstanceCore() => new SpringEase();
}
