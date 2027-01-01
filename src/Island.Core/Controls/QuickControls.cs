namespace Island.Core.Controls;

public sealed record VolumeState(int Percent, bool Muted);

public enum RadioKind { Wifi, Bluetooth }

/// <summary>Blocked means a hardware switch or a policy holds it off.</summary>
public enum RadioStatus { Missing, Off, On, Blocked }

public sealed record RadioStates(RadioStatus Wifi, RadioStatus Bluetooth)
{
    public static RadioStates None { get; } = new(RadioStatus.Missing, RadioStatus.Missing);

    public RadioStatus this[RadioKind kind] => kind == RadioKind.Wifi ? Wifi : Bluetooth;
}

public sealed record PowerPlan(Guid Id, string Name, bool Active)
{
    /// <summary>The plan after the active one, or null when there is nothing to choose.</summary>
    public static PowerPlan? Next(IReadOnlyList<PowerPlan> plans)
    {
        ArgumentNullException.ThrowIfNull(plans);
        int active = plans.ToList().FindIndex(p => p.Active);
        return plans.Count < 2 ? null : plans[(active + 1) % plans.Count];
    }
}

public enum PowerMode { Efficiency, Balanced, Performance }

/// <param name="Mode">Null when the maker of the PC added one that Island does not know.</param>
/// <param name="IsSaving">Energy saver is on, which holds the PC back whatever the mode.</param>
public sealed record PowerModeState(PowerMode? Mode, bool OnBattery, bool IsSaving)
{
    public string Describe() => $"{(OnBattery ? "On battery" : "Plugged in")}{(IsSaving ? " · Energy saver on" : string.Empty)}";
}

/// <summary>Windows pages for settings no app has a supported way to change.</summary>
public enum WindowsPage { Sound, NightLight, Focus, Networks, Bluetooth, FlightMode, Accessibility, Panel }

/// <summary>Monitors use their own range, which rarely matches 0 to 100.</summary>
public static class Levels
{
    public static int? ToPercent(uint minimum, uint current, uint maximum) =>
        maximum <= minimum ? null
        : (int)Math.Round((Math.Clamp(current, minimum, maximum) - minimum) * 100.0 / (maximum - minimum));

    public static uint FromPercent(uint minimum, int percent, uint maximum) =>
        minimum + (uint)Math.Round(Math.Clamp(percent, 0, 100) * (double)(maximum - minimum) / 100);
}
