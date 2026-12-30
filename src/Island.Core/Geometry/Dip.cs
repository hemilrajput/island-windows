namespace Island.Core.Geometry;

/// <summary>A device-independent length (1/96 inch). Never mix with physical pixels.</summary>
public readonly record struct Dip(int Value)
{
    public const int BaseDpi = 96;

    /// <summary>Converts to physical pixels, rounding exact halves away from zero.</summary>
    public long ToPixels(int dpi)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        long scaled = (long)Value * dpi;
        long magnitude = (2 * Math.Abs(scaled) + BaseDpi) / (2 * BaseDpi);
        return scaled < 0 ? -magnitude : magnitude;
    }
}
