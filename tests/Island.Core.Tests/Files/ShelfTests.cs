using Island.Core.Files;
using Island.Core.Settings;

namespace Island.Core.Tests.Files;

public class ShelfTests
{
    [Fact]
    public void New_drop_goes_first_in_its_own_order_and_repeats_move_up()
    {
        Shelf first = Drop(Shelf.Empty, @"C:\a.txt", @"C:\b.txt").Shelf;
        ShelfChange second = Drop(first, @"C:\c.txt", @"c:\B.TXT", @"C:\c.txt");
        Assert.Equal(["c.txt", "B.TXT", "a.txt"], second.Shelf.Items.Select(i => i.Name));
        Assert.Equal((2, 0), (second.Added, second.Refused));
        Assert.Equal(first.Items[1].Id, second.Shelf.Items[1].Id); // The same file keeps its identity.
    }

    [Fact]
    public void Full_shelf_refuses_new_files_and_loses_none()
    {
        Shelf full = Drop(Shelf.Empty, [.. Enumerable.Range(0, Shelf.Maximum).Select(i => $@"C:\{i}")]).Shelf;
        ShelfChange change = Drop(full, @"C:\new", @"C:\7");
        Assert.Equal((1, 1), (change.Added, change.Refused));
        Assert.Equal("7", change.Shelf.Items[0].Name);
        Assert.Equal(full.Items.Select(i => i.Path).Order(), change.Shelf.Items.Select(i => i.Path).Order());
    }

    [Theory]
    [InlineData(@"C:\folder\", @"C:\folder", "folder")]
    [InlineData("C:/folder/a b.txt", @"C:\folder\a b.txt", "a b.txt")]
    [InlineData(@"D:\", @"D:\", @"D:\")]
    [InlineData(@"\\server\share", @"\\server\share", "share")]
    [InlineData("C:\\photo\u202Egnp.exe", "C:\\photo\u202Egnp.exe", "photognp.exe")] // Would read as photoexe.png.
    public void Keeps_the_path_and_shows_an_honest_name(string dropped, string path, string name)
    {
        ShelfItem item = Assert.Single(Drop(Shelf.Empty, dropped).Shelf.Items);
        Assert.Equal((path, name), (item.Path, item.Name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a.txt")]
    [InlineData("C:a.txt")]
    [InlineData(@"\\server")]
    [InlineData(@"\\?\C:\a.txt")]
    [InlineData(@"\\.\PhysicalDrive0")]
    [InlineData(@"C:\a\..\b.txt")]
    [InlineData(@"C:\a.txt:hidden")]
    [InlineData("C:\\a\nb.txt")]
    [InlineData("https://example.com/a")]
    public void Refuses_what_a_normal_drop_never_contains(string path)
    {
        ShelfChange change = Drop(Shelf.Empty, path);
        Assert.Equal((0, 1), (change.Added, change.Refused));
        Assert.Same(Shelf.Empty, change.Shelf);
    }

    [Fact]
    public void Counts_only_displays_never_see_a_name()
    {
        Shelf one = Drop(Shelf.Empty, @"C:\secret.txt").Shelf;
        Assert.Equal("secret.txt", one.Describe(PrivacyLevel.Details));
        Assert.Equal("1 file", one.Describe(PrivacyLevel.Generic));
        Shelf mixed = one.Add([(@"C:\x", true), (@"C:\y", true)]).Shelf;
        Assert.Equal("1 file and 2 folders", mixed.Describe(PrivacyLevel.Details));
        Assert.Equal("Shelf is empty", mixed.Remove(mixed.Items.Select(i => i.Id).ToHashSet()).Describe(PrivacyLevel.Generic));
    }

    private static ShelfChange Drop(Shelf shelf, params string[] paths) => shelf.Add(paths.Select(p => (p, false)));
}
