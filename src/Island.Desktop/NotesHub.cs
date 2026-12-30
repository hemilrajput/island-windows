using Island.Core.Notes;
using Island.Windows.Shell;

namespace Island.Desktop;

/// <summary>Things to do and a note, shared by every display. Saved encrypted after each change. Dispatcher-owned.</summary>
internal sealed class NotesHub(ProtectedFile file)
{
    public event Action? Changed;

    public bool IsEnabled { get; private set; }

    /// <summary>The last change could not be saved, or the file could not be read.</summary>
    public bool HasProblem { get; private set; }

    public NoteBook Book { get; private set; } = NoteBook.Empty;

    public void Apply(bool enabled)
    {
        if (IsEnabled == enabled)
        {
            return;
        }

        IsEnabled = enabled;
        Book = enabled ? Load() : NoteBook.Empty; // The file stays for next time.
        HasProblem &= enabled;
        Changed?.Invoke();
    }

    /// <summary>False when there is nothing to write down, or no room.</summary>
    public bool Add(string text)
    {
        NoteBook? book = IsEnabled ? Book.Add(text) : null;
        Save(book);
        return book is not null;
    }

    public void Toggle(Guid id) => Save(Book.Toggle(id));

    public void Remove(Guid id) => Save(Book.Remove(id));

    public void ClearDone() => Save(Book.ClearDone());

    public void Write(string note)
    {
        NoteBook book = Book.Write(note);
        if (book.Note != Book.Note)
        {
            Save(book);
        }
    }

    private void Save(NoteBook? book)
    {
        if (IsEnabled && book is not null)
        {
            Book = book;
            HasProblem = !file.TryWrite(book.ToBytes());
            Changed?.Invoke();
        }
    }

    private NoteBook Load()
    {
        ProtectedFileState state = file.TryRead(out byte[] content);
        NoteBook? book = state == ProtectedFileState.Read ? NoteBook.Read(content) : null;
        HasProblem = book is null && state != ProtectedFileState.Missing;
        if (HasProblem)
        {
            file.SetAside();
        }

        return book ?? NoteBook.Empty;
    }
}
