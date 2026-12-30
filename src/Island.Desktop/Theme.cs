using System.Windows;
using System.Windows.Media;
using Island.Core.Settings;
using Microsoft.Win32;

namespace Island.Desktop;

/// <summary>Publishes overlay brushes as application resources. High contrast always wins.</summary>
internal static class Theme
{
    public static void Apply(ResourceDictionary resources, IslandTheme mode)
    {
        if (SystemParameters.HighContrast)
        {
            Set(resources, SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.WindowTextColor,
                SystemColors.HighlightColor, SystemColors.HotTrackColor, SystemColors.WindowTextColor);
        }
        else if (mode == IslandTheme.Light || (mode == IslandTheme.System && SystemUsesLight()))
        {
            Set(resources, Rgb(0xF5F8FA), Rgb(0x101820), Rgb(0x45525E), Rgb(0x0B7A62), Rgb(0x8A5A00), Rgb(0xC2CDD6));
        }
        else
        {
            Set(resources, Rgb(0x101820), Rgb(0xF5F8FA), Rgb(0xC2CDD6), Rgb(0x76DCC4), Rgb(0xFFD185), Rgb(0x101820));
        }
    }

    private static void Set(
        ResourceDictionary r, Color surface, Color text, Color secondary, Color active, Color waiting, Color border)
    {
        r["Island.Surface"] = Frozen(surface);
        r["Island.Text"] = Frozen(text);
        r["Island.Secondary"] = Frozen(secondary);
        r["Island.Active"] = Frozen(active);
        r["Island.Waiting"] = Frozen(waiting);
        r["Island.Border"] = Frozen(border);
    }

    private static bool SystemUsesLight() => Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
        "AppsUseLightTheme", 0) is 1;

    private static Color Rgb(int value) => Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
