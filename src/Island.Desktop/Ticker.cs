using System.Windows;
using System.Windows.Threading;

namespace Island.Desktop;

/// <summary>
/// Redraws a text exactly when it changes, and only while its owner can be seen. Nothing runs in between or while
/// the owner is hidden.
/// </summary>
internal sealed class Ticker
{
    private readonly UIElement _owner;
    private readonly Func<TimeSpan?> _next;
    private readonly DispatcherTimer _timer;

    /// <summary>The function says how long the text stays right. Null when nothing will change by itself.</summary>
    public Ticker(UIElement owner, Func<TimeSpan?> next, Action show)
    {
        (_owner, _next) = (owner, next);
        _timer = new DispatcherTimer(DispatcherPriority.Normal, owner.Dispatcher);
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            show();
            Restart();
        };
        owner.IsVisibleChanged += (_, _) =>
        {
            if (owner.IsVisible)
            {
                show(); // It may have been hidden for hours.
            }

            Restart();
        };
    }

    public bool IsRunning => _timer.IsEnabled;

    /// <summary>Call when what is shown changed.</summary>
    public void Restart()
    {
        _timer.Stop();
        if (_owner.IsVisible && _next() is { } wait)
        {
            _timer.Interval = wait + TimeSpan.FromMilliseconds(1); // Never early.
            _timer.Start();
        }
    }
}
