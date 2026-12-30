using System.Windows;
using System.Windows.Media.Animation;

namespace Island.Desktop;

/// <summary>Whether things may move here, for everything inside a window.</summary>
internal static class Motions
{
    public static readonly DependencyProperty AreAllowedProperty = DependencyProperty.RegisterAttached(
        "AreAllowed", typeof(bool), typeof(Motions), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static bool GetAreAllowed(DependencyObject of) => (bool)of.GetValue(AreAllowedProperty);

    public static void SetAreAllowed(DependencyObject of, bool allowed) => of.SetValue(AreAllowedProperty, allowed);

    /// <summary>Asks Windows too, which has a switch of its own.</summary>
    public static bool MayMove(this DependencyObject element) => GetAreAllowed(element) && IslandHost.SystemAllowsMotion();
}

/// <summary>Movement that goes on for as long as its owner can be seen. Nothing runs while it is hidden.</summary>
internal sealed class Loop
{
    private readonly UIElement _owner;
    private readonly List<AnimationClock> _clocks = [];

    public Loop(UIElement owner)
    {
        _owner = owner;
        owner.IsVisibleChanged += (_, _) =>
        {
            Stop();
            owner.InvalidateVisual();
        };
    }

    public bool IsRunning => _clocks.Count > 0;

    /// <summary>Null where nothing may move or nobody looks. Call <see cref="Stop"/> before drawing anew.</summary>
    public AnimationClock? Start(double from, double to, TimeSpan length, IEasingFunction? ease = null)
    {
        if (!_owner.IsVisible || !_owner.MayMove())
        {
            return null;
        }

        var way = new DoubleAnimation(from, to, length) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease };
        Timeline.SetDesiredFrameRate(way, 30);
        AnimationClock clock = way.CreateClock();
        _clocks.Add(clock);
        return clock;
    }

    public void Stop()
    {
        _clocks.ForEach(c => c.Controller?.Remove());
        _clocks.Clear();
    }
}
