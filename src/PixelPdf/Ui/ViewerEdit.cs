using PixelPdf.Data;
using PixelPdf.Pdf;

namespace PixelPdf.Ui;

/// <summary>This part changes annotations, remembers each change for undo, and holds the widgets that stay beside a place on a page.</summary>
public sealed partial class Viewer
{
    const double FloatGap = 10,
        FloatEdge = 8,
        TextInset = 2;
    const int CaretRoom = 4;

    readonly Dictionary<Gtk.Widget, (int Page, Area Place, bool Over)> floats = [];
    readonly List<(Mark? Before, Mark? After, int Version)> waiting = [];
    readonly Stack<(Mark? Before, Mark? After)[]> done = new(),
        undone = new();

    Gtk.TextView? typing;
    (int Page, double X, double Y, Mark? Before) typingAt;

    static Settings Choices => Store.Settings;

    public bool CanUndo => done.Count > 0;
    public bool CanRedo => undone.Count > 0;

    /// <summary>An annotation or a form field changed, so there is something to save.</summary>
    public event Action? Edited;

    void Touched() => Edited?.Invoke();

    /// <summary>Makes changes that one undo takes back together.</summary>
    void Do(params (Mark? Before, Mark? After)[] steps)
    {
        foreach (var (before, after) in steps)
            Change(before, after);
        Remember(steps);
    }

    void Remember((Mark? Before, Mark? After)[] steps)
    {
        if (steps.Length == 0)
            return;
        done.Push(steps);
        undone.Clear();
        Touched();
    }

    void Change(Mark? before, Mark? after)
    {
        var page = (after ?? before)!.Page;
        waiting.Add((before, after, versions[page] + 1));
        Parts.Go(
            async () =>
            {
                await doc!.Change(before, after);
                Edited?.Invoke();
            },
            Tell
        );
        if (before is not null && before.Page != page)
            Redraw(before.Page);
        Redraw(page);
    }

    void Redraw(int page)
    {
        versions[page]++;
        Draw(page);
        glass.QueueDraw();
    }

    /// <summary>The page now shows these changes itself, so they need no drawing over it.</summary>
    void Settle(int page, int version) => waiting.RemoveAll(w => (w.After ?? w.Before)!.Page == page && w.Version <= version);

    public void Undo() => Replay(done, undone, step => (step.After, step.Before));

    public void Redo() => Replay(undone, done, step => step);

    void Replay(
        Stack<(Mark? Before, Mark? After)[]> from,
        Stack<(Mark? Before, Mark? After)[]> to,
        Func<(Mark? Before, Mark? After), (Mark? Before, Mark? After)> way
    )
    {
        FinishTyping();
        if (!from.TryPop(out var steps))
            return;
        to.Push(steps);
        Choose(null);
        foreach (var step in steps.Select(way))
            Change(step.Before, step.After);
        if (steps[0] is var first && (first.After ?? first.Before) is { } shown)
            Reveal(shown.Page, shown.Bounds);
    }

    void ForgetEdits()
    {
        FinishTyping();
        foreach (var widget in floats.Keys.ToList())
            Sink(widget);
        (anchor, head, box, stroke, chosen, moving, inField) = (null, null, null, null, null, null, false);
        waiting.Clear();
        links.Clear();
        hits.Clear();
        done.Clear();
        undone.Clear();
    }

    Mark Inked(int page, double[] points)
    {
        var marker = Tool == Tool.Highlight;
        var width = marker ? MarkerWidth : Choices.PenWidth;
        var place = Area.Around(points.Chunk(2).Select(p => new Area(p[0], p[1], p[0], p[1]))).Grow(width / 2 + 1);
        return new(Mark.NewId(), page, MarkKind.Ink, marker ? Choices.HighlightColour : Choices.PenColour, place)
        {
            Width = width,
            Opacity = marker ? MarkerOpacity : 1,
            Strokes = [points],
        };
    }

    void EraseAt(double x, double y)
    {
        var (page, px, py) = FromCanvas(Left + x, Top + y);
        foreach (var mark in (doc!.Marks[page] ?? []).Where(m => m.Touches(px, py, EraserReach / Zoom) && erasing.All(e => e.Before!.Id != m.Id)).ToList())
        {
            erasing.Add((mark, null));
            Change(mark, null);
        }
    }

    /// <summary>Brings an annotation into view and chooses it.</summary>
    public void ShowMark(Mark mark)
    {
        if (Tool != Tool.Select)
            Use(Tool.Select);
        if (!ShowMarks)
            SetShowMarks(true);
        GoTo(mark.Page, mark.Bounds.Y0);
        Reveal(mark.Page, mark.Bounds);
        if (mark.Number > 0)
            CommentPressed?.Invoke(mark);
        else
            Choose(mark);
    }

    public void Erase(Mark mark)
    {
        Choose(null);
        Do((mark, null));
    }

    // NOTE: marks of kinds this app does not draw itself, such as stamps, would lose their look when written again.
    static bool CanMove(Mark mark) => mark.Kind is MarkKind.Ink or MarkKind.Text or MarkKind.Box;

    public static bool CanColour(Mark mark) => mark.Kind != MarkKind.Other;

    void Move(Mark mark, double dx, double dy)
    {
        var moved = Dressed(mark.Moved(dx, dy));
        Do((mark, moved));
        Choose(moved);
    }

    /// <summary>Text from another program has no letter shapes yet. It gets them when it changes here.</summary>
    static Mark Dressed(Mark mark)
    {
        if (mark.Kind != MarkKind.Text || mark.Letters is not null)
            return mark;
        var (letters, place) = Lettering.Shape(mark.Text, mark.Font == "" ? "plain" : mark.Font, mark.Size, mark.Bounds.X0 + TextInset, mark.Bounds.Y0);
        return mark with { Letters = letters, Bounds = place };
    }

    public void Recolour(uint colour)
    {
        if (chosen is not { } mark || !CanColour(mark) || mark.Colour == colour)
            return;
        var after = Dressed(mark) with { Colour = colour };
        Do((mark, after));
        Choose(after);
    }

    /// <summary>Marks the selected words, one annotation for each page. With a comment, the first one carries it under a new number.</summary>
    public void MarkSelection(MarkKind kind, string comment = "")
    {
        var marks = new List<(Mark?, Mark?)>();
        foreach (var n in SelectedPages())
        {
            if (doc!.Known(n)?.Text is not { } text || SelectedOn(n) is not var (from, to) || text.Rows(from, to) is not { Count: > 0 } rows)
                continue;
            var mark = new Mark(Mark.NewId(), n, kind, kind == MarkKind.Highlight ? Choices.HighlightColour : Choices.PenColour, Area.Around(rows))
            {
                Rows = [.. rows],
            };
            marks.Add((null, comment != "" && marks.Count == 0 ? mark with { Text = comment, Number = NextNumber() } : mark));
        }
        ClearSelection();
        Do([.. marks]);
    }

    public void MarkArea(int page, Area area, string comment)
    {
        ClearSelection();
        Do((null, new Mark(Mark.NewId(), page, MarkKind.Box, HereColour, area) { Text = comment, Number = NextNumber() }));
    }

    int NextNumber() => 1 + doc!.Marks.Max(page => page?.Max(m => (int?)m.Number) ?? 0);

    /// <summary>Changes the comment of an annotation. An empty one takes the comment and its number away.</summary>
    public void Comment(Mark mark, string comment)
    {
        if (comment == mark.Text)
            return;
        if (comment == "" && mark.Kind == MarkKind.Box)
            Do((mark, null));
        else
            Do(
                (
                    mark,
                    mark with
                    {
                        Text = comment,
                        Number =
                            comment == "" ? 0
                            : mark.Number > 0 ? mark.Number
                            : NextNumber(),
                    }
                )
            );
        Choose(null);
    }

    void PressToType(int page, double x, double y)
    {
        if (MarkAt(page, x, y) is { Kind: MarkKind.Text } mark)
            StartTyping(mark);
        else
            StartTyping(page, x, y - Choices.TextSize / 2, null);
    }

    void StartTyping(Mark mark)
    {
        (Choices.TextFont, Choices.TextSize, Choices.TextColour) = (mark.Font == "" ? "plain" : mark.Font, mark.Size, mark.Colour);
        Choose(null);
        StartTyping(mark.Page, mark.Bounds.X0 + TextInset, mark.Bounds.Y0 + 1, mark);
        ToolChanged?.Invoke();
    }

    void StartTyping(int page, double x, double y, Mark? before)
    {
        typingAt = (page, x, y, before);
        typing = Gtk.TextView.New();
        typing.AddCssClass("typing");
        typing.Buffer!.Text = before?.Text ?? "";
        StyleTyping();
        typing.Buffer.OnChanged += (_, _) => FitTyping();
        Float(typing, page, new(x, y, x, y), over: true);
        typing.GrabFocus();
    }

    public bool IsTyping => typing is not null;

    /// <summary>Gives the text being typed the font, size and colour that are chosen now.</summary>
    public void StyleTyping()
    {
        Theme.SetTyping(Lettering.Family(Choices.TextFont), Choices.TextSize * Zoom, Choices.TextColour);
        FitTyping();
    }

    void FitTyping()
    {
        if (typing is not { } box)
            return;
        // NOTE: a text view that floats does not ask for more room by itself while words are added.
        box.CreatePangoLayout(box.Buffer!.Text ?? "").GetPixelSize(out var wide, out var tall);
        box.SetSizeRequest(wide + CaretRoom, tall);
    }

    public void FinishTyping()
    {
        if (typing is not { } box)
            return;
        typing = null;
        var text = (box.Buffer!.Text ?? "").Trim('\n');
        Sink(box);
        var (page, x, y, before) = typingAt;
        if (string.IsNullOrWhiteSpace(text))
        {
            if (before is not null)
                Do((before, null));
            return;
        }
        var (letters, place) = Lettering.Shape(text, Choices.TextFont, Choices.TextSize, x, y);
        var mark = new Mark(before?.Id ?? Mark.NewId(), page, MarkKind.Text, Choices.TextColour, place)
        {
            Text = text,
            Font = Choices.TextFont,
            Size = Choices.TextSize,
            Letters = letters,
        };
        if (before is null || (before.Text, before.Font, before.Size, before.Colour) != (mark.Text, mark.Font, mark.Size, mark.Colour))
            Do((before, mark));
    }

    /// <summary>Shows a widget beside a place on a page, or right over it, and keeps it there while the page moves.</summary>
    public void Float(Gtk.Widget widget, int page, Area place, bool over = false)
    {
        widget.Halign = Gtk.Align.Start;
        widget.Valign = Gtk.Align.Start;
        if (!floats.ContainsKey(widget))
            root.AddOverlay(widget);
        floats[widget] = (page, place, over);
        PlaceFloats();
    }

    public void Sink(Gtk.Widget widget)
    {
        if (floats.Remove(widget))
            root.RemoveOverlay(widget);
    }

    void PlaceFloats()
    {
        if (doc is null)
            return;
        foreach (var (widget, (page, place, over)) in floats)
        {
            var at = ToView(page, place);
            widget.Opacity = at.Y1 < 0 || at.Y0 > ViewHeight ? 0 : 1;
            widget.CanTarget = widget.Opacity > 0;
            widget.Measure(Gtk.Orientation.Horizontal, -1, out _, out var wide, out _, out _);
            widget.Measure(Gtk.Orientation.Vertical, wide, out _, out var tall, out _, out _);
            // NOTE: margins count as part of what is measured, so they are taken off again.
            wide -= widget.MarginStart;
            tall -= widget.MarginTop;
            var y =
                over ? at.Y0
                : at.Y1 + FloatGap + tall < ViewHeight ? at.Y1 + FloatGap
                : at.Y0 - FloatGap - tall;
            widget.MarginStart = (int)Math.Clamp(at.X0, over ? 0 : FloatEdge, Math.Max(FloatEdge, ViewWidth - wide - FloatEdge));
            widget.MarginTop = (int)Math.Clamp(y, over ? 0 : FloatEdge, Math.Max(FloatEdge, ViewHeight - tall - FloatEdge));
        }
        if (typing is not null)
            StyleTyping();
    }
}
