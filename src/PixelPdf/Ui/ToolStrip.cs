using PixelPdf.Data;

namespace PixelPdf.Ui;

/// <summary>The colours, sizes and fonts of the tool in hand, with undo and redo. It goes away when it is not used and comes back with a click on the tool.</summary>
sealed class ToolStrip
{
    const double ThickestSample = 10;
    const uint StayMs = 4000;

    readonly Viewer viewer;
    readonly Gtk.Box options = Parts.Across(0);
    readonly Gtk.Button undo,
        redo;

    uint leaving;
    bool pointedAt;

    public Gtk.Box Widget { get; }

    public ToolStrip(Viewer viewer)
    {
        this.viewer = viewer;
        undo = Parts.Icon("undo", "Undo (Ctrl+Z)", viewer.Undo);
        redo = Parts.Icon("redo", "Redo (Ctrl+Y)", viewer.Redo);
        Widget = Parts.Across(0, options, undo, redo);
        Widget.AddCssClass("float");
        Widget.AddCssClass("strip");
        Widget.Halign = Gtk.Align.Center;
        var motion = Gtk.EventControllerMotion.New();
        motion.OnEnter += (_, _) => Point(true);
        motion.OnLeave += (_, _) => Point(false);
        Widget.AddController(motion);
        viewer.ToolChanged += Refresh;
        viewer.Edited += RefreshUndo;
        Refresh();
    }

    void Point(bool on)
    {
        pointedAt = on;
        Stay();
    }

    /// <summary>Starts the time after which it goes away, if the reader wants that.</summary>
    void Stay()
    {
        if (leaving != 0)
            GLib.Functions.SourceRemove(leaving);
        leaving = 0;
        if (!Widget.Visible || pointedAt || !Store.Settings.HideTools)
            return;
        leaving = Parts.Later(StayMs, () =>
        {
            leaving = 0;
            Widget.Visible = false;
        });
    }

    void Refresh()
    {
        Widget.Visible = viewer.Tool is Tool.Pen or Tool.Highlight or Tool.Text or Tool.Erase;
        options.Empty();
        var now = Store.Settings;
        if (viewer.Tool == Tool.Text)
            foreach (var (id, name, family) in Lettering.Fonts)
                options.Append(Font(name, family, id == now.TextFont, () => now.TextFont = id));
        switch (viewer.Tool)
        {
            case Tool.Pen:
                Colours(Palette.Inks, now.PenColour, colour => now.PenColour = colour);
                foreach (var width in Palette.PenWidths)
                    options.Append(Stroke(width, width == now.PenWidth, () => now.PenWidth = width));
                break;
            case Tool.Highlight:
                Colours(Palette.Markers, now.HighlightColour, colour => now.HighlightColour = colour);
                break;
            case Tool.Text:
                Colours(Palette.Inks, now.TextColour, colour => now.TextColour = colour);
                foreach (var size in Palette.TextSizes)
                    options.Append(Option($"Size {size}", Gtk.Label.New($"{size}"), size == now.TextSize, () => now.TextSize = size));
                break;
        }
        RefreshUndo();
        if (!Widget.Visible)
            pointedAt = false;
        Stay();
    }

    void RefreshUndo() => (undo.Sensitive, redo.Sensitive) = (viewer.CanUndo, viewer.CanRedo);

    void Set(Action choose)
    {
        choose();
        Store.SaveSettings();
        viewer.StyleTyping();
        Refresh();
    }

    void Colours((uint Colour, string Name)[] all, uint chosen, Action<uint> choose)
    {
        foreach (var (colour, name) in all)
            options.Append(Palette.Square(colour, name, colour == chosen, () => Set(() => choose(colour))));
    }

    Gtk.Button Option(string tip, Gtk.Widget inside, bool on, Action choose)
    {
        var button = Parts.Icon("select", tip, () => Set(choose));
        button.SetChild(inside);
        button.Look("on", on);
        return button;
    }

    Gtk.Button Stroke(double width, bool on, Action choose)
    {
        var sample = Parts.Across(0);
        (sample.Halign, sample.Valign) = (Gtk.Align.Center, Gtk.Align.Center);
        sample.SetSizeRequest(-1, (int)Math.Min(width, ThickestSample));
        var button = Option($"Size {width}", sample, on, choose);
        button.AddCssClass("stroke");
        return button;
    }

    Gtk.Button Font(string name, string family, bool on, Action choose)
    {
        var sample = Gtk.Label.New(null);
        sample.SetMarkup($"<span font_family=\"{family}\" size=\"13pt\">Aa</span>");
        return Option(name, sample, on, choose);
    }
}
