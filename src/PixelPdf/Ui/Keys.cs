using System.Runtime.InteropServices;

namespace PixelPdf.Ui;

/// <summary>One keyboard shortcut. Keys are written as GTK writes them, such as "&lt;Control&gt;s".</summary>
sealed record Shortcut(string Group, string Words, string[] Keys, Action Act, bool WhileTyping = false);

/// <summary>Runs the shortcuts of a window, and lists them, from one and the same table.</summary>
sealed class Keys
{
    const Gdk.ModifierType Held = Gdk.ModifierType.ControlMask | Gdk.ModifierType.ShiftMask | Gdk.ModifierType.AltMask;

    readonly Adw.ApplicationWindow window;
    readonly Shortcut[] all;
    readonly Dictionary<(uint Key, Gdk.ModifierType Held), Shortcut> table = [];

    public Keys(Adw.ApplicationWindow window, Func<bool> typing, Shortcut[] all)
    {
        (this.window, this.all) = (window, all);
        foreach (var shortcut in all)
        foreach (var keys in shortcut.Keys)
            table[Parse(keys)] = shortcut;
        var controller = Gtk.EventControllerKey.New();
        controller.PropagationPhase = Gtk.PropagationPhase.Capture;
        controller.OnKeyPressed += (_, key) =>
        {
            if (window.VisibleDialog is not null)
                return false;
            var held = key.State & Held;
            // NOTE: Shift is part of how some characters are typed, such as "+", so those are looked up without it as well.
            if (
                !table.TryGetValue((Gdk.Functions.KeyvalToLower(key.Keyval), held), out var shortcut)
                && !table.TryGetValue((key.Keyval, held & ~Gdk.ModifierType.ShiftMask), out shortcut)
            )
                return false;
            if (typing() && !shortcut.WhileTyping)
                return false;
            shortcut.Act();
            return true;
        };
        window.AddController(controller);
    }

    [DllImport("libgtk-4.so.1")]
    static extern int gtk_accelerator_parse([MarshalAs(UnmanagedType.LPUTF8Str)] string keys, out uint key, out uint held);

    static (uint, Gdk.ModifierType) Parse(string keys)
    {
        gtk_accelerator_parse(keys, out var key, out var held);
        return (key, (Gdk.ModifierType)held);
    }

    static string Label(string keys) => Gtk.Functions.AcceleratorGetLabel(Parse(keys).Item1, Parse(keys).Item2);

    public void ShowList()
    {
        const int Wide = 460,
            Tallest = 560;
        var list = Parts.Down(6);
        (list.MarginStart, list.MarginEnd, list.MarginBottom) = (24, 24, 24);
        foreach (var group in all.GroupBy(s => s.Group))
        {
            var heading = Parts.Words(group.Key, "section");
            heading.MarginTop = 14;
            list.Append(heading);
            foreach (var shortcut in group)
            {
                var words = Parts.Words(shortcut.Words);
                words.Hexpand = true;
                list.Append(
                    Parts.Across(12, words, Parts.Words(string.Join(" or ", shortcut.Keys.Where(k => !k.Contains("KP_")).Take(2).Select(Label)), "quiet"))
                );
            }
        }
        var bar = Adw.HeaderBar.New();
        bar.TitleWidget = Parts.Words("Keyboard shortcuts", "strong");
        var view = Adw.ToolbarView.New();
        view.AddTopBar(bar);
        view.Content = Parts.Scrolled(list, Tallest);
        var dialog = Adw.Dialog.New();
        (dialog.ContentWidth, dialog.Child) = (Wide, view);
        dialog.Present(window);
    }
}
