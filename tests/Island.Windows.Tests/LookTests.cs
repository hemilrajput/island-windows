using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Looks;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Desktop;
using Island.Windows.Displays;
using Island.Windows.Windowing;

namespace Island.Windows.Tests;

/// <summary>Shape, surface and how the island behaves as a window. The wallpaper is always made up.</summary>
[Collection("Windows")]
public sealed class LookTests : IDisposable
{
    private static readonly Rgb Dark = new(0x0B, 0x0D, 0x10), Light = new(0xF2, 0xF4, 0xF7);
    private readonly string _folder = Directory.CreateTempSubdirectory("IslandTests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Controls_on_the_island_never_take_the_keyboard() => Run(() =>
    {
        using WindowCoordinator windows = Show(IslandSettings.Default, new WallpaperHub(), out IslandHost host);
        Assert.True(host.TrySetExpanded(true));
        IslandWindow window = CardPageTests.Window(host);
        window.UpdateLayout();
        Assert.True(window.SettingsButton.IsVisible);
        window.SettingsButton.Focus(); // What a click does.
        Keyboard.Focus(window.SettingsButton);
        Assert.False(window.IsKeyboardFocusWithin);
        Assert.Null(Keyboard.FocusedElement);
    });

    [Fact]
    public void Assistive_technology_can_open_and_close_the_card() => Run(() =>
    {
        using WindowCoordinator windows = Show(IslandSettings.Default, new WallpaperHub(), out IslandHost host);
        IslandWindow window = CardPageTests.Window(host);
        var card = (IExpandCollapseProvider)UIElementAutomationPeer.CreatePeerForElement(window).GetPattern(PatternInterface.ExpandCollapse);
        Assert.Equal(ExpandCollapseState.Collapsed, card.ExpandCollapseState);
        card.Expand();
        Wait();
        Assert.Equal(ExpandCollapseState.Expanded, card.ExpandCollapseState);
        Assert.True(window.Card.IsVisible);
        card.Collapse();
        Wait();
        Assert.Equal(ExpandCollapseState.Collapsed, card.ExpandCollapseState);
        card.Collapse(); // Twice does nothing.
        Wait();
        Assert.True(window.Compact.IsVisible);
    });

    [Fact]
    public void Attached_island_starts_at_the_edge_in_every_view_and_can_float_again() => Run(() =>
    {
        IslandSettings attached = IslandSettings.Default with { Shape = IslandShape.Attached };
        using WindowCoordinator windows = Show(attached, new WallpaperHub(), out IslandHost host);
        IslandWindow window = CardPageTests.Window(host);
        foreach (bool open in new[] { false, true, false })
        {
            Assert.True(host.TrySetExpanded(open));
            Assert.Equal(0, OverlayWindow.GetVisibleBounds(host.Handle)!.Value.Top);
            Assert.Equal(new CornerRadius(0, 0, 18, 18), window.Shape.CornerRadius);
        }

        windows.Apply(new Topology(2, [Screen()]), IslandSettings.Default);
        Assert.True(OverlayWindow.GetVisibleBounds(host.Handle)!.Value.Top > 0);
        Assert.Equal(new CornerRadius(18), window.Shape.CornerRadius);
    });

    [Theory]
    [InlineData(PanelAnchor.LeftSide)]
    [InlineData(PanelAnchor.RightSide)]
    public void Island_on_a_side_grows_out_of_that_side_and_opens_downward(PanelAnchor side) => Run(() =>
    {
        IslandSettings settings = IslandSettings.Default with
        {
            Shape = IslandShape.Attached, CornerRadiusDip = 10,
            Defaults = IslandSettings.Default.Defaults with { Anchor = side },
        };
        using WindowCoordinator windows = Show(settings, new WallpaperHub(), out IslandHost host);
        IslandWindow window = CardPageTests.Window(host);
        PixelRect small = OverlayWindow.GetVisibleBounds(host.Handle)!.Value;
        Assert.True(host.TrySetExpanded(true));
        PixelRect card = OverlayWindow.GetVisibleBounds(host.Handle)!.Value;
        bool left = side == PanelAnchor.LeftSide;
        PixelRect work = Screen().Work;
        Assert.All(new[] { small, card }, r => Assert.Equal(left ? work.Left : work.Right, left ? r.Left : r.Right));
        Assert.True(card.Width > small.Width);
        Assert.True(card.Top <= small.Top && card.Bottom >= small.Bottom);
        Assert.Equal(left ? new CornerRadius(0, 10, 10, 0) : new CornerRadius(10, 0, 0, 10), window.Shape.CornerRadius);
    });

    [Fact]
    public void Frosted_surface_follows_the_wallpaper_and_the_switch() => Run(() =>
    {
        string path = Save(Colors.Crimson);
        int reads = 0;
        var wallpaper = new WallpaperHub(() =>
        {
            reads++;
            return new WallpaperLayout([(Screen().Bounds, path)], WallpaperPosition.Fill, 0);
        });
        using WindowCoordinator windows = Show(IslandSettings.Default, wallpaper, out IslandHost host);
        wallpaper.Changed += windows.RefreshBackdrop;
        IslandWindow window = CardPageTests.Window(host);
        Assert.False(window.IsFrosted);
        Assert.Equal(0, reads);

        Finish(wallpaper.ApplyAsync(true));
        Assert.Equal(!SystemParameters.HighContrast, window.IsFrosted);
        Assert.Equal(1, reads);
        ImageSource? red = wallpaper.Behind(new PixelRect(100, 0, 500, 200), Dark);
        Assert.Same(red, wallpaper.Behind(new PixelRect(100, 0, 500, 200), Dark)); // Worked out once.
        Assert.True(Middle(red!) is var r && r.R > r.B + 20);
        Assert.Null(wallpaper.Behind(new PixelRect(-500, 0, 100, 200), Dark)); // On a display that just arrived.

        Assert.True(host.TrySetExpanded(true));
        Assert.Equal(!SystemParameters.HighContrast, window.IsFrosted);
        Assert.Equal(1, reads);

        path = Save(Colors.RoyalBlue);
        Finish(wallpaper.RefreshAsync());
        Assert.True(Middle(wallpaper.Behind(new PixelRect(100, 0, 500, 200), Dark)!) is var b && b.B > b.R + 20);

        path = Path.Combine(_folder, "missing.png"); // Then the plain background colour counts.
        Finish(wallpaper.RefreshAsync());
        Assert.NotNull(wallpaper.Behind(new PixelRect(100, 0, 500, 200), Dark));

        Finish(wallpaper.ApplyAsync(false));
        Assert.False(window.IsFrosted);
        Finish(wallpaper.RefreshAsync());
        Assert.Equal(3, reads); // Off means nothing is read.
    });

    /// <summary>The field itself is limited in the Core tests. This checks the theme's colours against those limits.</summary>
    [Fact]
    public void Theme_colours_stay_readable_on_the_strongest_frost()
    {
        foreach ((Palette palette, Rgb field) in new[] { (Theme.Dark, Grey(Frost.Brightest, false)), (Theme.Light, Grey(Frost.Dimmest, true)) })
        {
            bool dark = palette == Theme.Dark;
            ResourceDictionary glass = Glass.Colours(dark);
            Rgb block = Over((SolidColorBrush)glass["Island.Tile"], field);
            Color secondary = ((SolidColorBrush)glass["Island.Secondary"]).Color;
            foreach (Color text in new[] { palette.Text, secondary, palette.Active, palette.Good, palette.Waiting, palette.Failure })
            {
                var colour = new Rgb(text.R, text.G, text.B);
                Assert.True(Rgb.Contrast(colour, field) >= 4.5, $"{text} on the field: {Rgb.Contrast(colour, field):0.00}");
                Assert.True(Rgb.Contrast(colour, block) >= 4.5, $"{text} on a block: {Rgb.Contrast(colour, block):0.00}");
            }

            foreach (Color part in palette.Flow)
            {
                Assert.True(Rgb.Contrast(new Rgb(part.R, part.G, part.B), field) >= 3, $"{part} in the wave: {Rgb.Contrast(new Rgb(part.R, part.G, part.B), field):0.00}");
            }

            Rgb button = Over((SolidColorBrush)glass["Island.Fill"], field);
            Assert.True(Rgb.Contrast(new Rgb(palette.Text.R, palette.Text.G, palette.Text.B), button) >= 4.5);
        }
    }

    [Fact]
    public void Black_colours_are_readable()
    {
        Palette p = Theme.Black;
        Assert.Equal(Colors.Black, p.Surface);
        foreach (Color back in new[] { p.Surface, p.Tile, p.TileHover, p.Fill, p.FillPressed })
        {
            foreach (Color text in new[] { p.Text, p.Secondary, p.Active, p.Good, p.Waiting, p.Failure })
            {
                Assert.True(Contrast(text, back) >= 4.5, $"{text} on {back}: {Contrast(text, back):0.00}");
            }

            Assert.All(p.Flow.Append(p.Edge), c => Assert.True(Contrast(c, back) >= 3, $"{c} on {back}: {Contrast(c, back):0.00}"));
        }

        Assert.True(Contrast(p.Active, p.ActiveTint) >= 3 && Contrast(p.Waiting, p.WaitingTint) >= 4.5 && Contrast(p.Failure, p.FailureTint) >= 3);

        static double Contrast(Color a, Color b) => Rgb.Contrast(new Rgb(a.R, a.G, a.B), new Rgb(b.R, b.G, b.B));
    }

    [Fact]
    public void Black_island_has_a_line_around_it_only_while_open_and_ignores_the_theme() => Run(() =>
    {
        IslandSettings black = IslandSettings.Default with { Surface = IslandSurface.Black, Theme = IslandTheme.Light };
        using WindowCoordinator windows = Show(black, new WallpaperHub(), out IslandHost host);
        IslandWindow window = CardPageTests.Window(host);
        Theme.Publish(window.Resources, Theme.Light);
        if (SystemParameters.HighContrast)
        {
            Assert.False(window.IsBlack); // The user's own colours win.
            return;
        }

        Assert.True(window.IsBlack);
        Assert.Equal((Colors.Black, Colors.Black), (Colour(window.Shape.Background), Colour(window.Shape.BorderBrush)));
        Assert.Equal(Theme.Black.Text, Colour(window.Summary.Foreground)); // Dark text of the light theme would vanish.
        Assert.True(host.TrySetExpanded(true));
        Assert.Equal((Colors.Black, Color.FromArgb(0x14, 255, 255, 255)), (Colour(window.Shape.Background), Colour(window.Shape.BorderBrush)));
        Assert.True(host.TrySetExpanded(false));
        Assert.Equal(Colors.Black, Colour(window.Shape.BorderBrush));

        windows.Apply(new Topology(2, [Screen()]), IslandSettings.Default);
        Assert.False(window.IsBlack);
        Assert.Equal(Theme.Light.Surface, Colour(window.Shape.Background));
        Assert.Equal(Theme.Light.Text, Colour(window.Summary.Foreground));

        static Color Colour(Brush brush) => ((SolidColorBrush)brush).Color;
    });

    [Fact]
    public void Title_bars_match_the_theme() => Run(() =>
    {
        var window = new Window();
        Theme.Publish(window.Resources, Theme.Dark);
        Theme.FollowTitleBar(window);
        Assert.Equal(!SystemParameters.HighContrast, Theme.WantsDarkTitleBar(window));
        new WindowInteropHelper(window).EnsureHandle();
        Theme.Publish(window.Resources, Theme.Light);
        Assert.False(Theme.WantsDarkTitleBar(window));
        window.Close();
    });

    internal static WindowCoordinator Show(IslandSettings settings, WallpaperHub wallpaper, out IslandHost host)
    {
        var tasks = new TaskHub(TimeProvider.System, Dispatcher.CurrentDispatcher);
        var windows = new WindowCoordinator(IslandFeeds.Create(tasks, wallpaper: wallpaper));
        windows.SetReliable(true);
        windows.Apply(new Topology(1, [Screen()]), settings with { Motion = MotionMode.Off });
        host = windows.Hosts.Single();
        return windows;
    }

    private static readonly SurfaceId Id = new(Guid.NewGuid());

    private static Surface Screen() => new(
        Id, null, new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1080), 96, true, false, false, null);

    private string Save(Color colour)
    {
        var pixels = new byte[32 * 18 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (colour.B, colour.G, colour.R, 255);
        }

        string path = Path.Combine(_folder, $"{Guid.NewGuid():N}.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(32, 18, 96, 96, PixelFormats.Bgra32, null, pixels, 32 * 4)));
        using FileStream file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    private static Rgb Middle(ImageSource image)
    {
        var pixel = new byte[4];
        ((BitmapSource)image).CopyPixels(new Int32Rect(Frost.Width / 2, Frost.Height / 2, 1, 1), pixel, 4, 0);
        return new Rgb(pixel[2], pixel[1], pixel[0]);
    }

    /// <summary>The first grey that is at least, or the last that is at most, this bright.</summary>
    private static Rgb Grey(double luminance, bool atLeast)
    {
        Rgb[] greys = [.. Enumerable.Range(0, 256).Select(v => new Rgb((byte)v, (byte)v, (byte)v))];
        return atLeast ? greys.First(g => g.Luminance >= luminance) : greys.Last(g => g.Luminance <= luminance);
    }

    private static Rgb Over(SolidColorBrush veil, Rgb below)
    {
        double share = veil.Color.A / 255.0;
        byte Mix(byte from, byte to) => (byte)Math.Round(from + (to - from) * share);
        return new Rgb(Mix(below.R, veil.Color.R), Mix(below.G, veil.Color.G), Mix(below.B, veil.Color.B));
    }

    private static void Finish(Task work)
    {
        while (!work.IsCompleted)
        {
            Wait();
        }

        work.GetAwaiter().GetResult();
    }

    private static void Wait() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    internal static void Run(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            failure = Record.Exception(test);
            Dispatcher.CurrentDispatcher.InvokeShutdown();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new InvalidOperationException(failure.Message, failure);
        }
    }
}
