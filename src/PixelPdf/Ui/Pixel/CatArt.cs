namespace PixelPdf.Ui.Pixel;

/// <summary>
/// The cat's drawings, from Sachin's Corner. k is outline, d fur, m soft fur line, w white, s white shade, e eye, g glint, p pupil,
/// n pink and t tongue.
/// </summary>
static class CatArt
{
    public static readonly string[] Head =
    [
        "..k...........k..",
        ".kdk.........kdk.",
        ".kdnk.......kndk.",
        ".kdnndkkkkkdnndk.",
        ".kdddddddddddddk.",
        "kdddddddddddddddk",
        "kdddddddddddddddk",
        "kdddddddddddddddk",
        "kdddddddddddddddk",
        "kdddddddddddddddk",
        ".kdddddddddddddk.",
        "..kdddddddddddk..",
        "...kkdddddddkk...",
    ];

    public static readonly string[] HeadFlick = ["..k..............", ".kdk.............", ".kdnk........kkk.", ".kdnndkkkkkddnnk.", .. Head[4..]];

    public static readonly string[] Face = [".....w.....", ".....w.....", "....www....", ".wwwwnwwww.", "wwwwkwkwwww", ".wwwwwwwww.", "...wwwww..."];

    public static readonly Dictionary<string, string[]> Eyes = new()
    {
        ["open"] = ["gee", "epe", "epe"],
        ["left"] = ["gee", "pee", "pee"],
        ["right"] = ["gee", "eep", "eep"],
        ["up"] = ["gpe", "epe", "eee"],
        ["half"] = ["...", "epe", "epe"],
        ["closed"] = ["...", "s.s", ".s."],
        ["happy"] = ["...", ".s.", "s.s"],
    };

    public static readonly string[] Body =
    [
        "....kdwwwwwdk....",
        "...kddwwwwwddk...",
        "..kdddwwwwwdddk..",
        "..kddddwwwddddk..",
        ".kdddkdwwwdkdddk.",
        ".kdddkddwddkdddk.",
        ".kdddkddkddkdddk.",
        ".kddkwwwkwwwkddk.",
        "..kkkwwwkwwwkkk..",
    ];

    public static readonly string[] BodyIn =
    [
        "....kdwwwwwdk....",
        "..kdddwwwwwdddk..",
        ".kddddwwwwwddddk.",
        ".kdddddwwwdddddk.",
        ".kdddkdwwwdkdddk.",
        ".kdddkddwddkdddk.",
        ".kdddkddkddkdddk.",
        ".kddkwwwkwwwkddk.",
        "..kkkwwwkwwwkkk..",
    ];

    public static readonly string[] Paw = [".kkkk..", "kswswk.", "kwwwwk.", ".kwwdk.", "..kmdk.", "..kmddk", "...kmdk"];

    public static readonly string[] Yawn = [".kkkkk.", "kkkkkkk", "kknnnkk", ".kkkkk."];

    public static readonly string[] Heart = [".nn.nn.", "nnnnnnn", "nnnnnnn", ".nnnnn.", "..nnn..", "...n..."];

    public static readonly string[] Laptop =
    [
        ".kkkkkkkkkkkkk.",
        ".kmmmmmmmmmmmk.",
        ".kmmmmmmmmmmmk.",
        ".kmmmmmwmmmmmk.",
        ".kmmmmmmmmmmmk.",
        ".kmmmmmmmmmmmk.",
        "kkkkkkkkkkkkkkk",
        "kssssssssssssk.",
        "kkkkkkkkkkkkkk.",
    ];

    public static readonly string[] Zed = ["wwww", "..w.", ".w..", "wwww"];
}
