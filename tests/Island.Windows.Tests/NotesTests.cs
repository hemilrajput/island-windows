using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Island.Core.Geometry;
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
        Assert.True(desk.Open.Notes.NothingText.IsVisible && desk.Open.Notes.NoNote.IsVisible);

        for (int i = 1; i <= 7; i++)
        {
            Assert.True(desk.Notes.Add($"thing {i}"));
        }

        desk.Notes.Write("a note\nwith lines");
        Settle(desk);
        Fits(desk.Details);
        NotesView view = desk.Open.Notes;
        Assert.Equal(("To do · 7", 4, "Show 3 more", "a note\nwith lines"), (view.ListHeading.Text, view.List.Items.Count, view.MoreButton.Content, view.NoteText.Text));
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

        int asked = 0;
        desk.Windows.NotesRequested += _ => asked++;
        Click(view.EditButton);
        Assert.Equal((1, "Edit note"), (asked, AutomationProperties.GetName(view.EditButton)));

        Click(desk.Open.TasksButton);
        Assert.Equal((0, ""), (view.List.Items.Count, view.NoteText.Text)); // Nothing private stays behind.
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
    public void Window_adds_things_and_saves_the_note_when_it_closes() => Run(() =>
    {
        using var desk = new Desk();
        desk.Notes.Apply(true);
        desk.Notes.Write("first\nsecond");
        int saves = 0;
        desk.Notes.Changed += () => saves++;
        var window = new NotesWindow(desk.Notes);
        Assert.Equal("first\r\nsecond", window.NoteInput.Text);
        window.Keep();
        Assert.Equal(0, saves); // Opening is not writing.
        Assert.False(window.AddButton.IsEnabled);
        window.ToDoInput.Text = "call back";
        Assert.True(window.AddButton.IsEnabled);
        Click(window.AddButton);
        Assert.Equal(("call back", "", "Added. 1 to do."), (desk.Notes.Book.Items[0].Text, window.ToDoInput.Text, window.Message.Text));

        window.NoteInput.Text = "changed\r\ntwice";
        Assert.Equal("first\nsecond", desk.Notes.Book.Note);
        window.Close();
        Assert.Equal("changed\ntwice", desk.Notes.Book.Note);
        Assert.Equal(2, saves);
    });
}
