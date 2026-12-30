using System.Text;
using Island.Core.Notes;
using Island.Core.Settings;

namespace Island.Core.Tests.Notes;

public class NoteBookTests
{
    [Fact]
    public void Things_move_down_when_done_and_leave_when_cleared()
    {
        NoteBook book = NoteBook.Empty.Add("one")!.Add(" two\nlines ")!.Add("three")!;
        Assert.Equal(["one", "two lines", "three"], book.Arranged.Select(i => i.Text));
        book = book.Toggle(book.Items[0].Id);
        Assert.Equal(["two lines", "three", "one"], book.Arranged.Select(i => i.Text));
        Assert.Equal(2, book.Open);
        Assert.Equal("one", book.Toggle(book.Items[0].Id).Arranged.First().Text); // Back where it was.
        Assert.Equal(["two lines", "three"], book.ClearDone().Items.Select(i => i.Text));
        Assert.Equal(["one", "three"], book.Remove(book.Items[1].Id).Items.Select(i => i.Text));
        Assert.Equal(book.Items, book.Toggle(Guid.NewGuid()).Items);
    }

    [Fact]
    public void Nothing_to_read_or_no_room_is_refused()
    {
        Assert.Null(NoteBook.Empty.Add(null));
        Assert.Null(NoteBook.Empty.Add(" \u202E\u0007 "));
        var full = new NoteBook([.. Enumerable.Range(0, NoteBook.Maximum).Select(i => new ToDo(Guid.NewGuid(), $"{i}", false))], "");
        Assert.True(full.IsFull);
        Assert.Null(full.Add("one more"));
    }

    [Fact]
    public void Notes_keep_their_lines_and_nothing_invisible()
    {
        Assert.Equal("a\nb\tc\n", NoteBook.Empty.Write("a\r\nb\tc\u0000\u0007\r").Note);
        string cut = NoteBook.Empty.Write(new string('x', NoteBook.MaximumNote - 1) + "😀").Note;
        Assert.Equal(NoteBook.MaximumNote - 1, cut.Length); // Never half a character.
    }

    [Fact]
    public void A_book_survives_its_file_even_when_full()
    {
        var book = new NoteBook(
            [.. Enumerable.Range(0, NoteBook.Maximum).Select(i => new ToDo(Guid.NewGuid(), new string('日', 200), i % 2 == 0))],
            new string('"', NoteBook.MaximumNote));
        byte[] bytes = book.ToBytes();
        Assert.True(bytes.Length <= NoteBook.MaximumBytes, $"{bytes.Length}");
        NoteBook read = NoteBook.Read(bytes)!;
        Assert.Equal(book.Items, read.Items);
        Assert.Equal(book.Note, read.Note);
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("""{"version":2,"note":"","items":[]}""")]
    [InlineData("""{"version":1,"items":[]}""")]
    [InlineData("""{"version":1,"note":"","items":[{"id":"x","text":"a","done":false}]}""")]
    [InlineData("""{"version":1,"note":"","items":[{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","text":" ","done":false}]}""")]
    [InlineData("""{"version":1,"note":"","items":[{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","text":"a","done":1}]}""")]
    [InlineData("""{"version":1,"note":"","items":[{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","text":"a","done":true},{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","text":"b","done":true}]}""")]
    public void Broken_files_are_refused(string json) => Assert.Null(NoteBook.Read(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void Notes_are_off_by_default_and_written_only_when_used()
    {
        Assert.False(IslandSettings.Default.Notes);
        Assert.DoesNotContain("notes", Encoding.UTF8.GetString(SettingsJson.Write(IslandSettings.Default)));
        Assert.True(SettingsJson.Read(SettingsJson.Write(IslandSettings.Default with { Notes = true })).Settings!.Notes);
    }
}
