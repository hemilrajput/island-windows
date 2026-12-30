using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Windows.Windowing;
using Microsoft.Win32;

namespace Island.Desktop;

/// <summary>
/// Every colour the app draws with. Text on any listed background keeps at least 4.5:1, and symbols and
/// control edges at least 3:1.
/// </summary>
internal sealed record Palette
{
    /// <summary>The island and the windows.</summary>
    public required Color Surface { get; init; }

    /// <summary>Raised blocks on the surface.</summary>
    public required Color Tile { get; init; }

    /// <summary>Outline of a raised block. Quiet, because the block is not a control.</summary>
    public required Color TileEdge { get; init; }

    public required Color TileHover { get; init; }

    /// <summary>Buttons and boxes.</summary>
    public required Color Fill { get; init; }

    public required Color FillHover { get; init; }

    public required Color FillPressed { get; init; }

    /// <summary>Outline of a control, and the empty part of a slider.</summary>
    public required Color Edge { get; init; }

    public required Color EdgeHover { get; init; }

    /// <summary>Outline of the island and lines between rows.</summary>
    public required Color Border { get; init; }

    public required Color Text { get; init; }

    public required Color Secondary { get; init; }

    /// <summary>The accent: running tasks, switches, sliders and the main button.</summary>
    public required Color Active { get; init; }

    public required Color ActiveHover { get; init; }

    public required Color ActivePressed { get; init; }

    public required Color ActiveTint { get; init; }

    /// <summary>Text and symbols on the accent.</summary>
    public required Color OnActive { get; init; }

    /// <summary>All is well: nothing waits, or the battery is fine.</summary>
    public required Color Good { get; init; }

    /// <summary>The empty part of a ring. The number stands next to it, so it only has to be seen.</summary>
    public required Color Track { get; init; }

    /// <summary>Runs from left to right through sound and the song's progress.</summary>
    public required IReadOnlyList<Color> Flow { get; init; }

    public required Color Waiting { get; init; }

    public required Color WaitingTint { get; init; }

    public required Color Failure { get; init; }

    public required Color FailureTint { get; init; }

    /// <summary>Appears around a quiet button under the pointer, only where colours cannot show it.</summary>
    public required Color QuietEdge { get; init; }
}

/// <summary>Publishes overlay brushes as application resources. High contrast always wins.</summary>
internal static class Theme
{
    public static Palette Dark { get; } = new()
    {
        Surface = Rgb(0x1F2B35), Tile = Rgb(0x2A3843), TileEdge = Rgb(0x3D4E5B), TileHover = Rgb(0x334350),
        Fill = Rgb(0x364653), FillHover = Rgb(0x435565), FillPressed = Rgb(0x293641),
        Edge = Rgb(0x96A7B6), EdgeHover = Rgb(0xC3CFDA), Border = Rgb(0x465867), Track = Rgb(0x40515F),
        Text = Rgb(0xF5F8FB), Secondary = Rgb(0xBDC8D3),
        Active = Rgb(0x66CBF6), ActiveHover = Rgb(0x8AD8F9), ActivePressed = Rgb(0x4DB4E2),
        ActiveTint = Rgb(0x1F4458), OnActive = Rgb(0x06202E), Good = Rgb(0x6FD98A),
        Waiting = Rgb(0xFFC978), WaitingTint = Rgb(0x463C2B), Failure = Rgb(0xFFAFA5), FailureTint = Rgb(0x4B3336),
        Flow = [Rgb(0x45D6E6), Rgb(0x6F9BFA), Rgb(0xBE82FA)],
        QuietEdge = Colors.Transparent,
    };

    public static Palette Light { get; } = new()
    {
        Surface = Rgb(0xF1F5F9), Tile = Rgb(0xFFFFFF), TileEdge = Rgb(0xDAE2EA), TileHover = Rgb(0xF7FAFC),
        Fill = Rgb(0xE6ECF2), FillHover = Rgb(0xDAE2EA), FillPressed = Rgb(0xCDD7E1),
        Edge = Rgb(0x6B7A89), EdgeHover = Rgb(0x465463), Border = Rgb(0xC6D1DB), Track = Rgb(0xD3DDE6),
        Text = Rgb(0x121A22), Secondary = Rgb(0x465463),
        Active = Rgb(0x0A64A4), ActiveHover = Rgb(0x08558C), ActivePressed = Rgb(0x074672),
        ActiveTint = Rgb(0xDCEEFA), OnActive = Rgb(0xFFFFFF), Good = Rgb(0x17692F),
        Flow = [Rgb(0x0B8296), Rgb(0x2F62D9), Rgb(0x8A3FD1)],
        Waiting = Rgb(0x8A5A00), WaitingTint = Rgb(0xFBEFD6), Failure = Rgb(0xB3261E), FailureTint = Rgb(0xFBE4E1),
        QuietEdge = Colors.Transparent,
    };

    /// <summary>The dark colours on pure black, whatever the theme. Its blocks are neutral, so nothing looks blue.</summary>
    public static Palette Black { get; } = Dark with
    {
        Surface = Colors.Black, Tile = Rgb(0x141517), TileEdge = Rgb(0x27292C), TileHover = Rgb(0x1C1E20),
        Fill = Rgb(0x25272A), FillHover = Rgb(0x313438), FillPressed = Rgb(0x1A1C1E),
        Edge = Rgb(0x8B9197), EdgeHover = Rgb(0xC6CBD0), Border = Color.FromArgb(0x14, 255, 255, 255), Track = Rgb(0x2E3134),
        Secondary = Rgb(0xB4BAC1),
        ActiveTint = Rgb(0x0E2B39), WaitingTint = Rgb(0x33270F), FailureTint = Rgb(0x391C1A),
    };

    /// <summary>Only colours the user chose in Windows. Edges take over from fills.</summary>
    internal static Palette HighContrast()
    {
        Color window = SystemColors.WindowColor, text = SystemColors.WindowTextColor, highlight = SystemColors.HighlightColor;
        return new Palette
        {
            Surface = window, Tile = window, TileEdge = text, TileHover = window,
            Fill = window, FillHover = window, FillPressed = window, Edge = text, EdgeHover = highlight, Border = text,
            Text = text, Secondary = text,
            Active = highlight, ActiveHover = highlight, ActivePressed = highlight, ActiveTint = window,
            OnActive = SystemColors.HighlightTextColor, Good = highlight, Track = window, Flow = [highlight],
            Waiting = SystemColors.HotTrackColor, WaitingTint = window,
            Failure = SystemColors.HotTrackColor, FailureTint = window, QuietEdge = highlight,
        };
    }

    public static void Apply(ResourceDictionary resources, IslandTheme mode) => Publish(
        resources,
        SystemParameters.HighContrast ? HighContrast()
            : mode == IslandTheme.Light || (mode == IslandTheme.System && SystemUsesLight()) ? Light : Dark);

    private static readonly DependencyProperty TitleBarProperty = DependencyProperty.RegisterAttached(
        "TitleBar", typeof(Brush), typeof(Theme), new PropertyMetadata(null, (window, _) => PaintTitleBar((Window)window)));

    /// <summary>Keeps the title bar of an ordinary window as dark as its content, also after a theme change.</summary>
    public static void FollowTitleBar(Window window)
    {
        window.SourceInitialized += (_, _) => PaintTitleBar(window);
        window.SetResourceReference(TitleBarProperty, "Island.Surface");
    }

    /// <summary>High contrast has title bars of its own.</summary>
    internal static bool WantsDarkTitleBar(Window window) => !SystemParameters.HighContrast
        && window.GetValue(TitleBarProperty) is SolidColorBrush { Color: var c } && new Rgb(c.R, c.G, c.B).Luminance < 0.5;

    private static void PaintTitleBar(Window window)
    {
        nint handle = new WindowInteropHelper(window).Handle;
        if (handle != 0)
        {
            OverlayWindow.DarkTitleBar(handle, WantsDarkTitleBar(window));
        }
    }

    /// <summary>Gives a window the black colours in every theme, or the ones of the theme again. High contrast always wins.</summary>
    public static void SetBlack(FrameworkElement root, bool black)
    {
        black &= !SystemParameters.HighContrast;
        if (black != root.Resources.Contains("Island.Surface"))
        {
            var colours = new ResourceDictionary();
            if (black)
            {
                Publish(colours, Black);
            }

            root.Resources = colours;
        }
    }

    internal static void Publish(ResourceDictionary r, Palette p)
    {
        r["Island.Surface"] = Frozen(p.Surface);
        r["Island.Tile"] = Frozen(p.Tile);
        r["Island.TileEdge"] = Frozen(p.TileEdge);
        r["Island.TileHover"] = Frozen(p.TileHover);
        r["Island.Fill"] = Frozen(p.Fill);
        r["Island.FillHover"] = Frozen(p.FillHover);
        r["Island.FillPressed"] = Frozen(p.FillPressed);
        r["Island.Edge"] = Frozen(p.Edge);
        r["Island.EdgeHover"] = Frozen(p.EdgeHover);
        r["Island.Border"] = Frozen(p.Border);
        r["Island.Text"] = Frozen(p.Text);
        r["Island.Secondary"] = Frozen(p.Secondary);
        r["Island.Active"] = Frozen(p.Active);
        r["Island.ActiveHover"] = Frozen(p.ActiveHover);
        r["Island.ActivePressed"] = Frozen(p.ActivePressed);
        r["Island.ActiveTint"] = Frozen(p.ActiveTint);
        r["Island.OnActive"] = Frozen(p.OnActive);
        r["Island.Good"] = Frozen(p.Good);
        r["Island.Track"] = Frozen(p.Track);
        r["Island.Flow"] = Across(p.Flow);
        r["Island.FlowMiddle"] = Frozen(p.Flow[p.Flow.Count / 2]);
        r["Island.FlowEnd"] = Frozen(p.Flow[^1]);
        r["Island.Waiting"] = Frozen(p.Waiting);
        r["Island.WaitingTint"] = Frozen(p.WaitingTint);
        r["Island.Failure"] = Frozen(p.Failure);
        r["Island.FailureTint"] = Frozen(p.FailureTint);
        r["Island.QuietEdge"] = Frozen(p.QuietEdge);
    }

    internal static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Brush Across(IReadOnlyList<Color> colours)
    {
        if (colours.Count == 1)
        {
            return Frozen(colours[0]);
        }

        var brush = new LinearGradientBrush(
            [.. colours.Select((c, i) => new GradientStop(c, (double)i / (colours.Count - 1)))], new Point(0, 0), new Point(1, 0));
        brush.Freeze();
        return brush;
    }

    private static bool SystemUsesLight() => Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
        "AppsUseLightTheme", 0) is 1;

    private static Color Rgb(int value) => Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
}
