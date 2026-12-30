namespace Island.Core.Geometry;

/// <summary>
/// Physical-pixel rectangle in signed virtual desktop coordinates. Right and bottom are exclusive.
/// </summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public long Width => (long)Right - Left;

    public long Height => (long)Bottom - Top;

    public bool IsValid => Right > Left && Bottom > Top;

    public bool Contains(PixelRect other) =>
        other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;
}
