using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Island.Core.Geometry;
using Island.Core.Looks;
using Island.Core.Presentation;
using Island.Windows.Displays;

namespace Island.Desktop;

/// <summary>
/// The frosted look. It reads the wallpaper once and again only when Windows reports a change, so nothing runs in
/// between. It never captures the screen. Dispatcher-owned.
/// </summary>
internal sealed class WallpaperHub(Func<WallpaperLayout?>? read = null)
{
    private const int DecodedWidth = 640;
    private const long LargestFile = 200 * 1024 * 1024;

    private readonly Dictionary<(PixelRect Area, Rgb Surface), ImageSource?> _known = [];
    private readonly Func<WallpaperLayout?> _read = read ?? DesktopWallpaper.Read;
    private Desk? _desk;
    private int _session;

    /// <summary>A small copy of the picture, with the size of the real one.</summary>
    private sealed record Picture(byte[] Pixels, int Width, int Height, int FullWidth, int FullHeight);

    private sealed record Desk(IReadOnlyList<(PixelRect Screen, Picture? Picture)> Screens, WallpaperPosition Position, Rgb Plain);

    public event Action? Changed;

    public bool IsEnabled { get; private set; }

    public Task ApplyAsync(bool enabled)
    {
        if (IsEnabled == enabled)
        {
            return Task.CompletedTask;
        }

        IsEnabled = enabled;
        _session++;
        if (enabled)
        {
            return RefreshAsync();
        }

        Set(null);
        return Task.CompletedTask;
    }

    /// <summary>Call when the wallpaper or the displays changed.</summary>
    public async Task RefreshAsync()
    {
        if (!IsEnabled)
        {
            return;
        }

        int session = ++_session;
        Desk? desk = await Task.Run(Load);
        if (session == _session)
        {
            Set(desk);
        }
    }

    /// <summary>What to draw behind an island in this area of the screen. Null means the plain surface.</summary>
    public ImageSource? Behind(PixelRect area, Rgb surface)
    {
        if (_desk is not { Screens.Count: > 0 } desk)
        {
            return null;
        }

        if (!_known.TryGetValue((area, surface), out ImageSource? image))
        {
            if (_known.Count >= 32) // Old places of islands that moved.
            {
                _known.Clear();
            }

            _known[(area, surface)] = image = Draw(desk, area, surface);
        }

        return image;
    }

    private static BitmapSource? Draw(Desk desk, PixelRect area, Rgb surface)
    {
        (PixelRect screen, Picture? picture) = desk.Screens.FirstOrDefault(
            s => s.Screen.Left <= area.Left && area.Right <= s.Screen.Right && s.Screen.Top <= area.Top && area.Bottom <= s.Screen.Bottom);
        if (!screen.IsValid)
        {
            return null; // The displays changed since the last reading.
        }

        if (desk.Position == WallpaperPosition.Span)
        {
            screen = new PixelRect(
                desk.Screens.Min(s => s.Screen.Left), desk.Screens.Min(s => s.Screen.Top),
                desk.Screens.Max(s => s.Screen.Right), desk.Screens.Max(s => s.Screen.Bottom));
        }

        PictureRect? piece = null;
        if (picture is { } p && WallpaperFit.Behind(area, screen, p.FullWidth, p.FullHeight, desk.Position) is { } full)
        {
            double x = (double)p.Width / p.FullWidth, y = (double)p.Height / p.FullHeight;
            piece = new PictureRect(full.X * x, full.Y * y, full.Width * x, full.Height * y);
        }

        if (Frost.Create(picture?.Pixels ?? [], picture?.Width ?? 0, picture?.Height ?? 0, piece, desk.Plain, surface) is not { } pixels)
        {
            return null;
        }

        var image = BitmapSource.Create(Frost.Width, Frost.Height, 96, 96, PixelFormats.Bgra32, null, pixels, Frost.Width * 4);
        image.Freeze();
        return image;
    }

    private Desk? Load()
    {
        if (_read() is not { } layout)
        {
            return null;
        }

        var pictures = new Dictionary<string, Picture?>(StringComparer.OrdinalIgnoreCase); // Displays often share one.
        foreach ((_, string path) in layout.Pictures)
        {
            if (!pictures.ContainsKey(path))
            {
                pictures[path] = Decode(path);
            }
        }

        int c = layout.BackgroundRgb;
        return new Desk(
            [.. layout.Pictures.Select(p => (p.Screen, pictures[p.Path]))], layout.Position,
            new Rgb((byte)(c >> 16), (byte)(c >> 8), (byte)c));
    }

    private static Picture? Decode(string path)
    {
        try
        {
            using FileStream file = File.OpenRead(path);
            if (file.Length > LargestFile)
            {
                return null;
            }

            BitmapFrame full = BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            (int width, int height) = (full.PixelWidth, full.PixelHeight);
            file.Position = 0;
            var small = new BitmapImage();
            small.BeginInit();
            small.CacheOption = BitmapCacheOption.OnLoad;
            small.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            small.DecodePixelWidth = Math.Min(DecodedWidth, width);
            small.StreamSource = file;
            small.EndInit();
            var plain = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[plain.PixelWidth * plain.PixelHeight * 4];
            plain.CopyPixels(pixels, plain.PixelWidth * 4, 0);
            return new Picture(pixels, plain.PixelWidth, plain.PixelHeight, width, height);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException
            or ArgumentException or OverflowException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null; // The island then takes the background colour.
        }
    }

    private void Set(Desk? desk)
    {
        _known.Clear();
        _desk = desk;
        Changed?.Invoke();
    }
}
