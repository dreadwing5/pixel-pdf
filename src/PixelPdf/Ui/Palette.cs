namespace PixelPdf.Ui;

/// <summary>The colours and sizes to choose from.</summary>
static class Palette
{
    public static readonly (uint Colour, string Name)[] Inks =
    [
        (0x1a4fd6, "Blue"),
        (0xe03131, "Red"),
        (0x2f9e44, "Green"),
        (0xf08c00, "Orange"),
        (0x7048e8, "Purple"),
        (0xd6336c, "Pink"),
        (0x0c8599, "Teal"),
        (0x1e1e1e, "Black"),
    ];
    public static readonly (uint Colour, string Name)[] Markers =
    [
        (0xffe45c, "Yellow"),
        (0x9ff08a, "Green"),
        (0x8fd8ff, "Blue"),
        (0xffb3d9, "Pink"),
        (0xffb870, "Orange"),
        (0xd0bfff, "Purple"),
        (0x96f2d7, "Mint"),
        (0xffa8a8, "Red"),
    ];
    public static readonly double[] PenWidths = [1, 2, 4, 8];
    public static readonly double[] TextSizes = [9, 12, 16, 24];

    public static string Style => string.Join('\n', Inks.Concat(Markers).Select(c => $"button.{Name(c.Colour)} > box {{ background: #{c.Colour:x6}; }}"));

    static string Name(uint colour) => $"c{colour:x6}";

    public static Gtk.Button Square(uint colour, string name, bool on, Action act)
    {
        var button = Parts.Icon("select", name, act);
        var square = Parts.Across(0);
        square.Halign = square.Valign = Gtk.Align.Center;
        button.SetChild(square);
        button.AddCssClass("colour");
        button.AddCssClass(Name(colour));
        button.Look("on", on);
        return button;
    }
}
