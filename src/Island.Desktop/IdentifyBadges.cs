using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>Shows a session-only number on each display for three seconds, without taking focus.</summary>
internal sealed class IdentifyBadges : IDisposable
{
    private static readonly PanelSpec Badge =
        new(new Dip(140), new Dip(140), PanelAnchor.Center, new Dip(0), new Dip(80));

    private readonly List<Window> _windows = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };

    public IdentifyBadges() => _timer.Tick += (_, _) => Clear();

    public void Show(IReadOnlyList<Surface> ordered)
    {
        Clear();
        for (int i = 0; i < ordered.Count; i++)
        {
            if (PlacementPolicy.CalculateBounds(ordered[i].Work, ordered[i].Dpi, Badge) is not { } bounds)
            {
                continue;
            }

            var text = new TextBlock
            {
                Text = (i + 1).ToString(), FontSize = 72,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, "Island.Text");
            var window = new Window
            {
                Title = "Island display number", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                ShowActivated = false, ShowInTaskbar = false, Content = text,
            };
            window.SetResourceReference(Control.BackgroundProperty, "Island.Surface");
            AutomationProperties.SetName(window, $"Display {i + 1}");
            _windows.Add(window);
            nint handle = new WindowInteropHelper(window).EnsureHandle();
            OverlayWindow.MakePassive(handle);
            OverlayWindow.Move(handle, bounds);
            OverlayWindow.Move(handle, bounds);
            window.Show();
        }

        _timer.Start();
    }

    public void Dispose() => Clear();

    private void Clear()
    {
        _timer.Stop();
        _windows.ForEach(w => w.Close());
        _windows.Clear();
    }
}
