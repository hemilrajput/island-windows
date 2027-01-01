using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Pc;
using Island.Core.Settings;
using Island.Core.Taskbar;
using Island.Desktop;
using Island.Windows.Shell;
using Island.Windows.Windowing;

namespace Island.Windows.Tests;

/// <summary>Island's own taskbar with made-up apps. No real app is started, moved or closed.</summary>
[Collection("Windows")]
public class OwnTaskbarTests
{
    [Fact]
    public void Bar_lies_exactly_over_the_one_of_windows_and_goes_with_it() => CardPageTests.Run(() =>
    {
        using var desk = new Bars();
        Assert.Empty(desk.Own.Bars); // Off.
        desk.Apply(s => s with { OwnTaskbar = true });
        BarWindow bar = Assert.Single(desk.Own.Bars);
        Assert.Equal(desk.Strip, OverlayWindow.GetBounds(bar.Handle));
        Assert.True(bar.IsVisible && !bar.IsActive && bar.Topmost == false);
        Assert.Equal(3, bar.Apps.Count());
        Assert.Equal([desk.Strip], desk.Covered);
        desk.Own.SetVisible(true, new HashSet<SurfaceId> { desk.Screen.Id }); // Something is full screen.
        Assert.Empty(desk.Own.Bars);
        Assert.Empty(desk.Covered);
        desk.Own.SetVisible(true, new HashSet<SurfaceId>());
        Assert.Single(desk.Own.Bars);
        Assert.Single(desk.Covered);
        desk.Own.ShowWindowsTaskbar();
        Assert.Empty(desk.Own.Bars);
        Assert.Empty(desk.Covered);
    });

    [Fact]
    public void Free_part_for_the_island_lies_beside_the_parts_of_the_bar() => CardPageTests.Run(() =>
    {
        using var desk = new Bars();
        desk.Apply(s => s with { OwnTaskbar = true });
        var windows = new TaskbarLayout([desk.Strip], [desk.Strip]); // Theirs is full, but covered.
        TaskbarRoom room = TaskbarPolicy.FindRoom(desk.Screen, desk.Own.Layout(windows))!;
        Assert.True(room is { AtEnd: true, HasClock: true });
        Assert.Equal((desk.Own.Bars.Single().Taken[0].Right, desk.Own.Bars.Single().Taken[1].Left), (room.Area.Left, room.Area.Right));
        Assert.True(TaskbarPolicy.OnTaskbar(room, desk.Screen.Dpi, PanelSpec.Compact with { Width = new Dip(240), Height = new Dip(40) })!.Value.Width >= new Dip(240).ToPixels(desk.Screen.Dpi)); // A banner fits.
        desk.Apply(s => s with { OwnTaskbar = false });
        Assert.Null(TaskbarPolicy.FindRoom(desk.Screen, desk.Own.Layout(windows)));
    });

    [Fact]
    public void Picture_of_an_app_has_one_pixel_for_each_of_the_display() => CardPageTests.Run(() =>
    {
        var whole = BitmapSource.Create(96, 96, 96, 96, PixelFormats.Pbgra32, null, new byte[96 * 96 * 4], 96 * 4);
        var picture = new AppPicture(24);
        picture.Show(whole);
        foreach ((double scale, int pixels) in new[] { (1.0, 24), (1.25, 30), (1.5, 36), (1.75, 42), (2, 48) })
        {
            picture.Fit(scale);
            var source = Assert.IsAssignableFrom<BitmapSource>(picture.Source);
            Assert.Equal((pixels, pixels), (source.PixelWidth, source.PixelHeight));
            Assert.Equal(pixels, picture.Width * scale, 6);
        }

        using var desk = new Bars();
        desk.Apply(s => s with { OwnTaskbar = true });
        BarWindow bar = desk.Own.Bars.Single();
        double here = VisualTreeHelper.GetDpi(bar).DpiScaleX;
        foreach (AppButton button in bar.Apps)
        {
            Point at = button.Picture.TransformToAncestor(bar).Transform(default);
            Assert.Equal(Math.Round(at.X * here), at.X * here, 3); // Between two pixels it would blur.
            Assert.Equal(Math.Round(at.Y * here), at.Y * here, 3);
        }
    });

    [Fact]
    public void Every_part_fits_on_the_bar_also_after_a_text_grew() => CardPageTests.Run(() =>
    {
        using var desk = new Bars(width: 1280);
        desk.Apply(s => s with { OwnTaskbar = true });
        BarWindow bar = desk.Own.Bars.Single();
        foreach (int? battery in new int?[] { null, 7, 100 })
        {
            bar.Show(new PcStatus(battery, false, NetworkLink.Wireless), true);
            WritingTests.Wait(50);
            Assert.True(bar.Taken[1].Right < desk.Strip.Right && bar.Taken[0].Right < bar.Taken[1].Left);
            Rect clock = bar.Clock.TransformToAncestor(bar.ToolsPart).TransformBounds(new Rect(bar.Clock.DesiredSize));
            Assert.True(clock.Width > 40 && clock.Right <= bar.ToolsPart.ActualWidth);
        }
    });

    [Fact]
    public void Block_with_the_network_asks_for_the_controls_of_its_display() => CardPageTests.Run(() =>
    {
        using var desk = new Bars();
        desk.Apply(s => s with { OwnTaskbar = true });
        SurfaceId? asked = null;
        desk.Own.ControlsRequested += id => asked = id;
        Click(desk.Own.Bars.Single().State);
        Assert.Equal(desk.Screen.Id, asked);
    });

    [Fact]
    public void Click_starts_shows_or_puts_away() => CardPageTests.Run(() =>
    {
        using var desk = new Bars();
        desk.Apply(s => s with { OwnTaskbar = true });
        AppButton[] apps = [.. desk.Own.Bars.Single().Apps];
        Click(apps[2]); // Pinned.
        Click(apps[0]); // In front.
        desk.Windows = [desk.Windows[0] with { IsActive = false }, desk.Windows[1], desk.Windows[2]];
        desk.Own.Refresh();
        Click(apps[0]);
        Assert.Equal(["start notes", "minimize 11", "activate 11"], desk.Did);
        Assert.Same(apps[0], desk.Own.Bars.Single().Apps.First()); // The button stayed.

        Click(apps[1]); // Two windows, so someone has to choose.
        Assert.Equal(3, desk.Did.Count);
        Assert.True(desk.Own.Flyout!.IsVisible);
        Assert.True(OverlayWindow.GetBounds(desk.Own.Flyout.Handle)!.Value.Bottom < desk.Strip.Top);
        Click(desk.Own.Flyout.Buttons.First());
        Assert.Equal("activate 21", desk.Did[^1]);
        Assert.False(desk.Own.Flyout.IsVisible);
    });

    [Fact]
    public void Display_that_hides_names_gets_neither_titles_nor_pictures() => CardPageTests.Run(() =>
    {
        var other = new Window { Title = "secret plan", ShowActivated = false, ShowInTaskbar = false, Width = 200, Height = 120, Left = 300, Top = 300 };
        other.Show();
        long window = new System.Windows.Interop.WindowInteropHelper(other).Handle;
        foreach (bool details in new[] { true, false })
        {
            using var desk = new Bars(details) { Windows = [new(window, "mail", null), new(window + 1, "mail", null)] };
            desk.Apply(s => s with { OwnTaskbar = true });
            Click(desk.Own.Bars.Single().Apps.First());
            string words = string.Join('|', desk.Own.Flyout!.Buttons.Select(AutomationProperties.GetName));
            Assert.Equal(details, words.Contains("secret", StringComparison.Ordinal));
            Assert.Equal(details ? 1 : 0, desk.Own.Flyout.PictureCount);
            desk.Own.SetRedacted(true);
            Assert.False(desk.Own.Flyout.IsVisible);
        }

        other.Close();
    });

    [Fact]
    public void Bar_follows_apps_that_come_go_and_change_places() => CardPageTests.Run(() =>
    {
        using var desk = new Bars();
        desk.Apply(s => s with { OwnTaskbar = true });
        var random = new Random(7);
        for (int round = 0; round < 40; round++)
        {
            string[] listed = [.. Enumerable.Range(0, 12).Where(_ => random.Next(3) > 0).OrderBy(_ => random.Next()).Select(i => i % 3 == 0 ? $@"C:\p{i}.exe" : $"a{i}")];
            desk.Windows = [.. Enumerable.Range(0, 12).Where(_ => random.Next(2) > 0).Select(i => new BarWindowInfo(i + 1, i % 3 == 0 ? null : $"a{i}", $@"C:\p{i}.exe"))];
            desk.Own.SetReading(new TaskbarReading(new TaskbarLayout([desk.Strip], [desk.Strip]), [.. listed.Select(l => new ListedApp(l))], false));
            string[] shown = [.. desk.Own.Bars.Single().Apps.Select(a => a.App.Key)];
            Assert.Equal(listed, shown.Take(listed.Length));
            Assert.Equal(shown.Length, shown.Distinct().Count());
            Assert.Equal(desk.Windows.Count, desk.Own.Bars.Single().Apps.Sum(a => a.App.Windows.Count));
        }
    });

    [Fact]
    public void Path_of_a_program_is_found_from_the_name_windows_gives_it()
    {
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        Assert.Equal(system + @"\x.exe", ShellApps.PathFrom(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\x.exe"), ignoreCase: true);
        Assert.Equal(@"C:\t\x.exe", ShellApps.PathFrom(@"C:\t\x.exe"));
        Assert.Null(ShellApps.PathFrom("Some.App!Main"));
        Assert.Null(ShellApps.PathFrom(@"{00000000-0000-0000-0000-000000000001}\x.exe"));
    }

    [Fact]
    public void Windows_names_and_pictures_come_from_the_shell()
    {
        (string? name, _) = ShellApps.Describe("Microsoft.Windows.Explorer");
        Assert.False(string.IsNullOrEmpty(name));
        ShellPicture picture = ShellApps.ReadPicture("Microsoft.Windows.Explorer", null, 48)!;
        Assert.Equal((48, 48), (picture.Width, picture.Height));
        Assert.Contains(picture.Pixels.Where((_, i) => i % 4 == 3), a => a > 0);
        Assert.Contains(picture.Pixels.Where((_, i) => i % 4 == 3), a => a == 0); // Not a filled square.
        Assert.Null(ShellApps.ReadPicture("no such app", null, 48));
    }

    internal static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    internal sealed class Bars : IDisposable
    {
        public Bars(bool details = true, int width = 1920)
        {
            var probe = new Window { ShowActivated = false };
            int dpi = OverlayWindow.GetDpi(new System.Windows.Interop.WindowInteropHelper(probe).EnsureHandle());
            probe.Close();
            int P(int dip) => dip * dpi / 96;
            var identity = new DisplayIdentity("f", "m");
            Screen = new Surface(new SurfaceId(Guid.NewGuid()), null, new PixelRect(0, 0, P(width), P(500)), new PixelRect(0, 0, P(width), P(452)), dpi, true, false, false, identity);
            var id = new ProfileId(Guid.NewGuid());
            Settings = SettingsEditor.UpdateProfile(SettingsEditor.AddProfile(IslandSettings.Default, identity, id, "Laptop"), id,
                p => p with { Overrides = p.Overrides with { Privacy = details ? PrivacyLevel.Details : PrivacyLevel.Generic } }) with { Motion = MotionMode.Off, Surface = IslandSurface.Black };
            Strip = new PixelRect(0, P(452), P(width), P(500));
            Own = new OwnTaskbars(new PcHub(null, Dispatcher.CurrentDispatcher), TimeProvider.System, new BarSources(
                () => Windows, app => Face(app.Key), app => Did.Add($"start {app.Key}"), w => Did.Add($"activate {w}"), w => Did.Add($"minimize {w}"), w => Did.Add($"close {w}"), covered => Covered = covered));
            Own.SetReading(new TaskbarReading(new TaskbarLayout([Strip], [Strip]), [new("mail"), new("web"), new("notes")], true));
            Own.SetVisible(true, new HashSet<SurfaceId>());
            Apply(s => s);
        }

        public OwnTaskbars Own { get; }

        public Surface Screen { get; private set; }

        public PixelRect Strip { get; }

        public IslandSettings Settings { get; private set; }

        public List<string> Did { get; } = [];

        public IReadOnlyList<PixelRect> Covered { get; private set; } = [];

        public IReadOnlyList<BarWindowInfo> Windows { get; set; } = [new(11, "mail", null, IsActive: true), new(21, "web", null), new(22, "web", null)];

        public void Apply(Func<IslandSettings, IslandSettings> change)
        {
            Settings = change(Settings);
            Topology topology = DisplayPolicy.MatchProfiles(new Topology(1, [Screen with { Profile = null }]), Settings);
            Screen = topology.Screens[0];
            Own.Apply(topology, Settings);
            WritingTests.Wait(150); // Names and pictures arrive.
        }

        public void Dispose() => Own.Dispose();

        private static AppFace Face(string key)
        {
            Color colour = key switch { "mail" => Color.FromRgb(0x3B, 0x9D, 0xFF), "web" => Color.FromRgb(0xFF, 0x8A, 0x3D), "notes" => Color.FromRgb(0xF4, 0xC5, 0x42), _ => Color.FromRgb(0x9B, 0x7B, 0xFF) };
            var image = new DrawingImage(new GeometryDrawing(new SolidColorBrush(colour), new Pen(Brushes.White, 2), new RectangleGeometry(new Rect(2, 2, 28, 28), 8, 8)));
            image.Freeze();
            return new AppFace(char.ToUpperInvariant(key[0]) + key[1..], image, colour);
        }
    }
}
