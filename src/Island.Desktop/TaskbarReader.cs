using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using Island.Core.Geometry;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>
/// Finds the free parts of the taskbars through assistive technology, the only supported way to see where the buttons
/// are. Asks for their places only, never for their names.
/// </summary>
internal static class TaskbarReader
{
    /// <summary>Null when Windows did not answer, as while Explorer starts again.</summary>
    public static Task<TaskbarLayout?> ReadAsync() => Task.Run(Read);

    private static TaskbarLayout? Read()
    {
        try
        {
            List<PixelRect> bars = [], taken = [];
            var places = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            places.Add(AutomationElement.BoundingRectangleProperty);
            foreach (nint bar in OverlayWindow.FindTaskbars())
            {
                if (OverlayWindow.GetBounds(bar) is not { IsValid: true } bounds)
                {
                    continue;
                }

                bars.Add(bounds);
                AutomationElement all = AutomationElement.FromHandle(bar); // Before the request, which leaves out everything needed to search.
                using (places.Activate())
                {
                    foreach (AutomationElement button in all.FindAll(
                        TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)))
                    {
                        Rect at = button.Cached.BoundingRectangle;
                        if (!at.IsEmpty && at.Width >= 1 && at.Height >= 1)
                        {
                            taken.Add(new PixelRect((int)Math.Floor(at.Left), (int)Math.Floor(at.Top), (int)Math.Ceiling(at.Right), (int)Math.Ceiling(at.Bottom)));
                        }
                    }
                }
            }

            return new TaskbarLayout(bars, taken);
        }
        catch (Exception error) when (error is ElementNotAvailableException or COMException or TimeoutException
            or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
