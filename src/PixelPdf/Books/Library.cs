using PixelPdf.Data;
using PixelPdf.Pdf;

namespace PixelPdf.Books;

/// <summary>The shelf, and the books that are open or still being prepared. A book goes on being prepared after its window went back to the shelf.</summary>
public static class Library
{
    static readonly Dictionary<Session, int> Readers = [];

    /// <summary>The shelf changed, or a book on it got further.</summary>
    public static event Action? Changed;

    public static IEnumerable<(string Id, Book Book)> Shelf =>
        Store.Books.Where(b => b.Value.OnShelf).OrderByDescending(b => b.Value.Opened).Select(b => (b.Key, b.Value));

    public static Session? SessionOf(Book book) => Readers.Keys.FirstOrDefault(s => s.Book == book);

    /// <summary>Opens a book for a reader. One that is already open is shared, so its marks are the same everywhere.</summary>
    public static async Task<Session> Open(string path, string? password = null)
    {
        path = Path.GetFullPath(path);
        var session = Readers.Keys.FirstOrDefault(s => s.Doc.Path == path);
        if (session is null)
        {
            var doc = await Document.Open(path, password);
            session = new(doc, Entry(doc));
            session.Prepared += () =>
            {
                Changed?.Invoke();
                _ = CloseIfDone(session);
            };
            Readers[session] = 0;
            session.Prepare();
        }
        Readers[session]++;
        session.Book.Opened = DateTime.Now;
        session.Book.OnShelf = true;
        Store.SaveBooks();
        Changed?.Invoke();
        return session;
    }

    /// <summary>Puts a book on the shelf and prepares it without a reader.</summary>
    public static async Task Add(string path) => await Release(await Open(path));

    public static async Task Release(Session session)
    {
        Readers[session]--;
        Store.SaveBooks();
        await CloseIfDone(session);
    }

    public static void HelperChanged()
    {
        foreach (var session in Readers.Keys.ToList())
            session.HelperChanged();
    }

    static async Task CloseIfDone(Session session)
    {
        if (Readers.GetValueOrDefault(session) > 0 || session.Stage is Stage.Reading or Stage.Studying or Stage.Waiting || !Readers.Remove(session))
            return;
        await session.Close();
        Changed?.Invoke();
    }

    public static void Rename(Book book, string title)
    {
        book.Title = title;
        Store.SaveBooks();
        Changed?.Invoke();
    }

    /// <summary>Takes a book off the shelf. The file, the progress and what is known about the book stay.</summary>
    public static async Task Remove(Book book)
    {
        book.OnShelf = false;
        Store.SaveBooks();
        if (SessionOf(book) is { } session && Readers[session] == 0 && Readers.Remove(session))
            await session.Close();
        Changed?.Invoke();
    }

    /// <summary>The remembered progress of a book. A moved or renamed file keeps it; a second copy of the same book gets its own.</summary>
    static Book Entry(Document doc)
    {
        var same = Store.Books.Values.Where(b => b.Content == doc.Key).ToList();
        var book = same.FirstOrDefault(b => b.Path == doc.Path) ?? same.FirstOrDefault(b => !File.Exists(b.Path));
        if (book is null)
        {
            var id = Enumerable.Range(1, int.MaxValue).Select(n => n == 1 ? doc.Key : $"{doc.Key}-{n}").First(name => !Store.Books.ContainsKey(name));
            Store.Books[id] = book = new() { Content = doc.Key, Title = Titles.For(doc.Title, doc.Path) };
        }
        (book.Path, book.Pages) = (doc.Path, doc.Count);
        return book;
    }
}
