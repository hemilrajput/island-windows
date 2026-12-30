using Island.Core.Agents;

namespace Island.Windows.Agents;

/// <summary>How many settings folders Claude Code has here, and how many of them know Island.</summary>
public readonly record struct ClaudeFolders(int Found, int Connected);

/// <summary>
/// Adds Island's hooks to Claude Code's own settings files, or takes them out. Everything else in a file stays as it
/// was, and the file before it is kept next to it. Nothing here runs before the user asks for it.
/// </summary>
public sealed class ClaudeSettings(IReadOnlyList<string> folders)
{
    private const int MaximumFolders = 8;

    /// <summary>
    /// Every folder that this user's Claude Code may use: the usual one, one named by the environment, and others such
    /// as <c>.claude-work</c> that people keep for a second account.
    /// </summary>
    public static ClaudeSettings Find(string home, string? custom)
    {
        List<string> found = [];
        if (!string.IsNullOrWhiteSpace(custom))
        {
            found.Add(custom);
        }

        try
        {
            found.AddRange(Directory.EnumerateDirectories(home, ".claude*").Where(IsClaude).Order(StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }

        return new ClaudeSettings([.. found.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaximumFolders)]);

        static bool IsClaude(string folder)
        {
            string name = Path.GetFileName(folder);
            return name.Equals(".claude", StringComparison.OrdinalIgnoreCase)
                || (name.StartsWith(".claude-", StringComparison.OrdinalIgnoreCase)
                    && (File.Exists(FileIn(folder)) || Directory.Exists(Path.Combine(folder, "projects"))));
        }
    }

    public IReadOnlyList<string> Files => [.. folders.Select(FileIn)];

    public ClaudeFolders Read() => new(folders.Count, folders.Count(f => HookConfiguration.IsConnected(ReadFile(FileIn(f)))));

    /// <summary>Returns the files that could not be changed.</summary>
    public IReadOnlyList<string> Connect(string executable) => Change(text => HookConfiguration.Connect(text, executable));

    public IReadOnlyList<string> Disconnect() =>
        Change(text => HookConfiguration.IsConnected(text) ? HookConfiguration.Disconnect(text) : text);

    /// <summary>
    /// For the uninstaller: takes out only what starts <paramref name="executable"/>, so another copy of Island keeps its
    /// entries. A file that names Island but cannot be read counts as failed, because its hooks would soon start nothing.
    /// </summary>
    public IReadOnlyList<string> Remove(string executable) => Change(text =>
        text?.Contains(Path.GetFileName(executable), StringComparison.OrdinalIgnoreCase) != true ? text
        : HookConfiguration.IsConnected(text, executable) ? HookConfiguration.Disconnect(text, executable)
        : HookConfiguration.Disconnect(text) is null ? null : text);

    /// <summary>Writes a new file in one step, unless someone else changed the old one meanwhile.</summary>
    public static void Replace(string path, string? expected, string next)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = $"{path}.island-{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporary, next);
            if (expected is null)
            {
                File.Move(temporary, path);
                return;
            }

            if (File.ReadAllText(path) != expected)
            {
                throw new IOException("The file changed while it was being edited.");
            }

            File.Replace(temporary, path, $"{path}.island-backup");
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private static string FileIn(string folder) => Path.Combine(folder, "settings.json");

    private static string? ReadFile(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private List<string> Change(Func<string?, string?> edit)
    {
        List<string> failed = [];
        foreach (string path in Files)
        {
            try
            {
                string? current = File.Exists(path) ? File.ReadAllText(path) : null;
                string? next = edit(current);
                if (next is null && current is not null)
                {
                    failed.Add(path); // Comments or an unexpected shape. The user's file comes first.
                }
                else if (next is not null && next != current)
                {
                    Replace(path, current, next);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                failed.Add(path);
            }
        }

        return failed;
    }
}
