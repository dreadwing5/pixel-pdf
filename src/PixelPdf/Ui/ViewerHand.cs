using PixelPdf.Pdf;

namespace PixelPdf.Ui;

/// <summary>This part listens to the mouse, the touchpad and the keyboard, and does what the chosen tool does.</summary>
public sealed partial class Viewer
{
    const double PenSmoothing = 0.55,
        PenStep = 1.2,
        SmallestArea = 12,
        ClickSlack = 4,
        WheelZoom = 1.12,
        PixelsPerNotch = 40,
        CarryScrollEdge = 48;
    const double MarkerWidth = 12,
        MarkerOpacity = 0.4;
    const uint EdgeScrollMs = 30,
        MiddleButton = 2;
    const double EdgeScrollShare = 0.35,
        CarryScrollShare = 0.8;

    enum Doing
    {
        Nothing,
        Panning,
        Selecting,
        Moving,
        Boxing,
        Drawing,
        Erasing,
    }

    readonly Dictionary<int, List<Jump>> links = [];
    readonly List<(Mark? Before, Mark? After)> erasing = [];

    Doing doing;
    (double X, double Y)? pointer;
    (double X, double Y) pressed;
    (int Count, uint Time, double X, double Y) clicks;
    (int Page, int At)? anchor,
        head;
    (int Page, List<double> Points)? stroke;
    (int Page, double X, double Y) boxFrom;
    (int Page, Area Part)? box;
    (double X, double Y) scrolledFrom;

    /// <summary>The annotation under a press that may become a drag, where on the page it was taken, and how it lies now that it is being carried.</summary>
    (Mark Mark, double X, double Y)? grabbed;
    Mark? carried;
    Mark? chosen;
    double pinchedFrom;
    bool inField;

    public Tool Tool { get; private set; } = Tool.Select;

    /// <summary>Whether the keyboard belongs to a form field on the page.</summary>
    public bool InField => inField;
    public Mark? Chosen => chosen;

    /// <summary>Whether a drag is going on.</summary>
    public bool IsBusy => doing != Doing.Nothing;

    /// <summary>When the reader last did something here, in milliseconds since the PC started.</summary>
    public long LastTouched { get; private set; } = Environment.TickCount64;

    /// <summary>The reader is about to do something else, so a panel beside the selection has to keep its text now.</summary>
    public event Action? Leaving;
    public event Action? Selected,
        ToolChanged,
        MarkChosen;
    public event Action<int, Area>? AreaMarked;
    public event Action<Mark>? CommentPressed;
    public event Action<string>? AddressPressed;

    void Listen()
    {
        var motion = Gtk.EventControllerMotion.New();
        motion.PropagationPhase = Gtk.PropagationPhase.Capture;
        motion.OnEnter += (_, at) => PointAt(at.X, at.Y);
        motion.OnMotion += (_, at) => PointAt(at.X, at.Y);
        motion.OnLeave += (_, _) =>
        {
            pointer = null;
            glass.QueueDraw();
        };
        window.AddController(motion);

        var drag = Gtk.GestureDrag.New();
        drag.Button = 0;
        drag.OnDragBegin += (g, at) => Press(g.GetCurrentButton(), g.GetCurrentEventState(), g.GetCurrentEventTime(), at.StartX, at.StartY);
        drag.OnDragUpdate += (g, by) => Drag(pressed.X + by.OffsetX, pressed.Y + by.OffsetY);
        drag.OnDragEnd += (g, by) => Release(pressed.X + by.OffsetX, pressed.Y + by.OffsetY);
        window.AddController(drag);

        var wheel = Gtk.EventControllerScroll.New(Gtk.EventControllerScrollFlags.BothAxes);
        wheel.OnScroll += (c, by) =>
        {
            if (!c.GetCurrentEventState().HasFlag(Gdk.ModifierType.ControlMask))
                return false;
            var notches = c.GetUnit() == Gdk.ScrollUnit.Wheel ? by.Dy : by.Dy / PixelsPerNotch;
            ZoomTo(Zoom * Math.Pow(WheelZoom, -notches), pointer?.X, pointer?.Y);
            return true;
        };
        window.AddController(wheel);

        var pinch = Gtk.GestureZoom.New();
        pinch.OnBegin += (_, _) => pinchedFrom = Zoom;
        pinch.OnScaleChanged += (_, by) => ZoomTo(pinchedFrom * by.Scale, pointer?.X, pointer?.Y);
        window.AddController(pinch);

        var keys = Gtk.EventControllerKey.New();
        keys.OnKeyPressed += (_, key) => TypeInField(key.Keyval, key.State);
        canvas.AddController(keys);
    }

    public void Focus() => canvas.GrabFocus();

    public void Use(Tool tool)
    {
        Leaving?.Invoke();
        FinishTyping();
        Tool = tool;
        doing = Doing.Nothing;
        (box, stroke, grabbed, carried) = (null, null, null, null);
        if (tool is not Tool.Select)
            ClearSelection();
        Choose(null);
        ToolChanged?.Invoke();
        ShowCursor();
        glass.QueueDraw();
    }

    void PointAt(double x, double y)
    {
        (pointer, LastTouched) = ((x, y), Environment.TickCount64);
        ShowCursor();
        if (Tool == Tool.Erase)
            glass.QueueDraw();
    }

    void ShowCursor()
    {
        if (doc is null || pointer is not var (x, y))
            return;
        var (page, px, py) = FromCanvas(Left + x, Top + y);
        window.SetCursorFromName(
            doing == Doing.Panning
                ? "grabbing"
                : Tool switch
                {
                    Tool.Pan => "grab",
                    Tool.Area or Tool.Pen => "crosshair",
                    Tool.Erase => "none",
                    Tool.Highlight => HasText(page) ? "text" : "crosshair",
                    Tool.Text => Movable(page, px, py) is null ? "text" : "pointer",
                    _ when LinkAt(page, px, py) is not null || MarkAt(page, px, py) is not null => "pointer",
                    _ when doc.Known(page)?.Text.IsOver(px, py) == true => "text",
                    _ => "default",
                }
        );
    }

    bool HasText(int page) => !string.IsNullOrWhiteSpace(doc!.Text[page]);

    Jump? LinkAt(int page, double x, double y) => LinksOn(page).FirstOrDefault(l => l.Places.Any(p => p.Holds(x, y)));

    List<Jump> LinksOn(int page)
    {
        if (links.TryGetValue(page, out var known))
            return known;
        if (doc!.Known(page) is not { } info)
            return [];
        // NOTE: words such as "see page 45" become links only once the whole book has been read, so the list is kept from then on.
        var all = info.Jumps.Concat(insight!.Mentions(page, info.Text)).ToList();
        if (insight.Ready)
            links[page] = all;
        return all;
    }

    Mark? MarkAt(int page, double x, double y, double reach = 3) => ShowMarks ? doc!.Marks[page]?.LastOrDefault(m => m.Touches(x, y, reach)) : null;

    void Press(uint button, Gdk.ModifierType keys, uint time, double x, double y)
    {
        if (doc is null)
            return;
        CountClicks(time, x, y);
        pressed = (x, y);
        Leaving?.Invoke();
        FinishTyping();
        canvas.GrabFocus();
        if (button == MiddleButton || Tool == Tool.Pan)
        {
            (doing, scrolledFrom) = (Doing.Panning, (Left, Top));
            ShowCursor();
            return;
        }
        if (button != 1)
            return;
        var (page, px, py) = FromCanvas(Left + x, Top + y);
        if (inField)
            Parts.Go(
                async () =>
                {
                    if (await doc!.PickFromList(page, px, py))
                        Touched();
                    await LeaveField();
                },
                Tell
            );
        switch (Tool)
        {
            case Tool.Select:
                PressToSelect(page, px, py, keys);
                break;
            case Tool.Text when Movable(page, px, py) is { } mark:
                Grab(mark, px, py);
                break;
            case Tool.Highlight when HasText(page):
                PressToSelect(page, px, py, 0);
                break;
            case Tool.Area:
                (doing, boxFrom, box) = (Doing.Boxing, (page, px, py), null);
                break;
            case Tool.Pen or Tool.Highlight:
                (doing, stroke) = (Doing.Drawing, (page, [px, py]));
                break;
            case Tool.Erase:
                doing = Doing.Erasing;
                EraseAt(x, y);
                break;
        }
        glass.QueueDraw();
    }

    void CountClicks(uint time, double x, double y)
    {
        var near = Math.Abs(x - clicks.X) < ClickSlack && Math.Abs(y - clicks.Y) < ClickSlack;
        var quick = time - clicks.Time < Gtk.Settings.GetDefault()!.GtkDoubleClickTime;
        clicks = (near && quick ? clicks.Count % 3 + 1 : 1, time, x, y);
    }

    void PressToSelect(int page, double x, double y, Gdk.ModifierType keys)
    {
        if (Tool == Tool.Select && Movable(page, x, y) is { } mark && (clicks.Count == 1 || mark.Kind == MarkKind.Text))
        {
            Grab(mark, x, y);
            return;
        }
        Choose(null);
        if (doc!.Known(page)?.Text is not { } text || text.Nearest(x, y) is not { } at)
            return;
        doing = Doing.Selecting;
        if (keys.HasFlag(Gdk.ModifierType.ShiftMask) && anchor is not null)
            head = (page, at);
        else if (clicks.Count == 1)
            (anchor, head) = ((page, at), (page, at));
        else
        {
            var (from, to) = clicks.Count == 2 ? text.WordAt(at) : text.LineAt(at);
            (anchor, head) = ((page, from), (page, to));
        }
        Selected?.Invoke();
        Parts.Later(EdgeScrollMs, ScrollAtEdge);
    }

    /// <summary>What a drag would move: the chosen annotation, or typed text without choosing it first. Drawings lie over the words of the book, which could not be selected otherwise.</summary>
    Mark? Movable(int page, double x, double y) =>
        chosen is { } mark && mark.Page == page && mark.Bounds.Holds(x, y, 3) && CanMove(mark) ? mark
        : MarkAt(page, x, y) is { Kind: MarkKind.Text } typed ? typed
        : null;

    void Grab(Mark mark, double x, double y)
    {
        (doing, grabbed, carried) = (Doing.Moving, (mark, x, y), null);
        Parts.Later(EdgeScrollMs, ScrollAtEdge);
    }

    /// <summary>Lays the annotation in hand where the pointer is, on whatever page that is.</summary>
    void Carry(int page, double x, double y)
    {
        if (grabbed is not var (mark, fromX, fromY))
            return;
        var first = carried is null;
        carried = Kept(Dressed(mark) with { Page = page }, x - fromX, y - fromY);
        if (first)
            Draw(mark.Page);
    }

    /// <summary>An annotation moved, but never past the edge of its page.</summary>
    Mark Kept(Mark mark, double dx, double dy)
    {
        var ((w, h), b) = (doc!.Sizes[mark.Page], mark.Bounds);
        return mark.Moved(Math.Clamp(dx, Math.Min(0, -b.X0), Math.Max(-b.X0, w - b.X1)), Math.Clamp(dy, Math.Min(0, -b.Y0), Math.Max(-b.Y0, h - b.Y1)));
    }

    /// <summary>Scrolls on while something is dragged to the top or the bottom.</summary>
    void ScrollAtEdge()
    {
        if (doing is not (Doing.Selecting or Doing.Moving) || pointer is not var (x, y))
            return;
        // NOTE: the lower edge of a maximised window is the edge of the screen, so nothing can be dragged past it.
        var edge = doing == Doing.Moving && carried is not null ? CarryScrollEdge : 0;
        var beyond =
            y < edge ? y - edge
            : doing == Doing.Moving && carried is null ? 0
            : Math.Max(0, y - (ViewHeight - edge));
        if (beyond != 0)
        {
            Pan(0, beyond * (edge > 0 ? CarryScrollShare : EdgeScrollShare));
            Drag(x, y);
        }
        Parts.Later(EdgeScrollMs, ScrollAtEdge);
    }

    void Drag(double x, double y)
    {
        if (doc is null || doing == Doing.Nothing)
            return;
        var (page, px, py) = FromCanvas(Left + x, Top + y);
        switch (doing)
        {
            case Doing.Panning:
                ScrollTo(scrolledFrom.X + pressed.X - x, scrolledFrom.Y + pressed.Y - y);
                break;
            case Doing.Moving when carried is not null || !IsStill(x, y):
                Carry(page, px, py);
                break;
            case Doing.Selecting when clicks.Count == 1 && doc.Known(page)?.Text.Nearest(px, py) is { } at:
                head = (page, at);
                break;
            case Doing.Boxing:
                box = (
                    boxFrom.Page,
                    Within(boxFrom.Page, Area.Of(boxFrom.X, boxFrom.Y, px + PageShift(page, boxFrom.Page).X, py + PageShift(page, boxFrom.Page).Y))
                );
                break;
            case Doing.Drawing when stroke is { } drawn:
                Extend(drawn.Points, OnPage(drawn.Page, x, y));
                break;
            case Doing.Erasing:
                EraseAt(x, y);
                break;
        }
        glass.QueueDraw();
    }

    /// <summary>How far one page lies from another, in points, for drags that cross into the next page.</summary>
    (double X, double Y) PageShift(int from, int to) => from == to ? (0, 0) : (0, (from < to ? -1 : 1) * doc!.Sizes[to].H);

    Area Within(int page, Area a) => new(Math.Max(0, a.X0), Math.Max(0, a.Y0), Math.Min(doc!.Sizes[page].W, a.X1), Math.Min(doc.Sizes[page].H, a.Y1));

    /// <summary>A spot in the view as a place on one given page, even when it lies past that page's edge.</summary>
    (double X, double Y) OnPage(int page, double x, double y)
    {
        var (ox, oy) = ToView(page, 0, 0);
        var (dx, dy) = ((x - ox) / Zoom, (y - oy) / Zoom);
        var (px, py) = Turn switch
        {
            1 => (dy, -dx),
            2 => (-dx, -dy),
            3 => (-dy, dx),
            _ => (dx, dy),
        };
        return (Math.Clamp(px, 0, doc!.Sizes[page].W), Math.Clamp(py, 0, doc.Sizes[page].H));
    }

    void Extend(List<double> points, (double X, double Y) to)
    {
        var (dx, dy) = ((to.X - points[^2]) * PenSmoothing, (to.Y - points[^1]) * PenSmoothing);
        if (Math.Sqrt(dx * dx + dy * dy) * Zoom < PenStep)
            return;
        points.AddRange([points[^2] + dx, points[^1] + dy]);
    }

    bool IsStill(double x, double y) => Math.Abs(x - pressed.X) < ClickSlack && Math.Abs(y - pressed.Y) < ClickSlack;

    void Release(double x, double y)
    {
        if (doc is null)
            return;
        var still = IsStill(x, y);
        var (page, px, py) = FromCanvas(Left + x, Top + y);
        var done = doing;
        doing = Doing.Nothing;
        switch (done)
        {
            case Doing.Moving when grabbed is var (mark, _, _):
                var moved = carried;
                (grabbed, carried) = (null, null);
                if (moved is not null)
                {
                    Do((mark, moved));
                    Choose(moved);
                }
                else if (mark.Kind == MarkKind.Text && (Tool == Tool.Text || chosen == mark))
                    StartTyping(mark);
                else
                    Choose(mark);
                break;
            case Doing.Boxing when box is { } marked:
                if (marked.Part.Width * Zoom >= SmallestArea && marked.Part.Height * Zoom >= SmallestArea)
                    AreaMarked?.Invoke(marked.Page, marked.Part);
                else
                    box = null;
                break;
            case Doing.Drawing when stroke is { } drawn:
                stroke = null;
                if (!still)
                    drawn.Points.AddRange([OnPage(drawn.Page, x, y).X, OnPage(drawn.Page, x, y).Y]);
                Do((null, Inked(drawn.Page, [.. drawn.Points])));
                break;
            case Doing.Erasing:
                Remember([.. erasing]);
                erasing.Clear();
                break;
            case Doing.Selecting when Tool == Tool.Highlight:
                MarkSelection(MarkKind.Highlight);
                break;
            case Doing.Selecting when !still || clicks.Count > 1:
                Selected?.Invoke();
                break;
            case Doing.Selecting or Doing.Nothing when Tool == Tool.Select && still:
                Click(page, px, py);
                break;
            case Doing.Nothing when Tool == Tool.Text:
                StartTyping(page, px, py - Choices.TextSize / 2, null);
                break;
        }
        ShowCursor();
        glass.QueueDraw();
    }

    void Click(int page, double x, double y)
    {
        ClearSelection();
        if (ShowMarks && doc!.Marks[page]?.LastOrDefault(m => m.Number > 0 && Badge(m).Holds(pressed.X, pressed.Y)) is { } numbered)
            CommentPressed?.Invoke(numbered);
        else if (LinkAt(page, x, y) is { } link)
            Follow(link);
        else if (MarkAt(page, x, y) is { } mark)
            Choose(mark);
        else if (doc!.HasForm)
            Parts.Go(() => PressField(page, x, y), Tell);
    }

    void Follow(Jump link)
    {
        if (link.Page is { } page)
            GoTo(page, link.Y);
        else if (link.Address is { } address)
            AddressPressed?.Invoke(address);
    }

    async Task PressField(int page, double x, double y)
    {
        var field = await doc!.FieldAt(page, x, y);
        if (field == Field.None)
            return;
        inField = field == Field.Typing;
        await doc.Press(page, x, y);
        if (field == Field.Tick)
            Touched();
        Redraw(page);
    }

    async Task LeaveField()
    {
        inField = false;
        await doc!.LeaveField();
        foreach (var n in OnScreen().ToList())
            Redraw(n);
    }

    bool TypeInField(uint key, Gdk.ModifierType keys)
    {
        const int Shift = 1,
            Control = 2;
        if (!inField || doc is null)
            return false;
        var held = (keys.HasFlag(Gdk.ModifierType.ShiftMask) ? Shift : 0) | (keys.HasFlag(Gdk.ModifierType.ControlMask) ? Control : 0);
        // NOTE: PDFium wants Windows key codes for keys that move, and letters for the rest.
        int? moves = key switch
        {
            Gdk.Constants.KEY_Left => 0x25,
            Gdk.Constants.KEY_Up => 0x26,
            Gdk.Constants.KEY_Right => 0x27,
            Gdk.Constants.KEY_Down => 0x28,
            Gdk.Constants.KEY_Home => 0x24,
            Gdk.Constants.KEY_End => 0x23,
            Gdk.Constants.KEY_Delete => 0x2E,
            Gdk.Constants.KEY_Tab => 0x09,
            _ => null,
        };
        int? letter = key switch
        {
            Gdk.Constants.KEY_BackSpace => 8,
            Gdk.Constants.KEY_Return or Gdk.Constants.KEY_KP_Enter => 13,
            _ => Gdk.Functions.KeyvalToUnicode(key) is > 31 and var c && (held & Control) == 0 ? (int)c : null,
        };
        if (key == Gdk.Constants.KEY_Escape)
        {
            Parts.Go(LeaveField, Tell);
            return true;
        }
        if (moves is null && letter is null)
            return false;
        Parts.Go(() => moves is { } code ? doc.PressKey(code, held) : doc.TypeLetter(letter!.Value), Tell);
        Touched();
        foreach (var n in OnScreen().ToList())
            Redraw(n);
        return true;
    }

    /// <summary>The selected letters on a page, or null.</summary>
    (int From, int To)? SelectedOn(int n)
    {
        if (anchor is not { } a || head is not { } b || a == b)
            return null;
        if (b.Page < a.Page || b.Page == a.Page && b.At < a.At)
            (a, b) = (b, a);
        if (n < a.Page || n > b.Page)
            return null;
        return (n == a.Page ? a.At : 0, n == b.Page ? b.At : int.MaxValue);
    }

    IEnumerable<int> SelectedPages() =>
        anchor is { } a && head is { } b && a != b ? Enumerable.Range(Math.Min(a.Page, b.Page), Math.Abs(a.Page - b.Page) + 1) : [];

    public bool HasSelection => SelectedPages().Any();

    public string SelectedText =>
        string.Join(
                '\n',
                SelectedPages()
                    .Select(n => (Text: doc!.Text[n] ?? "", Part: SelectedOn(n)!.Value))
                    .Select(p => p.Text[Math.Min(p.Part.From, p.Text.Length)..Math.Min(p.Part.To, p.Text.Length)])
            )
            .ReplaceLineEndings("\n")
            .Trim();

    /// <summary>Where the selection ends on screen, for the strip of buttons beside it.</summary>
    public (int Page, Area Place)? SelectedPlace() =>
        SelectedPages()
            .Reverse()
            .Select(n => (Page: n, Rows: doc!.Known(n)?.Text.Rows(SelectedOn(n)!.Value.From, SelectedOn(n)!.Value.To) ?? []))
            .Where(p => p.Rows.Count > 0)
            .Select(p => ((int, Area)?)(p.Page, Area.Around(p.Rows)))
            .FirstOrDefault();

    public void SelectAll()
    {
        if (doc is null)
            return;
        (anchor, head) = ((0, 0), (doc.Count - 1, int.MaxValue));
        Selected?.Invoke();
        glass.QueueDraw();
    }

    public void ClearSelection()
    {
        if (anchor is null && box is null)
            return;
        (anchor, head, box) = (null, null, null);
        Selected?.Invoke();
        glass.QueueDraw();
    }

    void Choose(Mark? mark)
    {
        if (chosen == mark)
            return;
        chosen = mark;
        MarkChosen?.Invoke();
        glass.QueueDraw();
    }
}
