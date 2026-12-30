using System.Security;
using Microsoft.Win32;

namespace Island.Windows.Shell;

/// <summary>
/// The current user's sign-in entry. Written only when the user turns it on, and never elevated.
/// Windows keeps its own on/off switch for it under Startup apps, which Island does not touch.
/// </summary>
public sealed class StartupEntry(string executable, string keyPath = StartupEntry.RunKey)
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Island";

    private string Command => $"\"{executable}\"";

    /// <summary>Returns false when the entry could not be made to match.</summary>
    public bool Apply(bool enabled)
    {
        try
        {
            using RegistryKey? key = enabled
                ? Registry.CurrentUser.CreateSubKey(keyPath)
                : Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            if (key?.GetValue(Name) as string == (enabled ? Command : null))
            {
                return true;
            }

            if (enabled)
            {
                key!.SetValue(Name, Command);
            }
            else if (key?.GetValue(Name) as string == Command)
            {
                key.DeleteValue(Name, throwOnMissingValue: false); // Another copy of Island keeps its entry.
            }

            return true;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
        {
            return false;
        }
    }
}
