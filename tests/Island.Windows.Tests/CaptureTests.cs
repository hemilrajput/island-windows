using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Capture;
using Island.Core.Displays;
using Island.Core.Geometry;
using Island.Core.Presentation;
using Island.Core.Settings;
using Island.Desktop;
using Island.Windows.Windowing;

namespace Island.Windows.Tests;

/// <summary>Never reads the real screen or writes the real clipboard. Every picture is made up.</summary>
[Collection("Windows")]
public sealed partial class CaptureTests : IDisposable
{
    private static readonly Rgb Red = new(200, 30, 40), Blue = new(20, 60, 220);
    private readonly string _folder = Directory.CreateTempSubdirectory("IslandTests-").FullName;
    private readonly List<DataObject> _copied = [];
    private readonly List<CaptureResult> _results = [];

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Reader_copies_the_asked_part_with_the_right_colours() => Run(() =>
    {
        nint dc = CreateCompatibleDC(0), screen = GetDC(0), bitmap = CreateCompatibleBitmap(screen, 40, 30);
        _ = ReleaseDC(0, screen);
        nint old = SelectObject(dc, bitmap);
        try
        {
            _ = SetPixel(dc, 12, 7, 200 | 30 << 8 | 40 << 16); // GDI keeps red in the lowest byte.
            ScreenPicture picture = ScreenReader.Read(dc, new PixelRect(10, 5, 25, 20))!;
            Assert.Equal((15, 15), (picture.Width, picture.Height));
            Assert.Equal(Red, picture[2, 2]);
            Assert.Equal(new Rgb(0, 0, 0), picture[2, 3]);
        }
        finally
        {
            _ = SelectObject(dc, old);
            _ = DeleteObject(bitmap);
            _ = DeleteDC(dc);
        }
    });

    [Fact]
    public void Marked_area_is_saved_and_copied_and_never_replaces_a_file() => Run(() =>
    {
        string pictures = Path.Combine(_folder, "Pictures", "Island");
        using CaptureHub hub = Create(pictures);
        for (int round = 1; round <= 2; round++)
        {
            hub.Toggle(CaptureKind.Picture, Screens(1), null);
            CaptureWindow window = Assert.Single(hub.Windows);
            window.Pick.MoveTo(90, 50); // Two red columns, then blue.
            window.Press();
            window.Pick.MoveTo(109, 59);
            window.Release();
            Assert.False(hub.IsOpen);
            WaitFor(() => _results.Count == round);
            Assert.True(_results[^1] is { Kind: CaptureKind.Picture, Succeeded: true });
        }

        string[] files = [.. Directory.GetFiles(pictures).Order()];
        Assert.Equal(["Island 2026-03-04 05.06.07 (2).png", "Island 2026-03-04 05.06.07.png"], files.Select(Path.GetFileName));
        BitmapSource saved = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(files[0])), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.Equal((20, 10), (saved.PixelWidth, saved.PixelHeight));
        Assert.Equal((Red, Blue), (At(saved, 9, 0), At(saved, 10, 9)));
        Assert.Equal(2, _copied.Count);
        Assert.True(_copied[0].GetDataPresent("PNG") && _copied[0].GetDataPresent(DataFormats.Bitmap));
    });

    [Fact]
    public void Picked_colour_is_copied_and_nothing_is_saved() => Run(() =>
    {
        using CaptureHub hub = Create(_folder);
        hub.Toggle(CaptureKind.Color, Screens(1), null);
        CaptureWindow window = Assert.Single(hub.Windows);
        window.Pick.MoveTo(99, 10);
        Assert.True(window.OnKey(Key.Right));
        Assert.StartsWith("#143CDC", window.Label);
        Assert.True(window.OnKey(Key.Enter));
        Assert.Equal(new CaptureResult(CaptureKind.Color, window.SurfaceId, true, "#143CDC"), Assert.Single(_results));
        Assert.Equal("#143CDC", Assert.Single(_copied).GetText());
        Assert.Empty(Directory.GetFiles(_folder));
    });

    [Fact]
    public void Escape_drops_the_area_then_ends_and_the_same_shortcut_closes_every_display() => Run(() =>
    {
        using CaptureHub hub = Create(_folder);
        hub.Toggle(CaptureKind.Picture, Screens(2), null);
        Assert.Equal(2, hub.Windows.Count);
        CaptureWindow window = hub.Windows[1];
        Assert.StartsWith("Drag", window.Label);
        window.OnKey(Key.Enter);
        window.OnKey(Key.Right, far: true);
        Assert.Equal("21 × 1", window.Label);
        window.OnKey(Key.Escape);
        window.Release(); // The button that was down when Esc was pressed.
        Assert.True(hub.IsOpen);
        window.OnKey(Key.Escape);
        Assert.False(hub.IsOpen);

        hub.Toggle(CaptureKind.Picture, Screens(2), null);
        hub.Toggle(CaptureKind.Picture, Screens(2), null);
        Assert.False(hub.IsOpen);
        Assert.Empty(_results);
        Assert.Empty(_copied);
        Assert.Empty(Directory.GetFiles(_folder));
    });

    [Fact]
    public void Failure_is_reported_and_keeps_the_picture_on_the_clipboard() => Run(() =>
    {
        string blocked = Path.Combine(_folder, "file");
        File.WriteAllText(blocked, "");
        using (CaptureHub hub = Create(blocked)) // A file where the folder should be.
        {
            hub.Toggle(CaptureKind.Picture, Screens(1), null);
            hub.Windows[0].OnKey(Key.Enter);
            hub.Windows[0].OnKey(Key.Enter);
            WaitFor(() => _results.Count == 1);
            Assert.False(_results[0].Succeeded);
            Assert.Single(_copied);
        }

        using CaptureHub refused = Create(_folder, _ => null);
        refused.Toggle(CaptureKind.Picture, Screens(1), null);
        Assert.False(refused.IsOpen);
        Assert.False(_results[1].Succeeded);
    });

    [Fact]
    public void Islands_are_off_the_screen_only_while_it_is_read() => Run(() =>
    {
        using WindowCoordinator windows = LookTests.Show(IslandSettings.Default, new WallpaperHub(), out IslandHost host);
        Assert.False(IsCloaked(host.Handle));
        bool during = false;
        windows.WithoutIslands(() => during = IsCloaked(host.Handle));
        Assert.True(during);
        Assert.False(IsCloaked(host.Handle));
        Assert.Throws<InvalidOperationException>(() => windows.WithoutIslands(() => throw new InvalidOperationException()));
        Assert.False(IsCloaked(host.Handle));
        Assert.True(host.IsShown);
    });

    private CaptureHub Create(string folder, Func<PixelRect, ScreenPicture?>? read = null)
    {
        var hub = new CaptureHub(read ?? HalfRed, data => { _copied.Add(data); return true; }, folder, new Clock()) { TakesFocus = false };
        hub.Finished += _results.Add;
        return hub;
    }

    /// <summary>Red up to column 100, then blue.</summary>
    private static ScreenPicture HalfRed(PixelRect area)
    {
        int width = (int)area.Width, height = (int)area.Height;
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            Rgb c = i % width < 100 ? Red : Blue;
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2]) = (c.B, c.G, c.R);
        }

        return new ScreenPicture(width, height, pixels);
    }

    private static Topology Screens(int count) => new(1, [.. Enumerable.Range(0, count).Select(i =>
    {
        var bounds = new PixelRect(i * 200, 0, i * 200 + 200, 120);
        return new Surface(new SurfaceId(Guid.NewGuid()), null, bounds, bounds, 96, i == 0, false, false);
    })]);

    private static Rgb At(BitmapSource image, int x, int y)
    {
        var pixel = new byte[4];
        new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return new Rgb(pixel[2], pixel[1], pixel[0]);
    }

    private static void WaitFor(Func<bool> done)
    {
        DateTime limit = DateTime.UtcNow.AddSeconds(10);
        while (!done() && DateTime.UtcNow < limit)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        }

        Assert.True(done());
    }

    private static void Run(Action test) => LookTests.Run(test);

    private static bool IsCloaked(nint hwnd)
    {
        Assert.Equal(0, DwmGetWindowAttribute(hwnd, 14, out int cloaked, sizeof(int)));
        return cloaked != 0;
    }

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(nint window, uint attribute, out int value, int size);

    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleBitmap(nint dc, int width, int height);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint item);

    [LibraryImport("gdi32.dll")]
    private static partial uint SetPixel(nint dc, int x, int y, int colour);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);
}
