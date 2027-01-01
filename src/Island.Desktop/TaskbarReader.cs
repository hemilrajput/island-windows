using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using Island.Core.Geometry;
using Island.Core.Taskbar;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <param name="Apps">In the order of Windows. Empty unless asked for.</param>
/// <param name="HasHiddenIcons">There is a button for the icons that have no place near the clock.</param>
internal sealed record TaskbarReading(TaskbarLayout Layout, IReadOnlyList<ListedApp> Apps, bool HasHiddenIcons);

/// <summary>
/// Looks at the taskbars of Windows through assistive technology, the only supported way to see what is on them: where
/// the buttons are, and for Island's own taskbar which apps they stand for. Never asks for names, which hold titles.
/// </summary>
internal static class TaskbarReader
{
    private const string AppPrefix = "Appid: ", HiddenIcons = "SystemTray.NormalButton";

    private static readonly Dictionary<string, string?> Paths = new(StringComparer.OrdinalIgnoreCase); // Only used while reading.
    private static readonly Lock Gate = new();

    /// <summary>Null when Windows did not answer, as while Explorer starts again.</summary>
    public static Task<TaskbarReading?> ReadAsync(bool withApps = false) => Task.Run(() =>
    {
        lock (Gate)
        {
            return Read(withApps);
        }
    });

    /// <summary>Opens what the small arrow of Windows opens.</summary>
    public static Task OpenHiddenIconsAsync() => Task.Run(() =>
    {
        try
        {
            foreach (nint bar in OverlayWindow.FindTaskbars())
            {
                if (AutomationElement.FromHandle(bar).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ClassNameProperty, HiddenIcons)) is { } arrow)
                {
                    if (arrow.TryGetCurrentPattern(InvokePattern.Pattern, out object invoke))
                    {
                        ((InvokePattern)invoke).Invoke();
                    }
                    else if (arrow.TryGetCurrentPattern(TogglePattern.Pattern, out object toggle))
                    {
                        ((TogglePattern)toggle).Toggle();
                    }

                    return;
                }
            }
        }
        catch (Exception error) when (IsExpected(error))
        {
            // Explorer is busy or starting again. The next click tries again.
        }
    });

    private static TaskbarReading? Read(bool withApps)
    {
        try
        {
            List<PixelRect> bars = [], taken = [];
            List<ListedApp> apps = [];
            bool hidden = false;
            var places = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            places.Add(AutomationElement.BoundingRectangleProperty);
            places.Add(AutomationElement.AutomationIdProperty);
            places.Add(AutomationElement.ClassNameProperty);
            foreach (nint bar in OverlayWindow.FindTaskbars())
            {
                if (OverlayWindow.GetBounds(bar) is not { IsValid: true } bounds)
                {
                    continue;
                }

                bars.Add(bounds);
                bool first = withApps && apps.Count == 0;
                int before = taken.Count;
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

                        hidden |= button.Cached.ClassName == HiddenIcons;
                        if (first && button.Cached.AutomationId is { } id && id.StartsWith(AppPrefix, StringComparison.Ordinal) && id.Length > AppPrefix.Length)
                        {
                            apps.Add(new ListedApp(id[AppPrefix.Length..]));
                        }
                    }
                }

                if (taken.Count == before)
                {
                    return null; // Every taskbar has a Start button, so Windows is rebuilding this one.
                }
            }

            return new TaskbarReading(new TaskbarLayout(bars, taken), [.. apps.Select(a => a with { Path = PathOf(a.Id) })], hidden);
        }
        catch (Exception error) when (IsExpected(error))
        {
            return null;
        }
    }

    private static string? PathOf(string id)
    {
        if (!Paths.TryGetValue(id, out string? path))
        {
            path = ShellApps.Describe(id).Path ?? ShellApps.PathFrom(id);
            Paths[id] = path;
        }

        return path;
    }

    private static bool IsExpected(Exception error) => error is ElementNotAvailableException or COMException or TimeoutException
        or InvalidOperationException or ArgumentException or UnauthorizedAccessException;
}
