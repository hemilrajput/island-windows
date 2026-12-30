using Island.Core.Geometry;

namespace Island.Core.Capture;

public enum CaptureKind { Picture, Color }

/// <summary>Where the user is pointing on one screen, by pointer or by keys, and the area they have marked.</summary>
public sealed class ScreenPick(int width, int height)
{
    /// <summary>A shorter movement counts as a click, which means the whole screen.</summary>
    public const int SmallestDrag = 4;

    private (int X, int Y)? _start;

    public int X { get; private set; } = width / 2;

    public int Y { get; private set; } = height / 2;

    public bool IsMarking => _start is not null;

    /// <summary>Includes the pixels under both corners. Null while nothing is marked.</summary>
    public PixelRect? Marked => _start is { } s && (Math.Abs(X - s.X) >= SmallestDrag || Math.Abs(Y - s.Y) >= SmallestDrag)
        ? new PixelRect(Math.Min(X, s.X), Math.Min(Y, s.Y), Math.Max(X, s.X) + 1, Math.Max(Y, s.Y) + 1) : null;

    public PixelRect Result => Marked ?? new PixelRect(0, 0, width, height);

    public void MoveTo(int x, int y) => (X, Y) = (Math.Clamp(x, 0, width - 1), Math.Clamp(y, 0, height - 1));

    public void MoveBy(int x, int y) => MoveTo(X + x, Y + y);

    public void Start() => _start ??= (X, Y);

    /// <summary>Drops the marked area. False means there was none, so the whole action should end.</summary>
    public bool Undo()
    {
        bool marking = IsMarking;
        _start = null;
        return marking;
    }
}
