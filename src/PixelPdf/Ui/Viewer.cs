using PixelPdf.Ask;
using PixelPdf.Pdf;

namespace PixelPdf.Ui;

public enum Tool
{
    Select,
    Pan,
    Area,
    Pen,
    Highlight,
    Text,
    Erase,
}

public enum Fit
{
    None,
    Width,
    Page,
}

/// <summary>Shows the pages of a document one below the other. This part places, draws and scrolls them.</summary>
public sealed partial class Viewer
{
    const double Gap = 12,
        Margin = 20,
        LeastZoom = 0.1,
        MostZoom = 8,
        ZoomStep = 1.15;

    // NOTE: above this many pixels a page is drawn coarsely, with a sharp patch over the part on screen.
    const double MostPixels = 7_000_000,
        PatchMargin = 0.35;
    const uint SettleMs = 70;

    /// <summary>The drawn copy of one page on the canvas.</summary>
    sealed class Sheet(Gtk.Picture picture)
    {
        public Gtk.Picture Picture => picture;
        public Gtk.Picture? Patch;
        public (int W, int H, int Turn, bool Marks, int Version, string? Without) Drawn,
            Asked;
        public (int X, int Y, int W, int H, int Full, int Version, bool Marks, int Turn, string? Without) PatchAsked;
        public CancellationTokenSource Stop = new(),
            StopPatch = new();
    }

    readonly Gtk.Overlay root = Gtk.Overlay.New();
    readonly Gtk.ScrolledWindow scroller = Gtk.ScrolledWindow.New();
    readonly Gtk.Viewport window = Gtk.Viewport.New(null, null);
    readonly Gtk.Fixed canvas = Gtk.Fixed.New();
    readonly Gtk.DrawingArea glass = Gtk.DrawingArea.New();
    readonly Dictionary<int, Sheet> sheets = [];
    readonly List<(int Page, double Y)> back = [],
        forward = [];

    Document? doc;
    Insight? insight;
    (double X, double Y, double W, double H)[] places = [];
    int[] versions = [];
    int[] words = [];
    int current = -1;
    uint settling;
    bool arranging;

    /// <summary>Where to open the book, until the window has a size to place its pages in.</summary>
    (int Page, double Down)? opening;

    public Gtk.Widget Widget => root;
    public Document? Doc => doc;
    public double Zoom { get; private set; } = 1;
    public Fit Fitting { get; private set; } = Fit.Width;
    public bool TwoUp { get; private set; }
    public int Turn { get; private set; }
    public bool ShowMarks { get; private set; } = true;
    public int Current => Math.Max(0, current);

    public event Action? Moved,
        Zoomed;
    public event Action<string>? Problem;

    double Left => scroller.Hadjustment!.Value;
    double Top => scroller.Vadjustment!.Value;
    double ViewWidth => Math.Max(1, glass.GetWidth());
    double ViewHeight => Math.Max(1, glass.GetHeight());

    // NOTE: the exact scale, such as 1.25, because GTK's scale factor is rounded up.
    double Density => canvas.GetNative()?.GetSurface()?.GetScale() ?? 1;

    public Viewer()
    {
        canvas.AddCssClass("desk");
        canvas.Focusable = true;
        window.ScrollToFocus = false;
        window.SetChild(canvas);
        scroller.SetChild(window);
        glass.CanTarget = false;
        glass.SetDrawFunc((_, on, _, _) => Paint(on));
        glass.OnResize += (_, _) => GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_HIGH_IDLE, () =>
            {
                Arrange();
                return false;
            });
        root.SetChild(scroller);
        root.AddOverlay(glass);
        scroller.Vadjustment!.OnValueChanged += (_, _) => Scrolled();
        scroller.Hadjustment!.OnValueChanged += (_, _) => Scrolled();
        Theme.Changed += glass.QueueDraw;
        Listen();
    }

    public void Show(Document document, Insight known, Data.Book book)
    {
        Clear();
        (doc, insight) = (document, known);
        (versions, words, places) = (new int[doc.Count], new int[doc.Count], new (double, double, double, double)[doc.Count]);
        Array.Fill(words, -1);
        (TwoUp, Turn, Fitting) = (
            book.TwoUp,
            book.Turn,
            book.Fit switch
            {
                "page" => Fit.Page,
                "none" => Fit.None,
                _ => Fit.Width,
            }
        );
        if (Fitting == Fit.None && book.Zoom > 0)
            Zoom = Math.Clamp(book.Zoom, LeastZoom, MostZoom);
        opening = (Math.Clamp(book.Page, 0, doc.Count - 1), book.Down);
        Arrange();
    }

    public void Clear()
    {
        foreach (var n in sheets.Keys.ToList())
            Drop(n);
        (doc, opening) = (null, null);
        current = -1;
        back.Clear();
        forward.Clear();
        ForgetEdits();
    }

    (double W, double H) Seen(int n) => Turn % 2 == 0 ? doc!.Sizes[n] : (doc!.Sizes[n].H, doc.Sizes[n].W);

    IEnumerable<int[]> RowsOfPages() => TwoUp ? Enumerable.Range(0, doc!.Count).Chunk(2) : Enumerable.Range(0, doc!.Count).Select(n => new[] { n });

    /// <summary>Places every page for the current zoom, keeping the same spot of the book at the top of the view.</summary>
    void Arrange()
    {
        if (doc is null || arranging || glass.GetWidth() == 0)
            return;
        if (opening is var (first, down))
        {
            opening = null;
            current = first;
            Arrange();
            GoTo(first, down, remember: false);
            return;
        }
        arranging = true;
        var (page, x, y) = places[Current].W > 0 ? FromCanvas(Left + ViewWidth / 2, Top + Gap) : (0, 0, 0);
        var known = places[Current].W > 0;
        if (Fitting != Fit.None)
            Zoom = FittingZoom();
        PlacePages();
        if (known)
        {
            var (cx, cy) = ToCanvas(page, x, y);
            ScrollTo(cx - ViewWidth / 2, cy - Gap);
        }
        if (Fitting != Fit.None || !known)
            Centre();
        arranging = false;
        Scrolled();
        Zoomed?.Invoke();
    }

    /// <summary>Puts the pages in the middle of the view. They can stand off it when another page of the book is wider.</summary>
    void Centre() => scroller.Hadjustment!.Value = (scroller.Hadjustment.Upper - ViewWidth) / 2;

    double FittingZoom()
    {
        var row = TwoUp ? new[] { Current / 2 * 2, Current / 2 * 2 + 1 }.Where(n => n < doc!.Count).ToArray() : [Current];
        // NOTE: fits the usual page and not the widest one, so one fold-out map does not shrink the whole book.
        var wide = row.Sum(n => Seen(n).W);
        var tall = row.Max(n => Seen(n).H);
        var room = (ViewWidth - 2 * Margin - (row.Length - 1) * Gap) / wide;
        return Math.Clamp(Fitting == Fit.Page ? Math.Min(room, (ViewHeight - 2 * Gap) / tall) : room, LeastZoom, MostZoom);
    }

    void PlacePages()
    {
        var rows = RowsOfPages().ToList();
        var width = Math.Max(ViewWidth, rows.Max(r => r.Sum(n => Seen(n).W) * Zoom + (r.Length - 1) * Gap) + 2 * Margin);
        var y = Gap;
        foreach (var row in rows)
        {
            var tall = row.Max(n => Seen(n).H) * Zoom;
            var x = (width - row.Sum(n => Seen(n).W) * Zoom - (row.Length - 1) * Gap) / 2;
            foreach (var n in row)
            {
                var (w, h) = (Math.Round(Seen(n).W * Zoom), Math.Round(Seen(n).H * Zoom));
                places[n] = (Math.Round(x), Math.Round(y + (tall - h) / 2), w, h);
                x += w + Gap;
            }
            y += tall + Gap;
        }
        canvas.SetSizeRequest((int)width, (int)Math.Max(y, ViewHeight));
        // NOTE: GTK learns the new size only at the next layout. Telling the scroll bars now lets the view jump there at once.
        Stretch(scroller.Hadjustment!, width, ViewWidth);
        Stretch(scroller.Vadjustment!, Math.Max(y, ViewHeight), ViewHeight);
        foreach (var (n, sheet) in sheets)
            Put(n, sheet);
    }

    static void Stretch(Gtk.Adjustment bar, double upper, double page) =>
        bar.Configure(Math.Clamp(bar.Value, 0, Math.Max(0, upper - page)), 0, upper, page * 0.1, page * 0.9, page);

    void ScrollTo(double x, double y)
    {
        scroller.Hadjustment!.Value = x;
        scroller.Vadjustment!.Value = y;
    }

    (double X, double Y) ToCanvas(int n, double x, double y)
    {
        var (w, h) = doc!.Sizes[n];
        var (tx, ty) = Turn switch
        {
            1 => (h - y, x),
            2 => (w - x, h - y),
            3 => (y, w - x),
            _ => (x, y),
        };
        return (places[n].X + tx * Zoom, places[n].Y + ty * Zoom);
    }

    /// <summary>The nearest page to a spot on the canvas, and the spot in that page's points. It may lie outside the page.</summary>
    (int Page, double X, double Y) FromCanvas(double cx, double cy)
    {
        var n = PageAt(cx, cy);
        var (w, h) = doc!.Sizes[n];
        var (tx, ty) = ((cx - places[n].X) / Zoom, (cy - places[n].Y) / Zoom);
        var (x, y) = Turn switch
        {
            1 => (ty, h - tx),
            2 => (w - tx, h - ty),
            3 => (w - ty, tx),
            _ => (tx, ty),
        };
        return (n, x, y);
    }

    int PageAt(double cx, double cy)
    {
        var (low, high) = (0, places.Length - 1);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (places[middle].Y + places[middle].H + Gap / 2 < cy)
                low = middle + 1;
            else
                high = middle;
        }
        return TwoUp && low % 2 == 0 && low + 1 < places.Length && cx > places[low].X + places[low].W + Gap / 2 ? low + 1 : low;
    }

    IEnumerable<int> OnScreen(double around = 0)
    {
        if (doc is null || places.Length == 0)
            yield break;
        for (
            var n = PageAt(0, Top - around) is var first && TwoUp ? first / 2 * 2 : PageAt(0, Top - around);
            n < places.Length && places[n].Y < Top + ViewHeight + around;
            n++
        )
            if (places[n].Y + places[n].H > Top - around)
                yield return n;
    }

    /// <summary>For each page on screen, which part of its height can be seen (0 to 1) and how many words it has.</summary>
    public List<(int Page, double From, double To, int Words)> Looking() =>
        [
            .. OnScreen()
                .Select(n =>
                    (
                        n,
                        From: Math.Clamp((Top - places[n].Y) / places[n].H, 0, 1),
                        To: Math.Clamp((Top + ViewHeight - places[n].Y) / places[n].H, 0, 1),
                        WordsOn(n)
                    )
                )
                .Where(p => p.To > p.From),
        ];

    int WordsOn(int n)
    {
        if (words[n] < 0 && doc!.Text[n] is { } text)
            words[n] = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        return Math.Max(0, words[n]);
    }

    /// <summary>The page and the height on it, in points, at the top of the view.</summary>
    public (int Page, double Down) Spot()
    {
        if (doc is null)
            return (0, 0);
        if (opening is { } first)
            return first;
        return (Current, Turn == 0 ? Math.Max(0, (Top - places[Current].Y) / Zoom) : 0);
    }

    void Scrolled()
    {
        if (doc is null || arranging)
            return;
        LastTouched = Environment.TickCount64;
        var middle = Top + ViewHeight / 2;
        var before = current;
        current = OnScreen()
            .OrderByDescending(n => Math.Min(places[n].Y + places[n].H, Top + ViewHeight) - Math.Max(places[n].Y, Top))
            .ThenBy(n => Math.Abs(places[n].Y + places[n].H / 2 - middle))
            .FirstOrDefault(Current);
        if (current != before)
            Moved?.Invoke();
        Refresh();
        PlaceFloats();
        glass.QueueDraw();
    }

    void Refresh()
    {
        var wanted = OnScreen(ViewHeight * 0.75).ToHashSet();
        foreach (var n in sheets.Keys.Where(n => !wanted.Contains(n)).ToList())
            Drop(n);
        foreach (var n in wanted.Where(n => !sheets.ContainsKey(n)))
        {
            var picture = Gtk.Picture.New();
            picture.CanShrink = true;
            picture.ContentFit = Gtk.ContentFit.Fill;
            picture.CanTarget = false;
            picture.AddCssClass("paper");
            canvas.Put(picture, places[n].X, places[n].Y);
            Put(n, sheets[n] = new(picture));
            Draw(n);
        }
        // NOTE: while zooming, every step would ask for new pages. The old ones are stretched until the hand rests.
        if (settling != 0)
            GLib.Functions.SourceRemove(settling);
        settling = Parts.Later(SettleMs, () =>
        {
            settling = 0;
            foreach (var n in OnScreen().Concat(sheets.Keys).Distinct().ToList())
                Draw(n);
        });
    }

    void Put(int n, Sheet sheet)
    {
        canvas.Move(sheet.Picture, places[n].X, places[n].Y);
        sheet.Picture.SetSizeRequest((int)places[n].W, (int)places[n].H);
        RemovePatch(sheet);
    }

    void RemovePatch(Sheet sheet)
    {
        sheet.StopPatch.Cancel();
        if (sheet.Patch is not null)
            canvas.Remove(sheet.Patch);
        sheet.Patch = null;
        sheet.PatchAsked = default;
    }

    void Drop(int n)
    {
        if (!sheets.Remove(n, out var sheet))
            return;
        sheet.Stop.Cancel();
        RemovePatch(sheet);
        canvas.Remove(sheet.Picture);
        Fresh(sheet.Picture, null);
    }

    /// <summary>Swaps what a picture shows and frees the old pixels at once, because the garbage collector does not see their size.</summary>
    static void Fresh(Gtk.Picture picture, Gdk.Texture? texture)
    {
        var old = picture.GetPaintable() as IDisposable;
        picture.SetPaintable(texture);
        old?.Dispose();
    }

    void Draw(int n)
    {
        if (doc is null || !sheets.TryGetValue(n, out var sheet))
            return;
        var full = Math.Max(1, places[n].W * Density) * Math.Max(1, places[n].H * Density);
        var scale = Density * Math.Min(1, Math.Sqrt(MostPixels / full));
        var wanted = (
            (int)Math.Max(1, Math.Round(places[n].W * scale)),
            (int)Math.Max(1, Math.Round(places[n].H * scale)),
            Turn,
            ShowMarks,
            versions[n],
            HeldOn(n)
        );
        if (sheet.Asked != wanted)
        {
            sheet.Asked = wanted;
            sheet.Stop.Cancel();
            sheet.Stop = new();
            Parts.Go(() => DrawPage(n, sheet, wanted, sheet.Stop.Token), Tell);
        }
        if (scale < Density)
            DrawPatch(n, sheet);
        else if (sheet.Patch is not null)
            RemovePatch(sheet);
    }

    async Task DrawPage(int n, Sheet sheet, (int W, int H, int Turn, bool Marks, int Version, string? Without) wanted, CancellationToken stop)
    {
        var from = doc!;
        var rank = OnScreen().Contains(n) ? Rank.Visible : Rank.Small;
        var pixels = await from.Draw(rank, n, wanted.W, wanted.H, wanted.Turn, wanted.Marks, (0, 0, wanted.W, wanted.H), stop, wanted.Without);
        if (stop.IsCancellationRequested)
            return;
        Fresh(sheet.Picture, Parts.Texture(pixels, wanted.W, wanted.H));
        sheet.Drawn = wanted;
        Settle(n, wanted.Version);
        await from.Look(n);
        glass.QueueDraw();
    }

    void DrawPatch(int n, Sheet sheet)
    {
        var (x, y, w, h) = places[n];
        var full = ((int)Math.Round(w * Density), (int)Math.Round(h * Density));
        double Near(double at, double least, double most) => Math.Clamp(at, least, most);
        var (x0, y0) = (Near(Left - ViewWidth * PatchMargin - x, 0, w), Near(Top - ViewHeight * PatchMargin - y, 0, h));
        var (x1, y1) = (Near(Left + ViewWidth * (1 + PatchMargin) - x, 0, w), Near(Top + ViewHeight * (1 + PatchMargin) - y, 0, h));
        if (x1 - x0 < 1 || y1 - y0 < 1)
            return;
        var part = ((int)(x0 * Density), (int)(y0 * Density), (int)Math.Ceiling((x1 - x0) * Density), (int)Math.Ceiling((y1 - y0) * Density));
        var wanted = (part.Item1, part.Item2, part.Item3, part.Item4, full.Item1, versions[n], ShowMarks, Turn, HeldOn(n));
        if (sheet.PatchAsked == wanted)
            return;
        sheet.PatchAsked = wanted;
        sheet.StopPatch.Cancel();
        sheet.StopPatch = new();
        var stop = sheet.StopPatch.Token;
        Parts.Go(
            async () =>
            {
                var pixels = await doc!.Draw(Rank.Visible, n, full.Item1, full.Item2, Turn, ShowMarks, part, stop, wanted.Item9);
                if (stop.IsCancellationRequested)
                    return;
                if (sheet.Patch is null)
                {
                    sheet.Patch = Gtk.Picture.New();
                    sheet.Patch.CanShrink = true;
                    sheet.Patch.ContentFit = Gtk.ContentFit.Fill;
                    sheet.Patch.CanTarget = false;
                    canvas.Put(sheet.Patch, 0, 0);
                }
                canvas.Move(sheet.Patch, x + part.Item1 / Density, y + part.Item2 / Density);
                sheet.Patch.SetSizeRequest((int)Math.Round(part.Item3 / Density), (int)Math.Round(part.Item4 / Density));
                Fresh(sheet.Patch, Parts.Texture(pixels, part.Item3, part.Item4));
            },
            Tell
        );
    }

    void Tell(string problem) => Problem?.Invoke(problem);

    /// <summary>Goes to a page. Down is in points from its top. With remember, "back" returns to where the reader was.</summary>
    public void GoTo(int page, double down = 0, bool remember = true)
    {
        if (doc is null || page < 0 || page >= doc.Count)
            return;
        if (remember)
        {
            back.Add(Spot());
            forward.Clear();
        }
        var y = Turn == 0 && down > 0 ? places[page].Y + down * Zoom - Gap * 2 : places[page].Y - Gap;
        scroller.Vadjustment!.Value = y;
        Scrolled();
    }

    public void Back() => Retrace(back, forward);

    public void Forward() => Retrace(forward, back);

    void Retrace(List<(int Page, double Y)> from, List<(int Page, double Y)> to)
    {
        if (from.Count == 0)
            return;
        to.Add(Spot());
        var (page, y) = from[^1];
        from.RemoveAt(from.Count - 1);
        GoTo(page, y, remember: false);
    }

    /// <summary>Brings an area of a page into view, without moving when it already is.</summary>
    public void Reveal(int page, Area area)
    {
        if (doc is null)
            return;
        var (ax, ay) = ToCanvas(page, area.X0, area.Y0);
        var (bx, by) = ToCanvas(page, area.X1, area.Y1);
        var (x0, y0, x1, y1) = (Math.Min(ax, bx), Math.Min(ay, by), Math.Max(ax, bx), Math.Max(ay, by));
        if (y0 < Top + Gap || y1 > Top + ViewHeight - Gap)
            scroller.Vadjustment!.Value = y0 - ViewHeight / 3;
        if (x0 < Left || x1 > Left + ViewWidth)
            scroller.Hadjustment!.Value = x0 - ViewWidth / 4;
        Scrolled();
    }

    public void TurnPage(int by)
    {
        var step = TwoUp ? 2 * by : by;
        GoTo(Math.Clamp((TwoUp ? Current / 2 * 2 : Current) + step, 0, doc?.Count - 1 ?? 0), remember: false);
    }

    public void ScrollBy(double share) => scroller.Vadjustment!.Value += ViewHeight * share;

    public void Pan(double x, double y) => ScrollTo(Left + x, Top + y);

    /// <summary>Zooms while the spot at x and y, in the view, stays where it is.</summary>
    public void ZoomTo(double zoom, double? x = null, double? y = null)
    {
        if (doc is null)
            return;
        var (ax, ay) = (x ?? ViewWidth / 2, y ?? ViewHeight / 2);
        var (page, px, py) = FromCanvas(Left + ax, Top + ay);
        (Fitting, Zoom) = (Fit.None, Math.Clamp(zoom, LeastZoom, MostZoom));
        arranging = true;
        PlacePages();
        var (cx, cy) = ToCanvas(page, px, py);
        ScrollTo(cx - ax, cy - ay);
        arranging = false;
        Scrolled();
        Zoomed?.Invoke();
    }

    public void ZoomBy(int steps, double? x = null, double? y = null) => ZoomTo(Zoom * Math.Pow(ZoomStep, steps), x, y);

    public void FitTo(Fit fit)
    {
        Fitting = fit;
        Arrange();
        if (fit == Fit.Page)
            GoTo(Current, remember: false);
    }

    public void SetTwoUp(bool on)
    {
        TwoUp = on;
        Rearrange();
    }

    public void Rotate()
    {
        Turn = (Turn + 1) % 4;
        Rearrange();
    }

    void Rearrange()
    {
        var page = Current;
        Arrange();
        GoTo(page, remember: false);
    }

    public void SetShowMarks(bool on)
    {
        ShowMarks = on;
        Choose(null);
        foreach (var n in sheets.Keys.ToList())
            Draw(n);
        glass.QueueDraw();
    }

    /// <summary>A picture of a page, or of part of it, for a model to look at.</summary>
    public static async Task<byte[]> Picture(Document from, int n, Area? part, double pixelsWanted)
    {
        const double MostScale = 4;
        var (w, h) = from.Sizes[n];
        var area = part ?? new Area(0, 0, w, h);
        var scale = Math.Min(MostScale, Math.Sqrt(pixelsWanted / Math.Max(1, area.Width * area.Height)));
        var piece = ((int)(area.X0 * scale), (int)(area.Y0 * scale), (int)Math.Max(1, area.Width * scale), (int)Math.Max(1, area.Height * scale));
        var pixels = await from.Draw(Rank.Now, n, (int)(w * scale), (int)(h * scale), 0, true, piece, default);
        return Parts.Png(pixels, piece.Item3, piece.Item4);
    }
}
