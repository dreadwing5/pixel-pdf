using PixelPdf.Ask;
using PixelPdf.Books;

namespace PixelPdf.Ui;

/// <summary>
/// The see-through bar over the page. Typing counts and colours the places with those words but leaves the page where it is. The Find
/// button or Enter goes to the first place and then on to the next, or Enter asks when the words are a question.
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
    readonly Gtk.Button go,
        up,
        down;
    readonly Gtk.ScrolledWindow answers,
        places;
    readonly Listing<Hit> list;
    readonly Action find;

    Session? session;
    List<Hit> hits = [];
    string foundFor = "";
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
        go = Parts.Icon("find", "Go to the first place (Enter)", () => Step(1));
        go.SetChild(Parts.Across(6, Parts.Picture("find"), Parts.Words("Find")));
        go.AddCssClass("find");
        up = Parts.Icon("up", "Previous place (Shift+Enter)", () => Step(-1));
        down = Parts.Icon("down", "Next place (Enter)", () => Step(1));
        var line = Parts.Across(2, entry, count, go, up, down, Parts.Icon("ask", "Ask (Ctrl+Enter)", Ask), Parts.Icon("close", "Close (Esc)", Close));
        entry.MarginStart = 8;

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
        viewer.ShowHits([], -1, go: false);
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

    /// <summary>Whether words are to be asked and not to be found: a question, or several words that stand nowhere in the book.</summary>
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
        // NOTE: the same words are looked for again while a book is still being read, and the reader keeps their place among them.
        now = now >= 0 && words == foundFor ? found.IndexOf(hits[now]) : -1;
        (hits, foundFor) = (found, words);
        if (hits.Count == 0)
            ShowPlaces(false);
        else if (places.Visible)
            list.Set([.. hits.Take(MostRows)]);
        viewer.ShowHits(hits, now, go: false);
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
        go.Visible = hits.Count > 0 && now < 0;
        up.Visible = down.Visible = now >= 0;
        count.Label = now < 0 ? $"{hits.Count}" : $"{now + 1} / {hits.Count}";
    }

    /// <summary>Goes to the next or the last place. The first time that is the one nearest to the page that is open.</summary>
    public void Step(int by)
    {
        if (hits.Count == 0)
            return;
        var ahead = hits.FindIndex(h => h.Page >= viewer.Current);
        Go(
            now >= 0 ? (now + by + hits.Count) % hits.Count
            : by > 0 ? Math.Max(0, ahead)
            : ahead > 0 ? ahead - 1
            : hits.Count - 1
        );
    }

    void Go(int to)
    {
        now = to;
        viewer.ShowHits(hits, now, go: true);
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
        Parts.Go(() => talk.Ask(session, question, null), Say);
    }

    void Say(string problem)
    {
        talk.Widget.Append(Parts.Wrapped(problem));
        answers.Visible = true;
    }
}
