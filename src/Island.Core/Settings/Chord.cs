using System.Diagnostics.CodeAnalysis;

namespace Island.Core.Settings;

/// <summary>Values match the Win32 MOD_ constants.</summary>
[Flags]
public enum ChordModifiers
{
    None = 0,
    Alt = 1,
    Ctrl = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>A validated global shortcut. <see cref="Key"/> is a Win32 virtual key code.</summary>
public sealed record Chord(ChordModifiers Modifiers, int Key)
{
    private const int F1 = 0x70;

    /// <summary>
    /// Accepts forms such as Ctrl+Alt+Shift+I: at least two modifiers, one of them not Shift,
    /// then A-Z, 0-9 or F1-F24.
    /// </summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out Chord? chord)
    {
        chord = null;
        string[] parts = text?.Split('+') ?? [];
        if (parts.Length < 3)
        {
            return false;
        }

        ChordModifiers modifiers = ChordModifiers.None;
        foreach (string part in parts[..^1])
        {
            ChordModifiers next = part switch
            {
                "Ctrl" => ChordModifiers.Ctrl,
                "Alt" => ChordModifiers.Alt,
                "Shift" => ChordModifiers.Shift,
                "Win" => ChordModifiers.Win,
                _ => ChordModifiers.None,
            };
            if (next == ChordModifiers.None || modifiers.HasFlag(next))
            {
                return false;
            }

            modifiers |= next;
        }

        string key = parts[^1];
        int code = key switch
        {
            [>= 'A' and <= 'Z' or >= '0' and <= '9'] => key[0],
            ['F', >= '1' and <= '9'] => F1 + key[1] - '1',
            ['F', '1' or '2', >= '0' and <= '9'] when int.Parse(key[1..]) <= 24 => F1 + int.Parse(key[1..]) - 1,
            _ => 0,
        };
        if (code == 0)
        {
            return false;
        }

        chord = new Chord(modifiers, code);
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>();
        foreach (ChordModifiers m in (ReadOnlySpan<ChordModifiers>)
            [ChordModifiers.Ctrl, ChordModifiers.Alt, ChordModifiers.Shift, ChordModifiers.Win])
        {
            if (Modifiers.HasFlag(m))
            {
                parts.Add(m.ToString());
            }
        }

        parts.Add(Key >= F1 ? $"F{Key - F1 + 1}" : ((char)Key).ToString());
        return string.Join('+', parts);
    }
}
