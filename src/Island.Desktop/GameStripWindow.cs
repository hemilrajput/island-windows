using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Pc;
using Island.Windows.Windowing;

namespace Island.Desktop;

/// <summary>
/// One line of numbers over a full-screen app. An ordinary window of Island's own: nothing is loaded into the app
/// below, and every click goes to that app. Each number has a fixed width, so nothing moves while they change.
/// </summary>
internal sealed class GameStripWindow : Window
{
    private const double Percent = 38, Degrees = 42, Rate = 70;

    private readonly TextBlock _processor, _graphics, _memory, _heat, _down, _up;

    public GameStripWindow()
    {
        Title = "Island game strip";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = Focusable = IsHitTestVisible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        FontFamily = new FontFamily("Segoe UI Variable, Segoe UI");
        FontSize = 13;
        Typography.SetNumeralAlignment(this, FontNumeralAlignment.Tabular);
        Theme.SetBlack(this, true); // The app below can have any colour.
        SetResourceReference(ForegroundProperty, "Island.Text");

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 5, 8, 6) };
        _processor = Add(row, "CPU", "Island.Active", Percent);
        _graphics = Add(row, "GPU", "Island.FlowMiddle", Percent);
        _memory = Add(row, "RAM", "Island.FlowEnd", Percent);
        _heat = Add(row, "Temp", "Island.Waiting", Degrees);
        _down = Add(row, "↓", "Island.Good", Rate);
        _up = Add(row, "↑", "Island.Good", Rate);
        var back = new Border { CornerRadius = new CornerRadius(8), Opacity = 0.84 };
        back.SetResourceReference(Border.BackgroundProperty, "Island.Surface");
        Content = new Grid { Children = { back, row } };
        Show(null);

        Handle = new WindowInteropHelper(this).EnsureHandle();
        OverlayWindow.MakePassive(Handle);
        OverlayWindow.PassClicksThrough(Handle);
    }

    public nint Handle { get; }

    internal string Words => string.Join(' ', ((Grid)Content).Children.OfType<StackPanel>().Single().Children
        .OfType<StackPanel>().Where(p => p.Visibility == Visibility.Visible).SelectMany(p => p.Children.OfType<TextBlock>()).Select(t => t.Text));

    /// <summary>Null before the first measurement.</summary>
    public void Show(PcLoad? load)
    {
        _processor.Text = Say(load?.Processor, "%");
        _graphics.Text = Say(load?.Graphics, "%");
        _memory.Text = Say(load?.Memory, "%");
        _heat.Text = Say(load?.Celsius, "°C");
        ((UIElement)_heat.Parent).Visibility = load?.Celsius is null ? Visibility.Collapsed : Visibility.Visible;
        _down.Text = load?.Network is { } down ? NetworkRate.Describe(down.Down) : "–";
        _up.Text = load?.Network is { } up ? NetworkRate.Describe(up.Up) : "–";

        static string Say(int? value, string unit) => value is null ? "–" : $"{value}{unit}";
    }

    /// <summary>False when the display has no room for it.</summary>
    public bool Place(PixelRect screen, int dpi, WidgetCorner corner)
    {
        var content = (UIElement)Content;
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = new Dip((int)Math.Ceiling(content.DesiredSize.Width));
        var height = new Dip((int)Math.Ceiling(content.DesiredSize.Height));
        content.InvalidateMeasure(); // The next layout uses the real size again.
        if (WidgetPolicy.PlaceStrip(screen, dpi, corner, width, height) is not { } bounds)
        {
            return false;
        }

        if (OverlayWindow.GetBounds(Handle) != bounds)
        {
            OverlayWindow.Move(Handle, bounds);
            OverlayWindow.Move(Handle, bounds); // Undo any resize suggested while crossing DPI boundaries.
        }

        return true;
    }

    private static TextBlock Add(StackPanel row, string name, string colour, double width)
    {
        var label = new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 5, 0) };
        label.SetResourceReference(TextBlock.ForegroundProperty, colour);
        var value = new TextBlock { FontWeight = FontWeights.SemiBold, Width = width };
        row.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 4, 0), Children = { label, value } });
        return value;
    }
}
