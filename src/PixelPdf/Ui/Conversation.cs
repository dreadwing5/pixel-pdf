using PixelPdf.Ask;
using PixelPdf.Books;
using PixelPdf.Ui.Pixel;

namespace PixelPdf.Ui;

/// <summary>Questions and their answers, one below the other. Each new question knows the one before it.</summary>
sealed class Conversation(Viewer viewer)
{
    CancellationTokenSource stop = new();
    Turn? last;

    public Gtk.Box Widget { get; } = Parts.Down(8);
    public bool IsEmpty => Widget.GetFirstChild() is null;

    public void Clear()
    {
        stop.Cancel();
        last = null;
        Widget.Empty();
    }

    /// <summary>Asks the chosen helper and writes the answer while it arrives. Found is told which pages it reads first.</summary>
    public async Task Ask(Session session, string question, Selection? about, Action<int> found)
    {
        stop.Cancel();
        var mine = stop = new();
        if (question != "")
            Widget.Append(Parts.Wrapped(question, "quoted"));
        var status = Parts.Wrapped("", "quiet", "small");
        var waiting = Parts.Down(4, Motion.TypingCat(), status);
        var answer = Parts.Wrapped("");
        answer.Selectable = true;
        answer.OnActivateLink += (_, link) => Follow(link.Uri);
        Widget.Append(waiting);
        var text = "";
        try
        {
            await session.Tutor.Answer(
                question,
                viewer.Current,
                about,
                last,
                status.SetText,
                pages => found(pages[0]),
                piece =>
                {
                    if (mine.IsCancellationRequested)
                        return;
                    if (text == "")
                    {
                        Widget.Remove(waiting);
                        Widget.Append(answer);
                    }
                    text += piece;
                    answer.SetMarkup(Rich.Of(text, session.Insight.PageNamed));
                },
                mine.Token
            );
            last = new(question, text);
        }
        catch (Exception) when (mine.IsCancellationRequested) { }
        catch (Exception e) when (e is InvalidOperationException or HttpRequestException or IOException)
        {
            Widget.Append(Parts.Wrapped(e.Message));
        }
        if (waiting.GetParent() is not null)
            Widget.Remove(waiting);
    }

    bool Follow(string link)
    {
        if (!link.StartsWith(Rich.PageLink))
            return false;
        viewer.GoTo(int.Parse(link[Rich.PageLink.Length..]));
        return true;
    }
}
