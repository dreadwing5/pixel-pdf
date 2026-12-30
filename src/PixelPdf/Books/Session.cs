using PixelPdf.Ask;
using PixelPdf.Ask.Helpers;
using PixelPdf.Data;
using PixelPdf.Pdf;
using PixelPdf.Ui;

namespace PixelPdf.Books;

/// <summary>What a book is being prepared with right now.</summary>
public enum Stage
{
    Reading,
    Studying,
    Waiting,
    Paused,
    Ready,
}

/// <summary>
/// An open book: its pages, what is known about them, and how far the reader is. It can be read at once, while the rest is
/// prepared in the background: first the text of every page for searching, then what a local model sees on each page.
/// </summary>
public sealed class Session
{
    const int CoverWide = 264;
    const double StudyPixels = 1_000_000,
        QuestionPixels = 1_400_000;

    readonly Student student;
    CancellationTokenSource stop = new();
    Task preparing = Task.CompletedTask;
    int edits,
        savedEdits;

    /// <summary>Set when the book has to be read again: true to study its pictures again as well.</summary>
    bool? again;

    public Document Doc { get; }
    public Insight Insight { get; }
    public Tutor Tutor { get; }
    public Tracker Tracker { get; }
    public Book Book { get; }
    public Stage Stage { get; private set; } = Stage.Reading;
    public string Problem { get; private set; } = "";
    public bool Dirty => edits != savedEdits;

    public event Action? Prepared,
        Saved;

    public Session(Document doc, Book book)
    {
        (Doc, Book) = (doc, book);
        Insight = new(doc);
        Tracker = new(book, doc.Count);
        Tutor = new(doc, book.Title, Insight, (n, part) => Viewer.Picture(doc, n, part, QuestionPixels));
        student = new(doc, book.Title, Insight, (n, part) => Viewer.Picture(doc, n, part, StudyPixels));
    }

    /// <summary>A few words on how the preparation goes, or nothing once it is done.</summary>
    public string Status =>
        Stage switch
        {
            Stage.Reading => $"Reading {Insight.Read} of {Doc.Count}",
            Stage.Studying => $"Studying {student.Done} of {Doc.Count}",
            Stage.Waiting => Choice.ForStudy.Away,
            Stage.Paused => "Paused",
            _ => Problem,
        };

    public bool Busy => Stage is Stage.Reading or Stage.Studying;

    /// <summary>Prepares the book in the background, after stopping an earlier try.</summary>
    public async void Prepare()
    {
        stop.Cancel();
        stop = new();
        var before = preparing;
        Tell(Insight.Ready && again is null ? Stage.Studying : Stage.Reading);
        await before;
        await (preparing = Work(stop.Token));
    }

    async Task Work(CancellationToken token)
    {
        try
        {
            if (!File.Exists(Store.Cover(Doc.Key)))
                await MakeCover();
            if (again is not null)
            {
                Forget(Store.ScanFolder(Doc.Key));
                await Doc.ForgetRecognised();
            }
            if (again == true)
                Forget(Store.StudyFolder(Doc.Key));
            if (!Insight.Ready || again is not null)
                await Insight.Gather(_ => Prepared?.Invoke(), token);
            again = null;
            await Study(token);
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Problem = e.Message;
            Tell(Stage.Ready);
        }
    }

    static void Forget(string folder)
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
    }

    async Task Study(CancellationToken token)
    {
        if (Book.StudyPaused && student.Done < Doc.Count)
        {
            Tell(Stage.Paused);
            return;
        }
        Problem = await student.Run(waiting => Tell(waiting ? Stage.Waiting : Stage.Studying), token);
        Tell(Stage.Ready);
    }

    void Tell(Stage stage)
    {
        Stage = stage;
        Prepared?.Invoke();
    }

    public void Pause(bool paused)
    {
        Book.StudyPaused = paused;
        Store.SaveBooks();
        Prepare();
    }

    /// <summary>Goes on after the reader chose another helper, when the last one could not be reached or gave up.</summary>
    public void HelperChanged()
    {
        if (Stage == Stage.Waiting || Stage == Stage.Ready && student.Done < Doc.Count)
            Prepare();
    }

    /// <summary>Forgets what was found out about the book and finds it out again. The pictures are only studied again when asked, because that takes long.</summary>
    public void IndexAgain(bool pictures)
    {
        again = pictures;
        Prepare();
    }

    async Task MakeCover()
    {
        var tall = (int)Math.Clamp(CoverWide * Doc.Sizes[0].H / Doc.Sizes[0].W, 1, CoverWide * 3);
        var png = Parts.Png(await Doc.DrawSmall(Rank.Now, 0, CoverWide, tall, true, default), CoverWide, tall);
        Directory.CreateDirectory(Path.GetDirectoryName(Store.Cover(Doc.Key))!);
        await File.WriteAllBytesAsync(Store.Cover(Doc.Key), png);
    }

    public void Touch() => edits++;

    /// <summary>Saves into the opened file, or into another one that is then kept apart from it.</summary>
    public async Task Save(string? copy = null)
    {
        var now = edits;
        await Doc.Save(copy ?? Doc.Path);
        if (copy is not null)
            return;
        savedEdits = now;
        Saved?.Invoke();
    }

    public async Task Close()
    {
        stop.Cancel();
        await Doc.Close();
    }
}
