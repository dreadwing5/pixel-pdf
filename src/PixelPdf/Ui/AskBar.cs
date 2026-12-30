using PixelPdf.Ask;
using PixelPdf.Books;

namespace PixelPdf.Ui;

/// <summary>
/// The see-through bar over the page. Typing finds words at once; Enter goes to the next place, or asks Qwen when the words are a question.
/// It stays one line high until there is an answer or the list of places is opened.
/// </summary>
sealed class AskBar
{
    const int Wide = 560,
        TallestBelow = 340,
        MostRows = 500;
    const uint FindDelayMs = 120;
    static readonly HashSet<string> QuestionWords =
    [
        .. "what why how when where who which whose explain describe summarise summarize compare define tell show give list is are does do did can could should would".Split(
            ' '
        ),
    ];

    readonly Viewer viewer;
    readonly Conversation talk;
    readonly Gtk.Entry entry = Gtk.Entry.New();
    readonly Gtk.Button count = Gtk.Button.New();
    readonly Gtk.Button up,
        down;
    readonly Gtk.ScrolledWindow answers,
        places;
    readonly Listing<Hit> list;
    readonly Action find;

    Session? session;
    List<Hit> hits = [];
    int now = -1,
        search;

    public Gtk.Box Widget { get; }
    public bool IsOpen => Widget.Visible;
    public event Action? Toggled;

    public AskBar(Viewer viewer)
    {
        this.viewer = viewer;
        talk = new(viewer);
        entry.PlaceholderText = "Find or ask anything";
        entry.Hexpand = true;
        entry.HasFrame = false;
        count.AddCssClass("count");
        count.TooltipText = "List all places";
        count.Valign = Gtk.Align.Center;
        up = Parts.Icon("up", "Previous place (Shift+Enter)", () => Step(-1));
        down = Parts.Icon("down", "Next place (Enter)", () => Step(1));
        var line = Parts.Across(
            2,
            Parts.Picture("find"),
            entry,
            count,
            up,
            down,
            Parts.Icon("ask", "Ask Qwen (Ctrl+Enter)", Ask),
            Parts.Icon("close", "Close (Esc)", Close)
        );
        line.GetFirstChild()!.MarginStart = 8;

        list = new(Row, hit => Go(hits.IndexOf(hit)));
        places = list.Widget;
        places.AddCssClass("below");
        places.MinContentHeight = TallestBelow;
        answers = Parts.Scrolled(talk.Widget, TallestBelow);
        answers.AddCssClass("below");
        Widget = Parts.Down(0, line, places, answers);
        Widget.AddCssClass("glass");
        Widget.SetSizeRequest(Wide, -1);
        (Widget.Visible, places.Visible, answers.Visible) = (false, false, false);

        find = Parts.Calm(FindDelayMs, () => Parts.Go(Find, Say));
        entry.OnNotify += (_, change) =>
        {
            if (change.Pspec.GetName() == "text")
                find();
        };
        count.OnClicked += (_, _) => ShowPlaces(!places.Visible);
        var keys = Gtk.EventControllerKey.New();
        keys.PropagationPhase = Gtk.PropagationPhase.Capture;
        keys.OnKeyPressed += (_, key) => Press(key.Keyval, key.State);
        entry.AddController(keys);
        ShowCount();
    }

    public void Use(Session? open)
    {
        Close();
        session = open;
        entry.SetText("");
        talk.Clear();
        answers.Visible = false;
    }

    public void Open(string words = "")
    {
        if (session is null)
            return;
        Widget.Visible = true;
        if (words != "")
            entry.SetText(words);
        entry.GrabFocus();
        entry.SelectRegion(0, -1);
        find();
        Toggled?.Invoke();
    }

    public void Close()
    {
        if (!IsOpen)
            return;
        Widget.Visible = false;
        viewer.ShowHits([], -1);
        viewer.Focus();
        Toggled?.Invoke();
    }

    bool Press(uint key, Gdk.ModifierType held)
    {
        if (key is Gdk.Constants.KEY_Return or Gdk.Constants.KEY_KP_Enter)
        {
            if (held.HasFlag(Gdk.ModifierType.ControlMask) || IsQuestion(entry.GetText(), hits.Count))
                Ask();
            else
                Step(held.HasFlag(Gdk.ModifierType.ShiftMask) ? -1 : 1);
            return true;
        }
        if (key == Gdk.Constants.KEY_Down)
            Step(1);
        else if (key == Gdk.Constants.KEY_Up)
            Step(-1);
        else
            return false;
        return true;
    }

    /// <summary>Whether words are meant for Qwen and not for finding: a question, or several words that stand nowhere in the book.</summary>
    public static bool IsQuestion(string words, int places)
    {
        var all = words.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (all.Length == 0)
            return false;
        return words.TrimEnd().EndsWith('?') || places == 0 && all.Length > 1 || all.Length > 2 && QuestionWords.Contains(all[0]);
    }

    async Task Find()
    {
        if (session is null || !IsOpen)
            return;
        var (mine, words, texts) = (++search, entry.GetText(), session.Doc.Text);
        var found = await Task.Run(() =>
            Enumerable.Range(0, texts.Length).Where(n => texts[n] is not null).SelectMany(n => Finder.On(n, texts[n]!, words)).ToList()
        );
        if (mine != search)
            return;
        hits = found;
        now = hits.Count == 0 ? -1 : Math.Max(0, hits.FindIndex(h => h.Page >= viewer.Current));
        if (hits.Count == 0)
            ShowPlaces(false);
        else if (places.Visible)
            list.Set([.. hits.Take(MostRows)]);
        viewer.ShowHits(hits, now);
        ShowCount();
    }

    /// <summary>Finds again when more pages of the book have been read.</summary>
    public void Refresh()
    {
        if (IsOpen && entry.GetText() != "" && session is { Stage: Stage.Reading })
            find();
    }

    void ShowCount()
    {
        count.Visible = entry.GetText().Trim() != "";
        up.Visible = down.Visible = hits.Count > 0;
        count.Label = hits.Count == 0 ? "0" : $"{now + 1} / {hits.Count}";
    }

    public void Step(int by)
    {
        if (hits.Count > 0)
            Go((now + by + hits.Count) % hits.Count);
    }

    void Go(int to)
    {
        now = to;
        viewer.ShowHits(hits, now);
        ShowCount();
    }

    void ShowPlaces(bool on)
    {
        on &= hits.Count > 0;
        if (on)
        {
            list.Set([.. hits.Take(MostRows)]);
            answers.Visible = false;
        }
        places.Visible = on;
    }

    (Gtk.Widget, bool) Row(Hit hit)
    {
        var (before, words, after) = Finder.Around(session!.Doc.Text[hit.Page]!, hit);
        var text = Gtk.Label.New(null);
        text.SetMarkup($"{Rich.Escape(before)}<b>{Rich.Escape(words)}</b>{Rich.Escape(after)}");
        (text.Xalign, text.Hexpand, text.Ellipsize) = (0, true, Pango.EllipsizeMode.End);
        var row = Parts.Across(10, Parts.Words($"p. {session.Doc.Labels[hit.Page]}", "accent", "small"), text);
        row.AddCssClass("item");
        return (row, true);
    }

    void Ask()
    {
        var question = entry.GetText().Trim();
        if (question == "" || session is null)
            return;
        entry.SetText("");
        entry.PlaceholderText = "Ask more, or find";
        ShowPlaces(false);
        answers.Visible = true;
        var first = talk.IsEmpty;
        Parts.Go(() => talk.Ask(session, question, null, page =>
                {
                    if (first && page != viewer.Current)
                        viewer.GoTo(page);
                }), Say);
        Parts.Later(FindDelayMs, () => answers.Vadjustment!.Value = answers.Vadjustment.Upper);
    }

    void Say(string problem)
    {
        talk.Widget.Append(Parts.Wrapped(problem));
        answers.Visible = true;
    }
}
