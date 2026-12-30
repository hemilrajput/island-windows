using System.IO;
using Island.Core.Displays;
using Island.Core.Settings;
using Island.Desktop;

namespace Island.Windows.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private static readonly IslandSettings Personal = IslandSettings.Default with
    {
        Integrations = new(BuildCli: true),
        Profiles = [new(new ProfileId(Guid.NewGuid()), "Laptop", "f", true, new() { Privacy = PrivacyLevel.Details })],
    };

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "IslandTests-" + Guid.NewGuid().ToString("N"));
    private readonly SettingsStore _store;

    public SettingsStoreTests() => _store = new SettingsStore(_directory);

    private string Main => Path.Combine(_directory, "settings.json");

    private string Backup => Path.Combine(_directory, "settings.previous.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Fresh_then_saved_then_backed_up()
    {
        Assert.Equal(SettingsLoadStatus.Fresh, _store.Load().Status);
        _store.Save(Personal);
        Assert.False(File.Exists(Backup));
        _store.Save(Personal with { SoundEnabled = true });
        Assert.True(File.Exists(Backup));
        Assert.True(_store.Load().Settings.SoundEnabled);
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public void Corrupt_file_recovers_a_restricted_backup_and_survives_the_next_save()
    {
        _store.Save(Personal);
        _store.Save(Personal);
        File.WriteAllText(Main, "{ broken");

        SettingsLoad load = _store.Load();
        Assert.Equal(SettingsLoadStatus.RecoveredBackup, load.Status);
        Assert.False(load.Settings.Integrations.BuildCli);
        Assert.Equal(PrivacyLevel.Generic, load.Settings.Profiles[0].Overrides.Privacy);

        byte[] backup = File.ReadAllBytes(Backup);
        _store.Save(load.Settings);
        Assert.Equal("{ broken", File.ReadAllText(Path.Combine(_directory, "settings.invalid.json")));
        Assert.Equal(backup, File.ReadAllBytes(Backup));
        Assert.Equal(SettingsLoadStatus.Loaded, _store.Load().Status);
    }

    [Fact]
    public void Newer_schema_is_never_overwritten()
    {
        const string Newer = """{"schemaVersion":2,"future":true}""";
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Main, Newer);
        Assert.False(_store.Load().CanSave);
        Assert.Throws<IOException>(() => _store.Save(Personal));
        Assert.Equal(Newer, File.ReadAllText(Main));
    }

    [Fact]
    public void Failed_write_reports_and_keeps_the_previous_file()
    {
        _store.Save(Personal);
        using (new FileStream(Main, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.ThrowsAny<IOException>(() => _store.Save(Personal with { SoundEnabled = true }));
        }

        Assert.False(_store.Load().Settings.SoundEnabled);
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }
}
