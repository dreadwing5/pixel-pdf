using System.Runtime.InteropServices;

namespace PixelPdf.Ui;

/// <summary>Small helpers to put widgets together.</summary>
static class Parts
{
    public static Gtk.Image Picture(string icon) => Gtk.Image.NewFromIconName($"pixel-{icon}-symbolic");

    /// <summary>A square button with an icon. Its tip shows on hover and is its name for screen readers.</summary>
    public static Gtk.Button Icon(string icon, string tip, Action act)
    {
        var button = Gtk.Button.New();
        button.SetChild(Picture(icon));
        button.TooltipText = tip;
        button.AddCssClass("icon");
        button.Valign = Gtk.Align.Center;
        button.FocusOnClick = false;
        button.OnClicked += (_, _) => act();
        return button;
    }

    public static Gtk.MenuButton MenuIcon(string icon, string tip, Gtk.Popover menu)
    {
        var button = Gtk.MenuButton.New();
        button.SetChild(Picture(icon));
        button.TooltipText = tip;
        button.AddCssClass("icon");
        button.Valign = Gtk.Align.Center;
        button.Popover = menu;
        return button;
    }

    /// <summary>A menu in the style of the app. Choosing a line closes it.</summary>
    public static Gtk.Popover Menu(params Gtk.Widget[] lines)
    {
        var menu = Gtk.Popover.New();
        menu.HasArrow = false;
        menu.AddCssClass("menu");
        menu.SetChild(Down(0, lines));
        foreach (var line in lines.OfType<Gtk.Button>())
            line.OnClicked += (_, _) => menu.Popdown();
        return menu;
    }

    /// <summary>A line of a menu: icon, words and the keys that do the same.</summary>
    public static Gtk.Button Line(string icon, string words, string keys, Action act)
    {
        var name = Words(words);
        name.Hexpand = true;
        var button = Gtk.Button.New();
        button.SetChild(Across(12, Picture(icon), name, Words(keys, "quiet", "small")));
        button.AddCssClass("line");
        button.OnClicked += (_, _) => act();
        return button;
    }

    /// <summary>Changes what a line of a menu says.</summary>
    public static void Say(this Gtk.Button line, string icon, string words)
    {
        var picture = (Gtk.Image)line.Child!.GetFirstChild()!;
        picture.SetFromIconName($"pixel-{icon}-symbolic");
        ((Gtk.Label)picture.GetNextSibling()!).SetText(words);
    }

    public static Gtk.Box Across(int gap, params Gtk.Widget[] inside) => Fill(Gtk.Box.New(Gtk.Orientation.Horizontal, gap), inside);

    public static Gtk.Box Down(int gap, params Gtk.Widget[] inside) => Fill(Gtk.Box.New(Gtk.Orientation.Vertical, gap), inside);

    static Gtk.Box Fill(Gtk.Box box, Gtk.Widget[] inside)
    {
        foreach (var widget in inside)
            box.Append(widget);
        return box;
    }

    public static Gtk.Label Words(string text, params string[] looks)
    {
        var label = Gtk.Label.New(text);
        label.Xalign = 0;
        foreach (var look in looks)
            label.AddCssClass(look);
        return label;
    }

    public static Gtk.Label Wrapped(string text, params string[] looks)
    {
        var label = Words(text, looks);
        label.Wrap = true;
        label.WrapMode = Pango.WrapMode.WordChar;
        label.NaturalWrapMode = Gtk.NaturalWrapMode.None;
        return label;
    }

    /// <summary>Scrolls a widget up and down. It grows with what is inside, up to a height.</summary>
    public static Gtk.ScrolledWindow Scrolled(Gtk.Widget inside, int tallest = -1)
    {
        var scroller = Gtk.ScrolledWindow.New();
        scroller.HscrollbarPolicy = Gtk.PolicyType.Never;
        if (tallest > 0)
        {
            scroller.PropagateNaturalHeight = true;
            scroller.MaxContentHeight = tallest;
        }
        else
            scroller.Vexpand = true;
        scroller.SetChild(inside);
        return scroller;
    }

    public static void Look(this Gtk.Widget widget, string look, bool on)
    {
        if (on)
            widget.AddCssClass(look);
        else
            widget.RemoveCssClass(look);
    }

    public static void Empty(this Gtk.Box box)
    {
        while (box.GetFirstChild() is { } child)
            box.Remove(child);
    }

    public static Gdk.MemoryTexture Texture(byte[] pixels, int width, int height)
    {
        using var bytes = GLib.Bytes.New(pixels);
        return Gdk.MemoryTexture.New(width, height, Gdk.MemoryFormat.B8g8r8a8Premultiplied, bytes, (nuint)(width * 4));
    }

    public static byte[] Png(byte[] pixels, int width, int height)
    {
        using var texture = Texture(pixels, width, height);
        using var png = texture.SaveToPngBytes();
        var all = new byte[png.GetSize()];
        Marshal.Copy(g_bytes_get_data(png.Handle.DangerousGetHandle(), out _), all, 0, all.Length);
        return all;
    }

    [DllImport("libglib-2.0.so.0")]
    static extern nint g_bytes_get_data(nint bytes, out nuint size);

    public static uint Later(uint milliseconds, Action act) => GLib.Functions.TimeoutAdd(0, milliseconds, () =>
        {
            act();
            return false;
        });

    /// <summary>Repeats something for as long as it returns true.</summary>
    public static uint Every(uint milliseconds, Func<bool> act) => GLib.Functions.TimeoutAdd(0, milliseconds, () => act());

    /// <summary>Something that may be called for often but runs only once in a while, some time after the first call.</summary>
    public static Action Calm(uint milliseconds, Action act)
    {
        var waiting = false;
        return () =>
        {
            if (waiting)
                return;
            waiting = true;
            Later(milliseconds, () =>
            {
                waiting = false;
                act();
            });
        };
    }

    /// <summary>Starts work whose result nobody waits for. A failure is shown to the reader; a cancelled task is not a failure.</summary>
    public static async void Go(Func<Task> work, Action<string> problem)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            problem(e.Message);
        }
    }
}
