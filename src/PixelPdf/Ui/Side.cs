using PixelPdf.Ask;
using PixelPdf.Ask.Helpers;
using PixelPdf.Books;
using PixelPdf.Data;
using PixelPdf.Pdf;

namespace PixelPdf.Ui;

public enum Panel
{
    Page,
    Tips,
    Annotations,
    Contents,
    Pages,
}

/// <summary>The panel beside the page. It shows one thing at a time and only draws what is open.</summary>
sealed class Side
{
    public const int Wide = 320;
    const int ThumbWide = 124,
        TipLines = 6,
        MarkLines = 3,
        DeepestIndent = 4,
        IndentStep = 12,
        FilterLetters = 34;

    /// <summary>A row of a list, or the name of the chapter over the rows that follow.</summary>
    sealed record Row(string Heading, int Page = -1, double Y = 0, string Label = "", string Text = "", Mark? Mark = null);

    sealed record ContentsRow(Chapter Chapter, int Level, string Label);

    static readonly (string Name, Func<Mark, bool> Fits)[] Filters =
    [
        ("Comments", m => m.Number > 0),
        ("Typed", m => m.Kind == MarkKind.Text),
        ("Ticked", m => m.Deed is "ticked" or "circled"),
        ("Highlighted", m => m.Kind == MarkKind.Highlight && m.Number == 0),
        ("Crossed out", m => m.Kind == MarkKind.StrikeOut || m.Deed == "crossed out"),
        ("Underlined", m => m.Kind == MarkKind.Underline || m.Deed == "underlined"),
        ("Drawn", m => m.Kind == MarkKind.Ink && m.Deed == "" || m.Kind == MarkKind.Other),
    ];

    readonly Viewer viewer;
    readonly Gtk.Box inside = Parts.Down(0);
    readonly Listing<Row> rows;
    readonly Listing<ContentsRow> contents;
    readonly Listing<int> thumbs;
    Session? session;
    string filter = "";

    public Gtk.Widget Widget => inside;
    public Panel Showing { get; private set; } = Panel.Contents;

    public Side(Viewer viewer)
    {
        this.viewer = viewer;
        inside.AddCssClass("panel");
        inside.SetSizeRequest(Wide, -1);
        rows = new(Draw, Press);
        contents = new(Draw, row => viewer.GoTo(row.Chapter.Page, row.Chapter.Y));
        thumbs = new(Thumb, page => viewer.GoTo(page), grid: true);
    }

    public void Use(Session? open)
    {
        session = open;
        Refresh();
    }

    public void Show(Panel panel)
    {
        Showing = panel;
        Refresh();
    }

    public void Refresh()
    {
        inside.Empty();
        if (session is null)
            return;
        switch (Showing)
        {
            case Panel.Contents:
                ShowContents();
                break;
            case Panel.Annotations:
                ShowMarks();
                break;
            case Panel.Tips:
                ShowTips();
                break;
            case Panel.Page:
                ShowPage();
                break;
            case Panel.Pages:
                ShowThumbs();
                break;
        }
    }

    /// <summary>Draws the panel anew only when it depends on the page that is being read.</summary>
    public void PageTurned()
    {
        if (Showing == Panel.Page)
            Refresh();
        if (Showing == Panel.Pages && session is not null)
            thumbs.Show(viewer.Current);
    }

    void Head(string title, params Gtk.Widget[] below)
    {
        var head = Parts.Down(8, [Parts.Wrapped(title, "title"), .. below]);
        head.AddCssClass("head");
        inside.Append(head);
    }

    void List(Gtk.Widget list, bool any, string empty)
    {
        if (!any)
        {
            var words = Parts.Wrapped(empty, "quiet");
            words.AddCssClass("head");
            inside.Append(words);
            return;
        }
        inside.Append(list);
    }

    void ShowContents()
    {
        Head(session!.Book.Title);
        var all = new List<ContentsRow>();
        void Add(IEnumerable<Chapter> chapters, int level)
        {
            foreach (var chapter in chapters)
            {
                all.Add(new(chapter, level, session.Doc.Labels[chapter.Page]));
                Add(chapter.Inside, level + 1);
            }
        }
        Add(session.Insight.Chapters, 0);
        contents.Set(all);
        List(contents.Widget, all.Count > 0, session.Stage == Stage.Reading ? "Looking for a list of contents" : "This book has no contents");
    }

    (Gtk.Widget, bool) Draw(ContentsRow row)
    {
        var title = Parts.Wrapped(row.Chapter.Title, row.Level == 0 ? "strong" : "quiet");
        (title.Hexpand, title.MarginStart) = (true, Math.Clamp(row.Level - 1, 0, DeepestIndent) * IndentStep);
        var page = Parts.Words(row.Label, "quiet");
        page.Valign = Gtk.Align.Start;
        var line = Parts.Across(12, title, page);
        line.AddCssClass("item");
        if (row.Level == 0 && row.Chapter.Inside.Count > 0)
            line.MarginTop = 12;
        return (line, true);
    }

    void ShowMarks()
    {
        var all = session!.Doc.Marks.SelectMany(page => Tutor.AsRead(page ?? [])).ToList();
        var fitting = Filters.Where(f => all.Any(f.Fits)).ToList();
        if (fitting.All(f => f.Name != filter))
            filter = fitting.FirstOrDefault().Name ?? "";
        var lines = Parts.Down(2);
        var room = 0;
        foreach (var (name, _) in fitting)
        {
            var button = Gtk.Button.NewWithLabel(name);
            button.AddCssClass("filter");
            button.Look("on", name == filter);
            button.OnClicked += (_, _) =>
            {
                filter = name;
                Refresh();
            };
            if (room < name.Length)
            {
                lines.Append(Parts.Across(16));
                room = FilterLetters;
            }
            ((Gtk.Box)lines.GetLastChild()!).Append(button);
            room -= name.Length + 2;
        }
        Head("Annotations", lines);
        var chosen = fitting.FirstOrDefault(f => f.Name == filter).Fits;
        rows.Set(
            chosen is null
                ? []
                : Grouped(
                    all.Where(chosen)
                        .Select(m => new Row(
                            "",
                            m.Page,
                            m.Bounds.Y0,
                            m.Text == "" ? m.Deed : m.Words,
                            m.Text != "" ? m.Text
                                : m.Words != "" ? m.Words
                                : "Drawing",
                            m
                        ))
                )
        );
        List(rows.Widget, all.Count > 0, "No annotations yet");
    }

    void ShowTips()
    {
        Head("Tips");
        List<Row> all;
        lock (session!.Insight.Studies)
            all = [.. session.Insight.Studies.OrderBy(s => s.Key).SelectMany(s => s.Value.Tips.Select(t => new Row("", s.Key, 0, t.Kind, t.Text)))];
        rows.Set(Grouped(all));
        List(
            rows.Widget,
            all.Count > 0,
            session.Stage switch
            {
                Stage.Waiting => $"Tips appear here once the pages are studied. {Choice.ForStudy.Away}.",
                Stage.Paused => "Tips appear here once the pages are studied. Studying is paused.",
                Stage.Ready => "No tips in this book",
                _ => "Tips appear here while the pages are studied",
            }
        );
    }

    /// <summary>Puts the name of its chapter over the first row of each.</summary>
    List<Row> Grouped(IEnumerable<Row> all)
    {
        var grouped = new List<Row>();
        var chapter = "";
        foreach (var row in all)
        {
            var name = session!.Insight.SectionOf(row.Page);
            if (name != "" && name != chapter)
                grouped.Add(new(name));
            chapter = name;
            grouped.Add(row);
        }
        return grouped;
    }

    (Gtk.Widget, bool) Draw(Row row)
    {
        if (row.Heading != "")
        {
            var heading = Parts.Wrapped(row.Heading, "section", "item");
            heading.MarginTop = 8;
            return (heading, false);
        }
        var head = Parts.Across(8);
        if (row.Mark is { Number: > 0 } numbered)
        {
            var badge = Gtk.Label.New($"{numbered.Number}");
            badge.AddCssClass("number");
            head.Append(badge);
        }
        head.Append(Parts.Words($"p. {session!.Doc.Labels[row.Page]}", "accent", "small"));
        var label = Parts.Words(row.Label.ReplaceLineEndings(" "), "quiet", "small");
        label.Ellipsize = Pango.EllipsizeMode.End;
        head.Append(label);
        var text = Parts.Wrapped(row.Text);
        (text.Lines, text.Ellipsize) = (row.Mark is null ? TipLines : MarkLines, Pango.EllipsizeMode.End);
        var all = Parts.Down(2, head, text);
        all.AddCssClass("item");
        return (all, true);
    }

    void Press(Row row)
    {
        if (row.Mark is { } mark)
            viewer.ShowMark(mark);
        else
            viewer.GoTo(row.Page, row.Y);
    }

    /// <summary>What is known about the page being read: what it teaches, its pictures, tips, links and annotations.</summary>
    void ShowPage()
    {
        var (page, doc) = (viewer.Current, session!.Doc);
        Study? study;
        lock (session.Insight.Studies)
            study = session.Insight.Studies.GetValueOrDefault(page);
        Head(study is { Title: not "" } ? study.Title : session.Insight.ChapterOf(page)?.Title ?? $"Page {doc.Labels[page]}");
        var facts = Parts.Down(14);
        facts.AddCssClass("head");
        if (study is not null)
        {
            facts.Append(Parts.Wrapped(study.Summary));
            foreach (var visual in study.Visuals)
                facts.Append(Fact("area", Parts.Wrapped(visual.Description), Parts.Wrapped(visual.ReadableValues, "quiet")));
            foreach (var tip in study.Tips)
                facts.Append(Fact("tips", Parts.Wrapped(tip.Text)));
        }
        else
            facts.Append(
                Parts.Wrapped(session.Stage == Stage.Ready ? "Nothing is written down about this page" : "This page has not been studied yet", "quiet")
            );
        if (doc.Known(page) is { } info)
            foreach (
                var (words, jump) in session
                    .Insight.Mentions(page, info.Text)
                    .Where(j => j.Page is not null)
                    .Select(j => (info.Text.Inside(Area.Around(j.Places)), j))
                    .DistinctBy(j => j.Item1.ToLowerInvariant())
            )
            {
                var link = Gtk.Button.NewWithLabel($"{words}, p. {doc.Labels[jump.Page!.Value]}");
                link.AddCssClass("plain");
                link.Halign = Gtk.Align.Start;
                link.OnClicked += (_, _) => viewer.GoTo(jump.Page.Value, jump.Y);
                facts.Append(Fact("next", link));
            }
        foreach (var mark in Tutor.AsRead(doc.Marks[page] ?? []))
            if (Ask.Tutor.Describe(mark) is { Length: > 0 } words)
                facts.Append(Fact(mark.Number > 0 ? "notes" : "draw", Parts.Wrapped(char.ToUpper(words[0]) + words[1..])));
        var scroller = Parts.Scrolled(facts);
        scroller.AddCssClass("list");
        inside.Append(scroller);
    }

    static Gtk.Box Fact(string icon, params Gtk.Widget[] body)
    {
        var picture = Parts.Picture(icon);
        (picture.PixelSize, picture.Valign, picture.MarginTop) = (18, Gtk.Align.Start, 3);
        picture.AddCssClass("quiet");
        var words = Parts.Down(4, body);
        words.Hexpand = true;
        return Parts.Across(12, picture, words);
    }

    void ShowThumbs()
    {
        Head("Pages");
        thumbs.Set([.. Enumerable.Range(0, session!.Doc.Count)], anew: true);
        List(thumbs.Widget, true, "");
        GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
        {
            thumbs.Show(viewer.Current);
            return false;
        });
    }

    (Gtk.Widget, bool) Thumb(int page)
    {
        var (doc, picture) = (session!.Doc, Gtk.Picture.New());
        var tall = (int)Math.Clamp(ThumbWide * doc.Sizes[page].H / doc.Sizes[page].W, ThumbWide / 3.0, ThumbWide * 2.0);
        picture.SetSizeRequest(ThumbWide, tall);
        picture.AddCssClass("thumb");
        (picture.CanShrink, picture.Halign) = (true, Gtk.Align.Center);
        // NOTE: a page that is scrolled past before its turn is not drawn at all.
        var stop = new CancellationTokenSource();
        picture.OnUnrealize += (_, _) => stop.Cancel();
        // NOTE: twice the size on every screen. One at 100% halves it cleanly, and a scaled one, or another the window moves to, stays sharp.
        const int Dots = 2;
        Parts.Go(
            async () =>
            {
                var pixels = await doc.DrawSmall(Rank.Small, page, ThumbWide * Dots, tall * Dots, true, stop.Token);
                if (!stop.IsCancellationRequested)
                    picture.SetPaintable(Parts.Texture(pixels, ThumbWide * Dots, tall * Dots));
            },
            _ => { }
        );
        var name = Parts.Across(6, Parts.Words(doc.Labels[page], "quiet", "small"));
        name.Halign = Gtk.Align.Center;
        if (session.Tracker.IsRead(page))
        {
            var tick = Parts.Picture("check");
            tick.PixelSize = 14;
            tick.AddCssClass("accent");
            tick.TooltipText = "Read";
            name.Append(tick);
        }
        var all = Parts.Down(4, picture, name);
        all.Look("here", page == viewer.Current);
        return (all, true);
    }
}
