using PixelPdf.Books;
using PixelPdf.Data;
using PixelPdf.Pdf;
using PixelPdf.Ui.Pixel;

namespace PixelPdf.Ui;

/// <summary>A window of the app. It shows the shelf or one book, and carries out what the bars, panels and keys ask for.</summary>
public sealed class Window : ICommands
{
    const int NarrowBelow = 1180,
        LeastWide = 860,
        LeastTall = 520;
    const uint TrackMs = 1000,
        SaveAfterMs = 5000,
        PanelMs = 250,
        KeepEveryTicks = 15;

    static readonly (Panel Panel, string Icon, string Tip)[] Panels =
    [
        (Panel.Page, "page", "This page"),
        (Panel.Tips, "tips", "Tips"),
        (Panel.Annotations, "notes", "Annotations"),
        (Panel.Contents, "contents", "Contents"),
        (Panel.Pages, "pages", "Pages"),
    ];

    readonly Adw.ApplicationWindow frame;
    readonly Adw.ToastOverlay toasts = Adw.ToastOverlay.New();
    readonly Adw.OverlaySplitView split = Adw.OverlaySplitView.New();
    readonly Gtk.Stack stage = Gtk.Stack.New();
    readonly Gtk.Box rail = Parts.Down(6);
    readonly Gtk.Button home,
        search,
        theme;
    readonly Dictionary<Panel, Gtk.Button> tabs = [];
    readonly Viewer viewer = new();
    readonly TopBar bar;
    readonly ReadingMenu reading;
    readonly Side side;
    readonly AskBar ask;
    readonly Cards cards;
    readonly Keys keys;
    readonly Action refreshPanel;

    Session? session;
    uint saving;
    long tracked = Environment.TickCount64;
    int ticks;
    bool leaving,
        saveFailed,
        full;

    public bool IsHome => session is null;

    public Window(Adw.Application app, Action<Window> closed)
    {
        frame = Adw.ApplicationWindow.New(app);
        frame.AddCssClass("pixel");
        frame.Title = App.Name;
        frame.SetSizeRequest(LeastWide, LeastTall);
        frame.SetDefaultSize(Store.Settings.Width, Store.Settings.Height);
        if (Store.Settings.Maximized)
            frame.Maximize();

        reading = new(viewer);
        bar = new(viewer, this, reading);
        side = new(viewer);
        ask = new(viewer);
        cards = new(viewer, Say);
        var strip = new ToolStrip(viewer);
        refreshPanel = Parts.Calm(PanelMs, side.Refresh);

        home = Parts.Icon("shelf", "Books", () => Parts.Go(GoHome, Say));
        search = Parts.Icon("find", "Find or ask (Ctrl+F)", FindOrAsk);
        theme = Parts.Icon("sun", "Light or dark", Theme.Switch);
        LayOut(strip);
        Listen();
        frame.OnDestroy += (_, _) => closed(this);
        keys = new(frame, IsTyping, Shortcuts());
        ShowTheme();
        Show(null);
    }

    void LayOut(ToolStrip strip)
    {
        rail.AddCssClass("rail");
        rail.Append(home);
        rail.Append(search);
        foreach (var (panel, icon, tip) in Panels)
            rail.Append(tabs[panel] = Parts.Icon(icon, tip, () => TogglePanel(panel)));
        var settings = Parts.Icon("settings", "Settings (Ctrl+,)", ShowSettings);
        (settings.Vexpand, settings.Valign) = (true, Gtk.Align.End);
        rail.Append(settings);
        rail.Append(theme);

        var over = Parts.Down(10, ask.Widget, strip.Widget);
        (over.Halign, over.Valign, over.MarginTop) = (Gtk.Align.Center, Gtk.Align.Start, 10);
        var desk = Gtk.Overlay.New();
        desk.SetChild(viewer.Widget);
        desk.AddOverlay(over);
        desk.Vexpand = true;
        desk.AddCssClass("desk");

        stage.AddNamed(
            new ShelfView(frame, book => Parts.Go(() => Open(book.Path), Say), OpenFile, book => Parts.Go(() => IndexAgain(book), Say)).Widget,
            "shelf"
        );
        stage.AddNamed(desk, "book");
        (split.Sidebar, split.Content) = (side.Widget, Parts.Down(0, bar.Widget, stage));
        (split.MinSidebarWidth, split.MaxSidebarWidth, split.ShowSidebar) = (Side.Wide, Side.Wide, Store.Settings.Sidebar);
        split.Hexpand = true;

        var ground = Gtk.Overlay.New();
        var front = Parts.Across(0, rail, split);
        ground.SetChild(Backdrop.New());
        ground.AddOverlay(front);
        ground.SetMeasureOverlay(front, true);
        toasts.SetChild(ground);
        frame.SetContent(toasts);

        // NOTE: in a narrow window the panel lies over the page instead of beside it, so it needs a background of its own.
        var narrow = Adw.Breakpoint.New(Adw.BreakpointCondition.Parse($"max-width: {NarrowBelow}px"));
        narrow.OnApply += (_, _) => SetNarrow(true);
        narrow.OnUnapply += (_, _) => SetNarrow(false);
        frame.AddBreakpoint(narrow);
    }

    void SetNarrow(bool on)
    {
        split.Collapsed = on;
        side.Widget.Look("solid", on);
        split.ShowSidebar = !on && Store.Settings.Sidebar && session is not null;
        ShowTabs();
    }

    void Listen()
    {
        Theme.Changed += ShowTheme;
        viewer.Moved += () =>
        {
            reading.Refresh();
            side.PageTurned();
        };
        viewer.Edited += Edited;
        viewer.Problem += Say;
        viewer.AddressPressed += address => Gtk.UriLauncher.New(address).LaunchAsync(frame);
        ask.Toggled += () => search.Look("on", ask.IsOpen);
        reading.Changed += Keep;
        split.OnNotify += (_, change) =>
        {
            if (change.Pspec.GetName() == "show-sidebar")
                ShowTabs();
        };
        frame.OnCloseRequest += (_, _) =>
        {
            Parts.Go(CloseWindow, Say);
            return true;
        };
        frame.OnDestroy += (_, _) => Theme.Changed -= ShowTheme;
        var drop = Gtk.DropTarget.New(Gio.FileHelper.GetGType(), Gdk.DragAction.Copy);
        drop.OnDrop += (_, dropped) =>
        {
            if ((dropped.Value.GetObject() as Gio.File)?.GetPath() is not { } path)
                return false;
            Parts.Go(() => Open(path), Say);
            return true;
        };
        frame.AddController(drop);
        Parts.Every(TrackMs, Track);
    }

    public void Present() => frame.Present();

    void Say(string words) => toasts.AddToast(Adw.Toast.New(words));

    bool IsTyping() => viewer.InField || frame.GetFocus() is Gtk.Text or Gtk.TextView;

    public async Task Open(string path)
    {
        if (session?.Doc.Path == Path.GetFullPath(path))
            return;
        if (!await Leave())
            return;
        Session? next;
        try
        {
            next = await Dialogs.Open(frame, path);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            Show(null);
            Say($"{Path.GetFileName(path)} could not be opened. {e.Message}");
            return;
        }
        Show(next);
    }

    /// <summary>Shows a book, or the shelf when there is none.</summary>
    void Show(Session? next)
    {
        session = next;
        var book = next is not null;
        rail.Look("home", !book);
        foreach (var button in tabs.Values.Append(search))
            button.Visible = book;
        home.Look("on", !book);
        stage.VisibleChildName = book ? "book" : "shelf";
        frame.Title = next is null ? App.Name : next.Book.Title;
        Store.Settings.LastBook = next?.Doc.Path ?? "";
        saveFailed = false;
        if (full)
            FullScreen();
        cards.Use(next);
        ask.Use(next);
        if (next is null)
            viewer.Clear();
        else
        {
            next.Prepared += Prepared;
            next.Saved += ShowUnsaved;
            viewer.Show(next.Doc, next.Insight, next.Book);
            viewer.Use(Tool.Select);
            viewer.Focus();
        }
        reading.Use(next);
        side.Use(next);
        bar.Use(book);
        split.ShowSidebar = book && Store.Settings.Sidebar && !split.Collapsed;
        ShowTabs();
        ShowUnsaved();
        Prepared();
    }

    /// <summary>Saves and lets go of the book. False when the reader wants to stay.</summary>
    async Task<bool> Leave()
    {
        if (session is not { } open)
            return true;
        cards.Close();
        viewer.FinishTyping();
        if (open.Dirty && !await SaveBeforeLeaving(open))
            return false;
        Keep();
        open.Prepared -= Prepared;
        open.Saved -= ShowUnsaved;
        viewer.Clear();
        session = null;
        await Library.Release(open);
        return true;
    }

    async Task<bool> SaveBeforeLeaving(Session open)
    {
        string problem;
        try
        {
            if (!open.Doc.ChangedElsewhere())
            {
                await open.Save();
                return true;
            }
            problem = "Another program changed this file while it was open here.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem = e.Message;
        }
        switch (await Dialogs.Choose(frame, "Your annotations are not saved", problem, null, "copy", ("drop", "Close without saving"), ("copy", "Save a copy")))
        {
            case "drop":
                return true;
            case "copy" when await Dialogs.PickTarget(frame, open.Doc.Path) is { } target:
                await open.Save(target);
                return true;
            default:
                return false;
        }
    }

    async Task GoHome()
    {
        if (session is not null && await Leave())
            Show(null);
    }

    async Task CloseWindow()
    {
        if (leaving)
            return;
        leaving = true;
        var last = session?.Doc.Path ?? "";
        if (!await Leave())
        {
            leaving = false;
            return;
        }
        var settings = Store.Settings;
        settings.LastBook = last;
        settings.Maximized = frame.IsMaximized();
        if (!settings.Maximized && !full)
            (settings.Width, settings.Height) = (frame.GetWidth(), frame.GetHeight());
        Store.SaveSettings();
        frame.Destroy();
    }

    void Prepared()
    {
        if (session is null)
            return;
        bar.ShowStudy(session.Stage);
        bar.ShowPage();
        ask.Refresh();
        if (side.Showing != Panel.Pages && split.ShowSidebar)
            refreshPanel();
    }

    void Edited()
    {
        if (session is not { } open)
            return;
        open.Touch();
        ShowUnsaved();
        if (side.Showing is Panel.Annotations or Panel.Page && split.ShowSidebar)
            refreshPanel();
        if (saving != 0)
            GLib.Functions.SourceRemove(saving);
        saving = Parts.Later(SaveAfterMs, () =>
        {
            saving = 0;
            if (session == open)
                SaveQuietly(open);
        });
    }

    /// <summary>Saves by itself once the hand rests. While a form field is being filled in it waits, because saving would leave the field.</summary>
    void SaveQuietly(Session open)
    {
        if (!open.Dirty || saveFailed)
            return;
        if (viewer.InField || viewer.IsBusy)
        {
            saving = Parts.Later(SaveAfterMs, () =>
            {
                saving = 0;
                if (session == open)
                    SaveQuietly(open);
            });
            return;
        }
        Save();
    }

    public void Save() =>
        Parts.Go(
            async () =>
            {
                if (session is not { Dirty: true } open)
                    return;
                try
                {
                    if (open.Doc.ChangedElsewhere())
                        throw new IOException("Another program changed this file while it was open here.");
                    await open.Save();
                    saveFailed = false;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    saveFailed = true;
                    Say($"Not saved. {e.Message} You can save a copy from the menu.");
                }
            },
            Say
        );

    void ShowUnsaved() => bar.Dirty(session?.Dirty == true);

    public void SaveCopy() =>
        Parts.Go(
            async () =>
            {
                if (session is not { } open || await Dialogs.PickTarget(frame, open.Doc.Path) is not { } target)
                    return;
                if (Path.GetFullPath(target) == open.Doc.Path)
                    await open.Save();
                else
                    await open.Save(target);
                Say($"Saved as {Path.GetFileName(target)}");
            },
            Say
        );

    public void Print() =>
        Parts.Go(
            async () =>
            {
                if (session is not { } open)
                    return;
                // NOTE: a copy is printed, so annotations that are not saved yet are on it too.
                var folder = Directory.CreateTempSubdirectory("pixel-pdf-");
                try
                {
                    var copy = Path.Combine(folder.FullName, Path.GetFileName(open.Doc.Path));
                    await open.Save(copy);
                    await Printing.Print(frame, copy);
                }
                finally
                {
                    folder.Delete(true);
                }
            },
            Say
        );

    public void OpenFile() =>
        Parts.Go(
            async () =>
            {
                var picked = await Dialogs.PickFiles(frame);
                if (picked.Count == 0)
                    return;
                await Open(picked[0]);
                foreach (var path in picked.Skip(1))
                    await Library.Add(path);
            },
            Say
        );

    public void GoToNamed(string page)
    {
        if (session?.Insight.PageNamed(page) is { } found)
            viewer.GoTo(found);
        else
            Say($"There is no page {page}");
        bar.ShowPage();
        viewer.Focus();
    }

    public void FindOrAsk()
    {
        if (ask.IsOpen)
            ask.Close();
        else
            ask.Open(viewer.SelectedText is { Length: < 60 } words ? words : "");
    }

    public void ToggleMarks()
    {
        cards.Close();
        viewer.Use(Tool.Select);
        viewer.SetShowMarks(!viewer.ShowMarks);
        bar.ShowMarks();
    }

    public void PauseStudy() => session?.Pause(session.Stage != Stage.Paused);

    public void IndexAgain() => Parts.Go(() => session is null ? Task.CompletedTask : IndexAgain(session.Book), Say);

    async Task IndexAgain(Book book)
    {
        const string Body =
            "Reading the text again takes seconds, or some minutes for a scanned book. Studying the pictures of every page again takes hours, and replaces the tips and picture notes.";
        var answer = await Dialogs.Choose(frame, "Index again", Body, null, "text", ("pictures", "Text and pictures"), ("text", "Only text"));
        if (answer == Dialogs.Cancel || await Dialogs.Open(frame, book.Path) is not { } open)
            return;
        open.IndexAgain(pictures: answer == "pictures");
        await Library.Release(open);
    }

    public void ShowKeys() => keys.ShowList();

    void ShowSettings() => new SettingsDialog().Show(frame);

    public void FullScreen()
    {
        if (session is null)
            return;
        var on = full = !full;
        if (on)
            frame.Fullscreen();
        else
            frame.Unfullscreen();
        rail.Visible = bar.Widget.Visible = !on;
        split.ShowSidebar = !on && Store.Settings.Sidebar && !split.Collapsed;
        if (on)
            Say("Press Esc to leave full screen");
    }

    void TogglePanel(Panel panel)
    {
        var close = split.ShowSidebar && side.Showing == panel;
        side.Show(panel);
        split.ShowSidebar = !close;
        if (!split.Collapsed)
            Store.Settings.Sidebar = !close;
        ShowTabs();
    }

    void ShowTabs()
    {
        foreach (var (panel, button) in tabs)
        {
            button.Look("on", split.ShowSidebar && panel == side.Showing);
            // NOTE: a closed panel leaves a mark on its button, so the reader knows what comes back with it.
            button.Look("closed", !split.ShowSidebar && panel == side.Showing);
        }
    }

    void ShowTheme() => theme.SetChild(Parts.Picture(Theme.Now.Dark ? "moon" : "sun"));

    /// <summary>Counts reading time once a second, unless the window is not in use or nothing was touched for a while.</summary>
    bool Track()
    {
        var now = Environment.TickCount64;
        var seconds = (now - tracked) / 1000.0;
        tracked = now;
        if (leaving)
            return false;
        if (session is null || !frame.IsActive || now - viewer.LastTouched > Tracker.AwaySeconds * 1000)
            return true;
        // NOTE: after the PC slept, the gap since the last tick is not reading time.
        if (session.Tracker.Look(Math.Min(seconds, 2 * TrackMs / 1000.0), viewer.Looking()))
            reading.Refresh();
        if (++ticks % KeepEveryTicks == 0)
            Keep();
        return true;
    }

    /// <summary>Remembers the place in the book and the progress.</summary>
    void Keep()
    {
        if (session?.Book is not { } book)
            return;
        (book.Page, book.Down) = viewer.Spot();
        (book.Zoom, book.TwoUp, book.Turn) = (viewer.Zoom, viewer.TwoUp, viewer.Turn);
        book.Fit = viewer.Fitting switch
        {
            Fit.Page => "page",
            Fit.None => "none",
            _ => "width",
        };
        Store.SaveBooks();
    }

    void Escape()
    {
        if (viewer.IsTyping)
            viewer.FinishTyping();
        else if (cards.IsOpen)
            cards.Close();
        else if (ask.IsOpen)
            ask.Close();
        else if (full)
            FullScreen();
        else if (viewer.HasSelection)
            viewer.ClearSelection();
        else if (session is not null)
            viewer.Use(Tool.Select);
        viewer.Focus();
    }

    Shortcut[] Shortcuts() =>
        [
            new("Reading", "Next page", ["Right", "Page_Down"], () => viewer.TurnPage(1)),
            new("Reading", "Previous page", ["Left", "Page_Up"], () => viewer.TurnPage(-1)),
            new("Reading", "Scroll on", ["space", "Down"], () => viewer.ScrollBy(0.9)),
            new("Reading", "Scroll back", ["<Shift>space", "Up"], () => viewer.ScrollBy(-0.9)),
            new("Reading", "First page", ["Home"], () => viewer.GoTo(0)),
            new("Reading", "Last page", ["End"], () => viewer.GoTo((viewer.Doc?.Count ?? 1) - 1)),
            new("Reading", "Back to where you were", ["<Alt>Left"], viewer.Back),
            new("Reading", "Forward again", ["<Alt>Right"], viewer.Forward),
            new("Reading", "Go to a page", ["<Control>g"], bar.TypePage, WhileTyping: true),
            new("Finding", "Find or ask", ["<Control>f", "slash"], () => ask.Open()),
            new("Finding", "Next place", ["F3"], () => ask.Step(1), WhileTyping: true),
            new("Finding", "Previous place", ["<Shift>F3"], () => ask.Step(-1), WhileTyping: true),
            new("View", "Zoom in", ["<Control>plus", "<Control>equal", "<Control>KP_Add"], () => viewer.ZoomBy(1), WhileTyping: true),
            new("View", "Zoom out", ["<Control>minus", "<Control>KP_Subtract"], () => viewer.ZoomBy(-1), WhileTyping: true),
            new("View", "Fit width", ["<Control>0"], () => viewer.FitTo(Fit.Width), WhileTyping: true),
            new("View", "Fit page", ["<Control>1"], () => viewer.FitTo(Fit.Page), WhileTyping: true),
            new("View", "Rotate", ["<Control>r"], viewer.Rotate),
            new("View", "Side panel", ["F9"], () => TogglePanel(side.Showing), WhileTyping: true),
            new("View", "Full screen", ["F11"], FullScreen, WhileTyping: true),
            new("Annotations", "Select", ["s"], () => viewer.Use(Tool.Select)),
            new("Annotations", "Move the page", ["h"], () => viewer.Use(Tool.Pan)),
            new("Annotations", "Draw", ["d"], () => UseMarker(Tool.Pen)),
            new("Annotations", "Highlight", ["m"], () => UseMarker(Tool.Highlight)),
            new("Annotations", "Type", ["t"], () => UseMarker(Tool.Text)),
            new("Annotations", "Erase", ["e"], () => UseMarker(Tool.Erase)),
            new("Annotations", "Mark an area", ["a"], () => viewer.Use(Tool.Area)),
            new("Annotations", "Remove the chosen one", ["Delete", "BackSpace"], RemoveChosen),
            new("Annotations", "Undo", ["<Control>z"], viewer.Undo),
            new("Annotations", "Redo", ["<Control>y", "<Control><Shift>z"], viewer.Redo),
            new("File", "Copy", ["<Control>c"], cards.Copy),
            new("File", "Select all", ["<Control>a"], viewer.SelectAll),
            new("File", "Open", ["<Control>o"], OpenFile, WhileTyping: true),
            new("File", "Save", ["<Control>s"], Save, WhileTyping: true),
            new("File", "Save a copy", ["<Control><Shift>s"], SaveCopy, WhileTyping: true),
            new("File", "Print", ["<Control>p"], Print, WhileTyping: true),
            new("File", "New window", ["<Control>n"], () => App.NewWindow().Present(), WhileTyping: true),
            new("File", "Close", ["<Control>w"], frame.Close, WhileTyping: true),
            new("File", "Settings", ["<Control>comma"], ShowSettings, WhileTyping: true),
            new("File", "Keyboard shortcuts", ["F1"], ShowKeys, WhileTyping: true),
            new("File", "Close a panel or stop a tool", ["Escape"], Escape, WhileTyping: true),
        ];

    void UseMarker(Tool tool)
    {
        if (viewer.ShowMarks)
            viewer.Use(tool);
    }

    void RemoveChosen()
    {
        if (viewer.Chosen is { } mark)
            viewer.Erase(mark);
    }
}
