using System.Windows;
using System.Windows.Media;
using Island.Core.Tasks;

namespace Island.Desktop;

/// <summary>
/// One bar for the whole time of a task, with the parts in which it waited in another colour and lower. The list below
/// it says the same in words, so assistive technology skips this.
/// </summary>
internal sealed class TimelineBar : FrameworkElement
{
    public static readonly DependencyProperty SpansProperty = DependencyProperty.Register(
        nameof(Spans), typeof(IReadOnlyList<TaskSpan>), typeof(TimelineBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty WorkingProperty = DependencyProperty.Register(
        "Working", typeof(Brush), typeof(TimelineBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly DependencyProperty WaitingProperty = DependencyProperty.Register(
        "Waiting", typeof(Brush), typeof(TimelineBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public TimelineBar()
    {
        SetResourceReference(WorkingProperty, "Island.Active");
        SetResourceReference(WaitingProperty, "Island.Waiting");
    }

    public IReadOnlyList<TaskSpan>? Spans
    {
        get => (IReadOnlyList<TaskSpan>?)GetValue(SpansProperty);
        set => SetValue(SpansProperty, value);
    }

    /// <summary>Where each part starts and how wide it is. A short one keeps a width that can be seen.</summary>
    internal static IReadOnlyList<(TaskState State, double Left, double Width)> Lay(IReadOnlyList<TaskSpan> spans, double width)
    {
        const double Least = 3, Gap = 2;
        TaskSpan[] parts = [.. spans.Where(s => s.Length is not null)];
        double room = width - (Gap * (parts.Length - 1)) - (Least * parts.Length);
        double all = parts.Sum(s => s.Length!.Value.TotalSeconds);
        if (parts.Length == 0 || room < 0)
        {
            return []; // Too many for this width. The words are still there.
        }

        var result = new List<(TaskState, double, double)>();
        double left = 0;
        foreach (TaskSpan part in parts)
        {
            double share = Least + (all > 0 ? room * part.Length!.Value.TotalSeconds / all : room / parts.Length);
            result.Add((part.State, left, share));
            left += share + Gap;
        }

        return result;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        foreach ((TaskState state, double left, double width) in Lay(Spans ?? [], ActualWidth))
        {
            bool waits = state == TaskState.Waiting;
            double height = waits ? ActualHeight / 2 : ActualHeight;
            var part = new Rect(left, (ActualHeight - height) / 2, width, height);
            drawing.DrawRoundedRectangle((Brush?)GetValue(waits ? WaitingProperty : WorkingProperty), null, part, 1.5, 1.5);
        }
    }
}
