namespace Island.Core.Presentation;

/// <summary>
/// How the island changes shape: like a spring that goes a hair too far and settles. Time and distance both run from
/// 0 to 1.
/// </summary>
public static class Spring
{
    // A share of the damping that would stop it without any bounce, and how fast it swings.
    private const double Damping = 0.8, Speed = 8;

    private static readonly double Swing = Speed * Math.Sqrt(1 - Damping * Damping);

    /// <summary>The largest part of the way it goes too far: about 1.5%.</summary>
    public static double Overshoot { get; } = At(Math.PI / Swing) - 1;

    public static double At(double time) => time <= 0 ? 0 : time >= 1 ? 1 : Raw(time) / Raw(1); // Ends exactly at 1.

    private static double Raw(double t) =>
        1 - Math.Exp(-Damping * Speed * t) * (Math.Cos(Swing * t) + Damping * Speed / Swing * Math.Sin(Swing * t));
}
