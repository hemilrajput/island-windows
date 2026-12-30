using Island.Core.Geometry;
using Island.Core.Presentation;

namespace Island.Core.Capture;

/// <summary>Part of a screen, in memory only. Four bytes per pixel, top row first: blue, green, red, unused.</summary>
public sealed class ScreenPicture
{
    public ScreenPicture(int width, int height, byte[] pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (pixels.Length != (long)width * height * 4)
        {
            throw new ArgumentException("The pixels do not match the size.", nameof(pixels));
        }

        (Width, Height, Pixels) = (width, height, pixels);
    }

    public int Width { get; }

    public int Height { get; }

    public ReadOnlyMemory<byte> Pixels { get; }

    public PixelRect Whole => new(0, 0, Width, Height);

    public Rgb this[int x, int y]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(x);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
            ArgumentOutOfRangeException.ThrowIfNegative(y);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
            ReadOnlySpan<byte> pixel = Pixels.Span.Slice((y * Width + x) * 4, 4);
            return new Rgb(pixel[2], pixel[1], pixel[0]);
        }
    }

    /// <summary>A copy of one part. The rest of the screen can then be let go.</summary>
    public ScreenPicture Crop(PixelRect area)
    {
        if (!area.IsValid || !Whole.Contains(area))
        {
            throw new ArgumentOutOfRangeException(nameof(area), "The area must lie inside the picture.");
        }

        int width = (int)area.Width, height = (int)area.Height;
        var part = new byte[width * height * 4];
        for (int row = 0; row < height; row++)
        {
            Pixels.Span.Slice(((area.Top + row) * Width + area.Left) * 4, width * 4).CopyTo(part.AsSpan(row * width * 4));
        }

        return new ScreenPicture(width, height, part);
    }
}
