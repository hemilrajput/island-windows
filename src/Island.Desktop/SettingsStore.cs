using System.IO;
using Island.Core.Settings;

namespace Island.Desktop;

internal enum SettingsLoadStatus { Fresh, Loaded, RecoveredBackup, UnreadableDefaults, NewerSchema }

internal sealed record SettingsLoad(SettingsLoadStatus Status, IslandSettings Settings, string? Problem)
{
    /// <summary>A newer build owns the file, so this one must never replace it.</summary>
    public bool CanSave => Status != SettingsLoadStatus.NewerSchema;
}

/// <summary>Reads and atomically replaces settings.json. Callers serialise access.</summary>
internal sealed class SettingsStore(string directory)
{
    private readonly string _main = Path.Combine(directory, "settings.json");
    private readonly string _backup = Path.Combine(directory, "settings.previous.json");
    private readonly string _invalid = Path.Combine(directory, "settings.invalid.json");

    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Island");

    public SettingsLoad Load()
    {
        SettingsReadResult? main = Read(_main);
        switch (main?.Status)
        {
            case SettingsReadStatus.Valid:
                return new SettingsLoad(SettingsLoadStatus.Loaded, main.Settings!, null);
            case SettingsReadStatus.FutureSchema:
                return new SettingsLoad(SettingsLoadStatus.NewerSchema, IslandSettings.Default, main.Problem);
        }

        SettingsReadResult? backup = Read(_backup);
        return backup switch
        {
            { Status: SettingsReadStatus.Valid } => new SettingsLoad(
                SettingsLoadStatus.RecoveredBackup, SettingsEditor.Restrict(backup.Settings!),
                main?.Problem ?? "The settings file is missing."),
            { Status: SettingsReadStatus.FutureSchema } => new SettingsLoad(
                SettingsLoadStatus.NewerSchema, IslandSettings.Default, backup.Problem),
            null when main is null => new SettingsLoad(SettingsLoadStatus.Fresh, IslandSettings.Default, null),
            _ => new SettingsLoad(
                SettingsLoadStatus.UnreadableDefaults, IslandSettings.Default, main?.Problem ?? backup?.Problem),
        };
    }

    /// <summary>Throws IOException or UnauthorizedAccessException when the change could not be stored.</summary>
    public void Save(IslandSettings settings)
    {
        Directory.CreateDirectory(directory);
        byte[] bytes = SettingsJson.Write(settings);
        string temporary = Path.Combine(directory, $"settings.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            if (Read(temporary)?.Status != SettingsReadStatus.Valid)
            {
                throw new IOException("The new settings could not be verified after writing.");
            }

            switch (Read(_main)?.Status)
            {
                case SettingsReadStatus.Valid:
                    File.Replace(temporary, _main, _backup, ignoreMetadataErrors: true);
                    break;
                case SettingsReadStatus.FutureSchema:
                    throw new IOException("A newer version owns the settings file.");
                case SettingsReadStatus.Invalid:
                    // Set the bad file aside instead of letting it replace the good backup.
                    File.Move(_main, _invalid, overwrite: true);
                    File.Move(temporary, _main);
                    break;
                default:
                    File.Move(temporary, _main);
                    break;
            }
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Null means the file does not exist. Unreadable files count as invalid.</summary>
    private static SettingsReadResult? Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > SettingsJson.MaximumBytes)
            {
                return new SettingsReadResult(SettingsReadStatus.Invalid, null, "File is larger than 256 KiB.");
            }

            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return SettingsJson.Read(bytes);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new SettingsReadResult(SettingsReadStatus.Invalid, null, "The file could not be read.");
        }
    }
}
