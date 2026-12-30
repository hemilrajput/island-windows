using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Island.Core.Geometry;
using Island.Core.Notes;
using Island.Core.Settings;
using Island.Desktop;
using Island.Windows.Shell;
using static Island.Windows.Tests.CardPageTests;

namespace Island.Windows.Tests;

[Collection("Windows")]
public class NotesTests
{
    [Theory]
    [InlineData(1920)]
    [InlineData(296)]
    public void Page_shows_the_list_and_the_note_only_with_details(int width) => Run(() =>
    {
        using var desk = new Desk(width, styled: true, IslandShape.Attached);
        desk.Notes.Apply(true);
        desk.Expand(true);
        Assert.False(desk.Closed.NotesButton.IsVisible); // This display shows counts only.
        Click(desk.Open.NotesButton);
        Settle(desk);
        Fits(desk.Details);
        Assert.True(desk.Open.Notes.List.Items.Count == 0 && desk.Open.Notes.NoteInput.Text.Length == 0);

        for (int i = 1; i <= 7; i++)
        {
            Assert.True(desk.Notes.Add($"thing {i}"));
        }

        desk.Notes.Write("a note\nwith lines");
        Settle(desk);
        Fits(desk.Details);
        NotesView view = desk.Open.Notes;
        Assert.Equal(("To do · 7", 4, "Show 3 more", "a note\r\nwith lines"), (view.ListHeading.Text, view.List.Items.Count, view.MoreButton.Content, view.NoteInput.Text));
        Assert.False(view.ClearButton.IsVisible);
        Click(view.MoreButton);
        Assert.Equal(7, view.List.Items.Count);

        ToDoRow first = view.List.Items.Cast<ToDoRow>().First();
        desk.Notes.Toggle(first.Id);
        Assert.Same(first, view.List.Items[^1]); // Done, so it moved below the rest.
        Assert.True(first.IsDone && view.ClearButton.IsVisible);
        Assert.StartsWith("Done: thing 1", first.ToggleName);
        Click(view.ClearButton);
        Assert.Equal((6, "To do · 6"), (view.List.Items.Count, view.ListHeading.Text));

        Click(desk.Open.MainButton);
        Assert.Equal((0, ""), (view.List.Items.Count, view.NoteInput.Text)); // Nothing private stays behind.
        desk.Notes.Apply(false);
        Assert.False(desk.Open.NotesButton.IsVisible);
    });

    [Fact]
    public void Notes_are_saved_encrypted_and_a_damaged_file_is_kept() => Run(() =>
    {
        string folder = Path.Combine(Path.GetTempPath(), $"island-test-{Guid.NewGuid():N}"), path = Path.Combine(folder, "notes.bin");
        try
        {
            var hub = new NotesHub(new ProtectedFile(path));
            Assert.False(hub.Add("too early"));
            hub.Apply(true);
            Assert.False(hub.HasProblem); // No file yet.
            Assert.True(hub.Add("secret-thing"));
            hub.Write("secret-note");
            Assert.DoesNotContain("secret", Encoding.UTF8.GetString(File.ReadAllBytes(path)));
            DateTime saved = File.GetLastWriteTimeUtc(path);
            hub.Write("secret-note");
            Assert.Equal(saved, File.GetLastWriteTimeUtc(path)); // Nothing new.
            hub.Apply(false);
            Assert.Empty(hub.Book.Items);
            Assert.True(File.Exists(path));

            var next = new NotesHub(new ProtectedFile(path));
            next.Apply(true);
            Assert.Equal(("secret-thing", "secret-note"), (next.Book.Items[0].Text, next.Book.Note));

            File.WriteAllText(path, "damaged");
            var broken = new NotesHub(new ProtectedFile(path));
            broken.Apply(true);
            Assert.True(broken.HasProblem);
            Assert.True(broken.Add("new"));
            Assert.False(broken.HasProblem);
            Assert.Contains(Directory.GetFiles(folder), f => File.ReadAllText(f) == "damaged");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    });

    [Fact]
    public void Things_and_the_note_are_written_on_the_card() => Run(() =>
    {
        using var desk = new Desk(styled: true);
        desk.Notes.Apply(true);
        desk.Notes.Write("first\nsecond");
        int saves = 0;
        desk.Notes.Changed += () => saves++;
        desk.Expand(true);
        Click(desk.Open.NotesButton);
        Settle(desk);
        NotesView page = desk.Open.Notes;
        Assert.Equal("first\r\nsecond", page.NoteInput.Text);
        page.Keep();
        Assert.Equal(0, saves); // Opening is not writing.
        page.AddInput.Text = "  ";
        Enter(page.AddInput);
        Assert.Empty(desk.Notes.Book.Items);
        page.AddInput.Text = "call back";
        Enter(page.AddInput);
        Assert.Equal(("call back", "", 1), (desk.Notes.Book.Items[0].Text, page.AddInput.Text, page.List.Items.Count)); // Ready for the next one.

        page.NoteInput.Text = "changed\r\ntwice";
        desk.Windows.Refresh();
        Assert.Equal(("first\nsecond", "changed\r\ntwice"), (desk.Notes.Book.Note, page.NoteInput.Text)); // Not saved yet, and nothing is taken away.
        page.AddInput.Text = "half a thought";
        Click(desk.Open.MainButton);
        Assert.Equal(("changed\ntwice", "", ""), (desk.Notes.Book.Note, page.NoteInput.Text, page.AddInput.Text));
        Assert.Equal(2, saves);
        Click(desk.Open.NotesButton);
        Assert.Equal(("changed\r\ntwice", "half a thought"), (page.NoteInput.Text, page.AddInput.Text));

        page.NoteInput.Text = "last words";
        desk.Windows.StopWriting(); // As the app does before it switches the notes off.
        Assert.Equal("last words", desk.Notes.Book.Note);
        for (int i = desk.Notes.Book.Items.Count; i < NoteBook.Maximum; i++)
        {
            Assert.True(desk.Notes.Add($"thing {i}"));
        }

        Enter(page.AddInput);
        Assert.StartsWith("The list is full", page.Message.Text);
        Assert.Equal("half a thought", page.AddInput.Text);
        Settle(desk);
        Fits(desk.Details);
    });

    [Fact]
    public void A_growing_note_makes_the_card_taller_and_then_scrolls() => Run(() =>
    {
        using var desk = new Desk(styled: true);
        desk.Notes.Apply(true);
        desk.Expand(true);
        Click(desk.Open.NotesButton);
        Settle(desk);
        Fits(desk.Details);
        double before = desk.Open.Destination.Height;
        desk.Open.Notes.NoteInput.Text = string.Join("\r\n", Enumerable.Range(1, 5));
        Settle(desk);
        Fits(desk.Details);
        double five = desk.Open.Destination.Height;
        Assert.True(five > before + 20);
        desk.Open.Notes.NoteInput.Text = string.Join("\r\n", Enumerable.Range(1, 60));
        Settle(desk);
        Fits(desk.Details);
        Assert.InRange(desk.Open.Destination.Height - five, 1, 100);
    });
}
