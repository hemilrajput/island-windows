using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>The overview on the desktop, behind every other window. It never takes the keyboard.</summary>
internal sealed class WidgetWindow : Window
{
    private readonly Border _frame;

    public WidgetWindow()
    {
        Title = "Island widget";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
        FontSize = 14;
        SetResourceReference(BackgroundProperty, "Island.Surface");
        SetResourceReference(ForegroundProperty, "Island.Text");
        View.IsWidget = true;
        Content = _frame = new Border { Child = View, Padding = new Thickness(16, 14, 16, 16) };
        Handle = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.MakePassive(Handle, topmost: false);
        OverlayWindow.RoundCorners(Handle);
        HwndSource.FromHwnd(Handle).AddHook(OnMessage);
    }

    public HomeView View { get; } = new();

    public nint Handle { get; }

    /// <summary>Where it is, once it was placed.</summary>
    public PixelRect? Bounds { get; private set; }

    public Dip MeasureHeight()
    {
        View.SetNarrow(false);
        _frame.Measure(new Size(WidgetPolicy.Width.Value, double.PositiveInfinity));
        double height = _frame.DesiredSize.Height;
        _frame.InvalidateMeasure(); // The next layout uses the real height again.
        return new Dip((int)Math.Ceiling(height));
    }

    public void Place(PixelRect bounds)
    {
        Bounds = bounds;
        if (OverlayWindow.GetBounds(Handle) != bounds)
        {
            OverlayWindow.Move(Handle, bounds);
            OverlayWindow.Move(Handle, bounds); // Undo any resize suggested while crossing DPI boundaries.
        }
    }

    /// <summary>While nobody can see it, nothing is measured and no clock runs.</summary>
    public void SetCovered(bool covered) => View.Visibility = covered ? Visibility.Hidden : Visibility.Visible;

    private static nint OnMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != OverlayWindow.WmMouseActivate)
        {
            return 0;
        }

        handled = true;
        return OverlayWindow.MaNoActivate;
    }
}
