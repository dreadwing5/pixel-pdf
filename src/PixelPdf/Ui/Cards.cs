using PixelPdf.Ask;
using PixelPdf.Books;
using PixelPdf.Pdf;

namespace PixelPdf.Ui;

/// <summary>The small panels that open beside something on a page: what to do with a selection, a question about it, a comment, or an annotation.</summary>
sealed class Cards
{
    const int AskWide = 440,
        AskTallest = 260,
        CommentWide = 300,
        CommentTallest = 240,
        LongestQuote = 160;

    readonly Viewer viewer;
    readonly Action<string> say;
    readonly Conversation talk;
    Session? session;
    Gtk.Widget? shown;
    Action? finish;

    public Cards(Viewer viewer, Action<string> say)
    {
        (this.viewer, this.say, talk) = (viewer, say, new(viewer));
        viewer.Leaving += Close;
        viewer.Selected += OfferSelection;
        viewer.AreaMarked += OfferArea;
        viewer.MarkChosen += OfferMark;
        viewer.CommentPressed += Comment;
    }

    public bool IsOpen => shown is not null;

    public void Use(Session? open)
    {
        Close();
        session = open;
    }

    /// <summary>Closes the open panel and keeps what was written in it.</summary>
    public void Close()
    {
        if (shown is null)
            return;
        var (panel, keep) = (shown, finish);
        (shown, finish) = (null, null);
        talk.Clear();
        viewer.Sink(panel);
        keep?.Invoke();
    }

    void Show(Gtk.Widget panel, int page, Area place, Action? atEnd = null)
    {
        Close();
        panel.AddCssClass("float");
        (shown, finish) = (panel, atEnd);
        viewer.Float(panel, page, place);
    }

    static Gtk.Box Strip(params Gtk.Widget[] inside)
    {
        var strip = Parts.Across(0, inside);
        strip.AddCssClass("strip");
        return strip;
    }

    void OfferSelection()
    {
        Close();
        if (viewer.IsBusy || viewer.SelectedPlace() is not var (page, place))
            return;
        Gtk.Button Mark(string icon, string tip, MarkKind kind) => Parts.Icon(icon, tip, () =>
            {
                Close();
                viewer.MarkSelection(kind);
            });
        var strip = Strip(
            Parts.Icon("ask", "Ask", () => Ask(new(page, viewer.SelectedText, null), place)),
            Parts.Icon("notes", "Annotate", () => Write("", 0, page, place, text => viewer.MarkSelection(MarkKind.Highlight, text), null)),
            Mark("highlight", "Highlight", MarkKind.Highlight),
            Mark("underline", "Underline", MarkKind.Underline),
            Mark("strike", "Cross out", MarkKind.StrikeOut),
            Parts.Icon("copy", "Copy (Ctrl+C)", () =>
            {
                Copy();
                Close();
            })
        );
        Show(strip, page, place);
    }

    public void Copy()
    {
        var text = viewer.Chosen is { Text: not "" } mark ? mark.Text : viewer.SelectedText;
        if (text != "")
            Gdk.Display.GetDefault()!.GetClipboard().SetText(text);
    }

    void OfferArea(int page, Area area) =>
        Show(
            Strip(
                Parts.Icon("ask", "Ask", () => Ask(new(page, "", area), area)),
                Parts.Icon("notes", "Annotate", () => Write("", 0, page, area, text => viewer.MarkArea(page, area, text), null)),
                Parts.Icon("copy", "Copy as a picture", () => Parts.Go(() => CopyArea(page, area), say))
            ),
            page,
            area
        );

    async Task CopyArea(int page, Area area)
    {
        const double Pixels = 3_000_000;
        var png = await Viewer.Picture(session!.Doc, page, area, Pixels);
        using var bytes = GLib.Bytes.New(png);
        Gdk.Display.GetDefault()!.GetClipboard().SetTexture(Gdk.Texture.NewFromBytes(bytes));
        viewer.ClearSelection();
        Close();
        say("Copied as a picture");
    }

    void OfferMark()
    {
        Close();
        if (viewer.Chosen is not { } mark)
            return;
        var strip = Strip();
        if (Viewer.CanColour(mark))
            foreach (var (colour, name) in mark.Kind == MarkKind.Highlight || mark.Opacity < 1 ? Palette.Markers : Palette.Inks)
                strip.Append(Palette.Square(colour, name, colour == mark.Colour, () => viewer.Recolour(colour)));
        if (mark.Kind is not (MarkKind.Text or MarkKind.Other))
            strip.Append(Parts.Icon("notes", "Annotate", () => Comment(mark)));
        strip.Append(Parts.Icon("remove", "Remove (Delete)", () => viewer.Erase(mark)));
        Show(strip, mark.Page, mark.Bounds);
    }

    /// <summary>Opens the comment of an annotation to read or change it.</summary>
    public void Comment(Mark mark) =>
        Write(
            mark.Text,
            mark.Number,
            mark.Page,
            mark.Rows.Length > 0 ? Area.Around(mark.Rows) : mark.Bounds,
            text => viewer.Comment(mark, text),
            () => viewer.Comment(mark, "")
        );

    void Write(string text, int number, int page, Area place, Action<string> keep, Action? remove)
    {
        var box = Gtk.TextView.New();
        box.AddCssClass("comment");
        (box.WrapMode, box.Hexpand, box.Buffer!.Text) = (Gtk.WrapMode.WordChar, true, text);
        var scroller = Parts.Scrolled(box, CommentTallest);
        (scroller.MinContentHeight, scroller.Hexpand) = (72, true);
        var buttons = Parts.Down(0);
        if (remove is not null)
            buttons.Append(Parts.Icon("remove", "Remove", () =>
                {
                    finish = null;
                    Close();
                    remove();
                }));
        buttons.Append(Parts.Icon("close", "Keep and close (Esc)", Close));
        var card = Parts.Across(10);
        if (number > 0)
        {
            var badge = Gtk.Label.New($"{number}");
            badge.AddCssClass("number");
            badge.Valign = Gtk.Align.Start;
            card.Append(badge);
        }
        card.Append(scroller);
        card.Append(buttons);
        card.AddCssClass("card");
        card.SetSizeRequest(CommentWide, -1);
        Show(card, page, place, () =>
        {
            var written = (box.Buffer!.Text ?? "").Trim();
            if (written != "" || number > 0)
                keep(written);
            viewer.ClearSelection();
        });
        box.GrabFocus();
    }

    void Ask(Selection about, Area place)
    {
        var quote = Parts.Wrapped(
            about.Words.Length > LongestQuote ? $"“{about.Words[..LongestQuote].ReplaceLineEndings(" ")}…”" : $"“{about.Words.ReplaceLineEndings(" ")}”",
            "quoted"
        );
        (quote.Hexpand, quote.Visible) = (true, about.Words != "");
        var entry = Gtk.Entry.New();
        (entry.PlaceholderText, entry.Hexpand, entry.HasFrame) = ("Ask, or press Enter", true, false);
        var line = Parts.Across(0, entry);
        line.AddCssClass("asking");
        line.Hexpand = true;
        var reply = Parts.Scrolled(talk.Widget, AskTallest);
        reply.Visible = false;
        void Send()
        {
            var question = entry.GetText().Trim();
            entry.SetText("");
            reply.Visible = true;
            Parts.Go(() => talk.Ask(session!, question, about, _ => { }), say);
        }
        entry.OnActivate += (_, _) => Send();
        line.Append(Parts.Icon("send", "Ask (Enter)", Send));
        var close = Parts.Icon("close", "Close (Esc)", Close);
        close.Valign = Gtk.Align.Start;
        var card = Parts.Down(8, Parts.Across(4, quote.Visible ? quote : line, close));
        if (quote.Visible)
            card.Append(line);
        card.Append(reply);
        card.AddCssClass("card");
        card.SetSizeRequest(AskWide, -1);
        Show(card, about.Page, place, () =>
        {
            reply.SetChild(null);
            viewer.ClearSelection();
        });
        entry.GrabFocus();
    }
}
