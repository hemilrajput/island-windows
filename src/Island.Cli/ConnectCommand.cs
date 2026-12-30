using Island.Core.Agents;
using Island.Windows.Agents;

namespace Island.Cli;

/// <summary>Shows, adds or removes Island's hooks in the user's Claude Code settings, only when asked.</summary>
internal static class ConnectCommand
{
    public static int Run(string[] args)
    {
        if (args is not ([] or ["--connect"] or ["--disconnect"] or ["--uninstall"]))
        {
            Console.Error.WriteLine("island: use island claude, with --connect, --disconnect or --uninstall");
            return 2;
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string? custom = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        if (args is ["--uninstall"])
        {
            IReadOnlyList<string> failed = ClaudeSettings.Find(home, custom).Remove(Environment.ProcessPath!);
            foreach (string file in failed)
            {
                Console.Error.WriteLine($"island: could not take its hooks out of {file}.");
            }

            return failed.Count == 0 ? 0 : 1;
        }

        string folder = custom is { Length: > 0 } ? custom : Path.Combine(home, ".claude");
        string path = Path.Combine(folder, "settings.json");
        try
        {
            string? current = File.Exists(path) ? File.ReadAllText(path) : null;
            string executable = Environment.ProcessPath!;
            if (args is [])
            {
                Console.WriteLine($"File:      {path}");
                Console.WriteLine($"Connected: {(HookConfiguration.IsConnected(current) ? "yes" : "no")}");
                Console.WriteLine($"Events:    {string.Join(", ", HookConfiguration.EventNames)}");
                Console.WriteLine($"Runs:      {executable} hook claude");
                Console.WriteLine("Sends only the event type and hashed session and prompt IDs, to this PC only.");
                Console.WriteLine("Entries that --connect would add:");
                Console.WriteLine(HookConfiguration.Connect(null, executable));
                return 0;
            }

            string? next = args[0] == "--connect"
                ? HookConfiguration.Connect(current, executable)
                : HookConfiguration.Disconnect(current);
            if (next is null)
            {
                Console.Error.WriteLine($"island: {path} has an unexpected format, so nothing was changed. Edit it by hand using the entries from: island claude");
                return 1;
            }

            if (args[0] == "--disconnect" && !HookConfiguration.IsConnected(current))
            {
                Console.WriteLine("Island is not connected to Claude Code. Nothing was changed.");
                return 0;
            }

            ClaudeSettings.Replace(path, current, next);
            Console.WriteLine(args[0] == "--connect"
                ? $"Connected. Also choose Connect under Integrations in Island's settings. Changed: {path}"
                : $"Disconnected. Changed: {path}");
            return 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"island: could not update {path} ({error.GetType().Name}). Nothing was changed.");
            return 1;
        }
    }
}
