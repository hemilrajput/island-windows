using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Island.Core.Capture;
using Island.Core.Displays;
using Island.Core.Geometry;

namespace Island.Desktop;

/// <summary><see cref="Color"/> is set only after picking a colour.</summary>
internal sealed record CaptureResult(CaptureKind Kind, SurfaceId Surface, bool Succeeded, string? Color = null);

/// <summary>Takes one still picture of every display when asked, and keeps only the part the user chooses.</summary>
internal sealed class CaptureHub(Func<PixelRect, ScreenPicture?> read, Func<DataObject, bool> copy, string folder, TimeProvider time) : IDisposable
{
    private readonly List<CaptureWindow> _windows = [];

    public event Action<CaptureResult>? Finished;

    /// <summary>Runs the reading while nothing of Island covers the screen.</summary>
    public Action<Action> WithoutIslands { get; init; } = action => action();

    /// <summary>False in tests, which must not take the keyboard.</summary>
    public bool TakesFocus { get; init; } = true;

    public bool IsOpen => _windows.Count > 0;

    internal IReadOnlyList<CaptureWindow> Windows => _windows;

    /// <summary>A second request closes what the first one opened.</summary>
    public void Toggle(CaptureKind kind, Topology topology, SurfaceId? pointed)
    {
        if (IsOpen)
        {
            Close();
            return;
        }

        var pictures = new List<(Surface Surface, ScreenPicture Picture)>();
        WithoutIslands(() =>
        {
            foreach (Surface surface in topology.Screens)
            {
                if (read(surface.Bounds) is { } picture)
                {
                    pictures.Add((surface, picture));
                }
            }
        });
        if (pictures.Count == 0)
        {
            if (topology.Screens.Count > 0)
            {
                Finished?.Invoke(new CaptureResult(kind, pointed ?? topology.Screens[0].Id, false));
            }

            return;
        }

        foreach ((Surface surface, ScreenPicture picture) in pictures)
        {
            var window = new CaptureWindow(kind, surface, picture);
            window.Chosen += w => OnChosen(kind, w);
            window.Cancelled += Close;
            window.Deactivated += OnDeactivated;
            _windows.Add(window);
        }

        _windows.ForEach(w => w.Open(TakesFocus));
        if (TakesFocus)
        {
            (_windows.FirstOrDefault(w => w.SurfaceId == pointed) ?? _windows[0]).TakeKeys();
        }
    }

    public void Close()
    {
        CaptureWindow[] open = [.. _windows];
        _windows.Clear(); // First, because closing a window also deactivates it.
        foreach (CaptureWindow window in open)
        {
            window.Close();
        }
    }

    public void Dispose() => Close();

    /// <summary>Switching to another app ends it, so a still picture never stays on top of the desktop.</summary>
    private void OnDeactivated(object? sender, EventArgs e) => ((DispatcherObject)sender!).Dispatcher.BeginInvoke(() =>
    {
        if (IsOpen && !_windows.Any(w => w.IsActive))
        {
            Close();
        }
    });

    private async void OnChosen(CaptureKind kind, CaptureWindow window)
    {
        ScreenPick pick = window.Pick;
        ScreenPicture picture = window.Picture;
        PixelRect area = pick.Result;
        Close();
        if (kind == CaptureKind.Color)
        {
            string text = ColorText.Hex(picture[pick.X, pick.Y]);
            var data = new DataObject();
            data.SetText(text, TextDataFormat.UnicodeText);
            Finished?.Invoke(new CaptureResult(kind, window.SurfaceId, copy(data), text));
            return;
        }

        byte[]? png = null;
        DateTimeOffset taken = time.GetLocalNow();
        bool saved = await Task.Run(() =>
        {
            try
            {
                png = Encode(picture.Crop(area));
                Save(png, taken);
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return false;
            }
        });
        if (png is not null)
        {
            _ = copy(ClipData.FromPicture(png)); // The file is what counts. A busy clipboard is not a failure.
        }

        Finished?.Invoke(new CaptureResult(kind, window.SurfaceId, saved));
    }

    private void Save(byte[] png, DateTimeOffset taken)
    {
        _ = Directory.CreateDirectory(folder);
        for (int attempt = 1; ; attempt++)
        {
            string path = Path.Combine(folder, CaptureName.For(taken, attempt, "png"));
            try
            {
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write); // Never replaces a file.
                file.Write(png);
                return;
            }
            catch (IOException) when (attempt < 100 && File.Exists(path))
            {
            }
        }
    }

    private static byte[] Encode(ScreenPicture picture)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(CaptureWindow.ToImage(picture)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
