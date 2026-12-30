using System.IO;
using Island.Desktop;

namespace Island.Windows.Tests;

public sealed class ShelfHubTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("IslandTests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task Keeps_references_and_never_touches_the_files()
    {
        string file = Path.Combine(_folder, "a.txt"), inner = Path.Combine(_folder, "inner"), missing = Path.Combine(_folder, "none");
        File.WriteAllText(file, "x");
        Directory.CreateDirectory(inner);
        var hub = new ShelfHub();
        Assert.Equal((0, 1), await hub.AddAsync([file])); // Off by default.
        hub.Apply(true);
        int changes = 0;
        hub.Changed += () => changes++;
        Assert.Equal((2, 1), await hub.AddAsync([file, inner, missing]));
        Assert.Equal([false, true], hub.Shelf.Items.Select(i => i.IsFolder));
        Assert.Equal(1, changes);

        File.Delete(file);
        Assert.Equal([inner], await hub.TakeAsync(hub.Shelf.Items.Select(i => i.Id).ToHashSet()));
        Assert.Equal([inner], hub.Shelf.Items.Select(i => i.Path)); // The deleted file left the shelf.
        hub.Remove(hub.Shelf.Items[0].Id);
        Assert.Empty(hub.Shelf.Items);
        Assert.True(Directory.Exists(inner));
    }

    [Fact]
    public async Task Turning_it_off_forgets_everything_including_a_slow_drop()
    {
        string file = Path.Combine(_folder, "a.txt");
        File.WriteAllText(file, "x");
        var hub = new ShelfHub();
        hub.Apply(true);
        Task<(int, int)> slow = hub.AddAsync([file]);
        hub.Apply(false);
        hub.Apply(true);
        await slow;
        Assert.Empty(hub.Shelf.Items);
    }
}
