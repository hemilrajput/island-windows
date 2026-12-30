using Island.Windows.Shell;
using Microsoft.Win32;

namespace Island.Windows.Tests;

/// <summary>Uses a throwaway key, never the real sign-in list.</summary>
public class StartupEntryTests
{
    [Fact]
    public void Entry_follows_the_choice_and_leaves_other_entries_alone()
    {
        string path = $@"Software\IslandTests-{Guid.NewGuid():N}";
        try
        {
            var entry = new StartupEntry(@"C:\Program Files\Island\Island.Desktop.exe", path);
            Assert.True(entry.Apply(false));
            Assert.Null(Registry.CurrentUser.OpenSubKey(path)); // Off creates nothing.

            Assert.True(entry.Apply(true));
            using RegistryKey key = Registry.CurrentUser.OpenSubKey(path, writable: true)!;
            Assert.Equal("\"C:\\Program Files\\Island\\Island.Desktop.exe\"", key.GetValue("Island"));
            key.SetValue("Other", "x");

            Assert.True(new StartupEntry(@"D:\dev\Island.Desktop.exe", path).Apply(false));
            Assert.NotNull(key.GetValue("Island")); // A second copy that is off must not remove it.
            Assert.True(entry.Apply(false));
            Assert.Equal(["Other"], key.GetValueNames());
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
    }
}
