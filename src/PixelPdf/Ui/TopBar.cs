namespace PixelPdf.Ui;

/// <summary>What the bar over the page can ask of the window.</summary>
public interface ICommands
{
    void GoToNamed(string page);
    void Save();
    void SaveCopy();
    void Print();
    void FullScreen();
    void ToggleMarks();
    void IndexAgain();
    void PauseStudy();
    void ShowKeys();
    void OpenFile();
    void FindOrAsk();
}

/// <summary>The bar over the page: page number, tools, progress and the menu. It is also what moves the window.</summary>
sealed class TopBar
{
    static readonly (Tool Tool, string Icon, string Tip)[] Tools =
    [
        (Tool.Select, "select", "Select (S)"),
        (Tool.Pan, "pan", "Move the page (H)"),
        (Tool.Pen, "draw", "Draw (D)"),
        (Tool.Highlight, "highlight", "Highlight (M)"),
        (Tool.Text, "text", "Type (T)"),
        (Tool.Erase, "erase", "Erase (E)"),
        (Tool.Area, "area", "Mark an area (A)"),
    ];

    readonly Viewer viewer;
    readonly ICommands window;
    readonly Gtk.Entry number = Gtk.Entry.New();
    readonly Gtk.Label of = Parts.Words("", "quiet", "small"),
        scale = Parts.Words("", "quiet", "small");
    readonly Gtk.Box reading,
        tools = Parts.Across(4),
        end;
    readonly Dictionary<Tool, Gtk.Button> buttons = [];
    readonly Gtk.Button unsaved,
        two,
        marks,
        pause;
    readonly Gtk.WindowHandle handle = Gtk.WindowHandle.New();

    public Gtk.Widget Widget => handle;

    public TopBar(Viewer viewer, ICommands window, ReadingMenu progress)
    {
        (this.viewer, this.window) = (viewer, window);
        number.AddCssClass("page");
        number.TooltipText = "Go to a page (Ctrl+G)";
        (number.WidthChars, number.MaxWidthChars, number.Xalign, number.Valign, number.HasFrame) = (4, 4, 0.5f, Gtk.Align.Center, false);
        number.OnActivate += (_, _) => window.GoToNamed(number.GetText());
        reading = Parts.Across(
            6,
            Parts.Icon("prev", "Previous page (Left)", () => viewer.TurnPage(-1)),
            number,
            of,
            Parts.Icon("next", "Next page (Right)", () => viewer.TurnPage(1))
        );

        foreach (var (tool, icon, tip) in Tools)
            tools.Append(buttons[tool] = Parts.Icon(icon, tip, () => viewer.Use(tool)));

        unsaved = Parts.Icon("save", "Not saved yet (Ctrl+S)", window.Save);
        two = Parts.Line("two", "Two pages", "", () => viewer.SetTwoUp(!viewer.TwoUp));
        marks = Parts.Line("hide", "Hide annotations", "", window.ToggleMarks);
        pause = Parts.Line("pause", "Pause studying", "", window.PauseStudy);
        scale.Hexpand = true;
        scale.Halign = Gtk.Align.Center;
        var zoom = Parts.Across(
            0,
            Parts.Icon("minus", "Zoom out (Ctrl+-)", () => viewer.ZoomBy(-1)),
            scale,
            Parts.Icon("plus", "Zoom in (Ctrl++)", () => viewer.ZoomBy(1))
        );
        var menu = Parts.Menu(
            zoom,
            Parts.Line("fit", "Fit width or page", "Ctrl+0", () => viewer.FitTo(viewer.Fitting == Fit.Width ? Fit.Page : Fit.Width)),
            two,
            Parts.Line("rotate", "Rotate", "Ctrl+R", viewer.Rotate),
            marks,
            Parts.Line("find", "Find or ask", "Ctrl+F", window.FindOrAsk),
            Parts.Line("again", "Index again", "", window.IndexAgain),
            pause,
            Parts.Line("print", "Print", "Ctrl+P", window.Print),
            Parts.Line("save", "Save a copy", "Ctrl+Shift+S", window.SaveCopy),
            Parts.Line("folder", "Open a file", "Ctrl+O", window.OpenFile),
            Parts.Line("full", "Full screen", "F11", window.FullScreen),
            Parts.Line("keys", "Keyboard shortcuts", "F1", window.ShowKeys)
        );
        end = Parts.Across(2, unsaved, progress.Widget, Parts.MenuIcon("more", "More", menu));

        var bar = Gtk.CenterBox.New();
        bar.AddCssClass("bar");
        bar.StartWidget = Parts.Across(0, Gtk.WindowControls.New(Gtk.PackType.Start), reading);
        bar.CenterWidget = tools;
        bar.EndWidget = Parts.Across(4, end, Gtk.WindowControls.New(Gtk.PackType.End));
        handle.SetChild(bar);

        viewer.Moved += ShowPage;
        viewer.Zoomed += () => scale.SetText($"{Math.Round(viewer.Zoom * 100)}%");
        viewer.ToolChanged += ShowTool;
        ShowTool();
        Dirty(false);
    }

    /// <summary>Shows the bar for a book, or only the window's buttons for the shelf.</summary>
    public void Use(bool book)
    {
        reading.Visible = tools.Visible = end.Visible = book;
        handle.GetFirstChild()!.Look("clear", !book);
        ShowPage();
        ShowMarks();
    }

    public void ShowPage()
    {
        if (viewer.Doc is not { } doc)
            return;
        two.Look("on", viewer.TwoUp);
        var label = doc.Labels[viewer.Current];
        // NOTE: a page without a printed number has its place in the PDF in brackets, which the text beside the box says already.
        if (!number.GetStateFlags().HasFlag(Gtk.StateFlags.FocusWithin))
            number.SetText(label.StartsWith('[') ? "" : label);
        var named = label == $"{viewer.Current + 1}";
        of.SetText(named ? $"/ {doc.Count}" : $"PDF {viewer.Current + 1} / {doc.Count}");
    }

    void ShowTool()
    {
        foreach (var (tool, button) in buttons)
            button.Look("on", tool == viewer.Tool);
    }

    public void ShowMarks()
    {
        marks.Look("on", !viewer.ShowMarks);
        foreach (var tool in new[] { Tool.Pen, Tool.Highlight, Tool.Text, Tool.Erase })
            buttons[tool].Sensitive = viewer.ShowMarks;
    }

    public void ShowStudy(Books.Stage stage)
    {
        pause.Visible = stage != Books.Stage.Ready;
        if (stage == Books.Stage.Paused)
            pause.Say("play", "Go on studying");
        else
            pause.Say("pause", "Pause studying");
    }

    public void Dirty(bool on) => unsaved.Visible = on;

    public void TypePage()
    {
        number.GrabFocus();
        number.SelectRegion(0, -1);
    }
}
