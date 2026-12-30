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

    /// <summary>Asks the chosen helper and writes the answer while it arrives. The page stays where it is: the answer has links to the ones it comes from.</summary>
    public async Task Ask(Session session, string question, Selection? about)
    {
        stop.Cancel();
        var mine = stop = new();
        var asked = Parts.Wrapped(question, "quoted");
        asked.Visible = question != "";
        Widget.Append(asked);
        var status = Parts.Wrapped("", "quiet", "small");
        var waiting = Parts.Down(4, Motion.TypingCat(), status);
        var answer = Parts.Wrapped("");
        answer.Selectable = true;
        answer.OnActivateLink += (_, link) => Open(link.Uri);
        Widget.Append(waiting);
        Follow(asked.Visible ? asked : waiting);
        var text = "";
        try
        {
            await session.Tutor.Answer(
                question,
                viewer.Current,
                about,
                last,
                status.SetText,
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

    /// <summary>Scrolls down while an answer grows, until its question is at the top.</summary>
    void Follow(Gtk.Widget question)
    {
        if ((Widget.GetAncestor(Gtk.ScrolledWindow.GetGType()) as Gtk.ScrolledWindow)?.Vadjustment is not { } bar)
            return;
        var place = Graphene.Rect.Zero();
        void Grown(Gtk.Adjustment sender, EventArgs args) =>
            // NOTE: the bar learns the new height before what is inside has its places, so those are looked at a moment later.
            Parts.Later(0, () =>
            {
                var gone = question.GetParent() is null || !question.ComputeBounds(Widget, out place);
                var lowest = bar.Upper - bar.PageSize;
                if (!gone)
                    bar.Value = Math.Min(place.GetY(), lowest);
                if (gone || place.GetY() <= lowest)
                    bar.OnChanged -= Grown;
            });
        bar.OnChanged += Grown;
    }

    bool Open(string link)
    {
        if (!link.StartsWith(Rich.PageLink))
            return false;
        viewer.GoTo(int.Parse(link[Rich.PageLink.Length..]));
        return true;
    }
}
