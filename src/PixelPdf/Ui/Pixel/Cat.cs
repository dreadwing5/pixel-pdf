using static PixelPdf.Ui.Pixel.CatArt;

namespace PixelPdf.Ui.Pixel;

public enum CatKind
{
    Sit,
    Stretch,
    Sleep,
}

/// <summary>How the cat looks for one moment.</summary>
public sealed record Pose
{
    public CatKind Kind { get; init; }
    public string Eyes { get; init; } = "";
    public string Mouth { get; init; } = "";
    public bool Breath { get; init; }
    public double Tail { get; init; }
    public int Drop { get; init; }
    public int Turn { get; init; }
    public bool Ear { get; init; }
    public bool Blush { get; init; }
    public int? Paw { get; init; }

    /// <summary>With a laptop: 0 for both paws down, 1 or 2 for the one that is lifted.</summary>
    public int? Typing { get; init; }
    public int Heart { get; init; }
    public int Reach { get; init; }
    public int Lift { get; init; }
    public int Twitch { get; init; }
    public int Zed { get; init; }
}

/// <summary>Draws the cat of Sachin's Corner.</summary>
static class Cat
{
    public const int Width = 40,
        Height = 30;
    const int HeadX = 9,
        BodyX = 9,
        CurveSteps = 40,
        TipSteps = 33;

    static readonly Dictionary<char, uint> Ink = new()
    {
        ['k'] = Surface.Rgb("#100c1c"),
        ['d'] = Surface.Rgb("#29233d"),
        ['m'] = Surface.Rgb("#8d84b0"),
        ['w'] = Surface.Rgb("#f6f1e9"),
        ['s'] = Surface.Rgb("#c9bfd6"),
        ['e'] = Surface.Rgb("#ffc94a"),
        ['g'] = Surface.Rgb("#fff6d0"),
        ['p'] = Surface.Rgb("#100c1c"),
        ['n'] = Surface.Rgb("#f58ca0"),
        ['t'] = Surface.Rgb("#f58ca0"),
    };

    // NOTE: a muted violet, because the cat sleeps against both light and dark pages.
    static readonly Dictionary<char, uint> Sleepy = new(Ink) { ['w'] = Ink['m'] };

    /// <summary>One pose, its upper left edge lit with the scene's colour.</summary>
    public static Surface Draw(Pose pose, uint rim)
    {
        var on = new Surface(Width, Height);
        if (pose.Kind == CatKind.Stretch)
            Stretching(on, pose);
        else if (pose.Kind == CatKind.Sleep)
            Sleeping(on, pose);
        else
            Sitting(on, pose);
        Light(on, rim);
        if (pose.Heart > 0)
            on.Art(30, 8 - pose.Heart, Heart, Ink);
        if (pose.Zed > 0)
        {
            on.Art(2 + pose.Zed, 12 - pose.Zed * 2, Zed, Sleepy);
            on.Art(9, 7 - pose.Zed, ["www", ".w.", "www"], Sleepy);
        }
        return on;
    }

    static void Light(Surface on, uint rim)
    {
        var source = (uint[])on.Pixels.Clone();
        uint At(int x, int y) => x < 0 || y < 0 ? 0 : source[y * Width + x];
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < Width; x++)
            if (At(x, y) == Ink['k'] && (At(x - 1, y) == 0 || At(x, y - 1) == 0))
                on.Dot(x, y, rim);
    }

    static void Curve(Surface on, (double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d, int thick)
    {
        (int X, int Y) At(double t)
        {
            double Along(double p, double q, double r, double s) =>
                Math.Pow(1 - t, 3) * p + 3 * Math.Pow(1 - t, 2) * t * q + 3 * (1 - t) * t * t * r + t * t * t * s;
            return (Surface.Round(Along(a.X, b.X, c.X, d.X)), Surface.Round(Along(a.Y, b.Y, c.Y, d.Y)));
        }
        var path = Enumerable.Range(0, CurveSteps).Select(i => At(i / (CurveSteps - 1.0))).ToList();
        foreach (var (x, y) in path)
        {
            on.Rect(x - 1, y, thick + 2, thick, Ink['k']);
            on.Rect(x, y - 1, thick, thick + 2, Ink['k']);
        }
        foreach (var (x, y) in path)
            on.Rect(x, y, thick, thick, Ink['d']);
        foreach (var (x, y) in path.Skip(TipSteps))
            on.Rect(x, y, thick, thick, Ink['w']);
    }

    static void Head(Surface on, int x, int y, Pose pose, string usualEyes = "open")
    {
        var shift = pose.Turn * 2;
        on.Art(x, y, pose.Ear ? HeadFlick : CatArt.Head, Ink);
        on.Art(x + 3 + shift, y + 5, Face, Ink);
        var eyes = pose.Eyes == "" ? usualEyes : pose.Eyes;
        var drawn = Eyes[
            eyes != "open" ? eyes
            : pose.Turn < 0 ? "left"
            : pose.Turn > 0 ? "right"
            : "open"
        ];
        on.Art(x + 3 + shift, y + 6, drawn, Ink);
        on.Art(x + 11 + shift, y + 6, drawn, Ink);
        if (pose.Mouth == "yawn")
            on.Art(x + 5 + shift, y + 9, Yawn, Ink);
        if (pose.Mouth == "tongue")
            on.Rect(x + 8 + shift, y + 11, 1, 2, Ink['t']);
        if (pose.Blush)
        {
            on.Rect(x + 1 + shift, y + 9, 2, 1, Ink['n']);
            on.Rect(x + 14 + shift, y + 9, 2, 1, Ink['n']);
        }
        foreach (var (dx, dy) in new[] { (-2, 8), (-1, 9), (0, 9), (-2, 11), (-1, 10) })
        {
            on.Dot(x + dx + Math.Min(0, shift), y + dy, Ink['s']);
            on.Dot(x + 16 - dx + Math.Max(0, shift), y + dy, Ink['s']);
        }
    }

    static void Sitting(Surface on, Pose pose)
    {
        var (sway, curl) = (Math.Sin(pose.Tail), Math.Cos(pose.Tail) > 0.3);
        Curve(on, (23, 26), (33, 29), (35 + sway * 2, 21), (31 + sway * 3 + (curl ? -2 : 0), curl ? 15 : 14), 3);
        on.Art(BodyX, 20, pose.Breath ? BodyIn : Body, Ink);
        Head(on, HeadX, 8 + pose.Drop, pose);
        if (pose.Paw is { } paw)
        {
            // NOTE: drawn after its own leg, which it covers.
            on.Rect(BodyX + 9, 27, 3, 2, Ink['d']);
            on.Art(BodyX + 10, 17 + pose.Drop + paw, Paw, Ink);
        }
        if (pose.Typing is { } lifted)
            Working(on, lifted);
    }

    static void Working(Surface on, int lifted)
    {
        on.Art(BodyX + 1, 21, Laptop, Ink);
        foreach (var (x, paw) in new[] { (BodyX - 3, 1), (BodyX + 16, 2) })
        {
            var y = lifted == paw ? 24 : 26;
            on.Rect(x, y, 4, 4, Ink['k']);
            on.Rect(x + 1, y + 1, 2, 2, Ink['w']);
        }
    }

    static void Lump(Surface on, double cx, double cy, double rx, double ry)
    {
        bool Inside(int x, int y, int grow) => Math.Pow((x - cx) / (rx + grow), 2) + Math.Pow((y - cy) / (ry + grow), 2) <= 1;
        for (var y = (int)Math.Floor(cy - ry - 2); y <= cy + ry + 2; y++)
        for (var x = (int)Math.Floor(cx - rx - 2); x <= cx + rx + 2; x++)
            if (Inside(x, y, 0))
                on.Dot(x, y, Ink['d']);
            else if (Inside(x, y, 1))
                on.Dot(x, y, Ink['k']);
    }

    static void Stretching(Surface on, Pose pose)
    {
        Curve(on, (31, 17), (36, 12), (34 + Math.Sin(pose.Tail) * 2, 6), (30 + Math.Sin(pose.Tail) * 3, 5), 3);
        Lump(on, 29, 21 - pose.Reach, 7, 6);
        Lump(on, 22, 24 - pose.Reach, 8, 4);
        Lump(on, 31, 26, 3, 3);
        on.Art(27, 28, ["wwwww", "wwwww"], Ink);
        var x = 11 - pose.Reach * 3;
        foreach (var at in new[] { x - 5, x + 5 })
        {
            on.Rect(at - 1, 25, 11, 1, Ink['k']);
            on.Rect(at, 26, 9, 3, Ink['d']);
            on.Rect(at - 1, 26, 1, 3, Ink['k']);
            on.Rect(at, 26, 4, 3, Ink['w']);
            on.Rect(at, 29, 9, 1, Ink['k']);
        }
        Head(on, x + 1, 10 + pose.Reach, pose with { Mouth = pose.Reach > 1 ? "yawn" : "" }, "closed");
    }

    static void Sleeping(Surface on, Pose pose)
    {
        Lump(on, 24, pose.Breath ? 22.5 : 23, 12, pose.Breath ? 7 : 6);
        on.Dither(21, 18, 9, 3, Ink['m'], 0.12);
        Head(on, 7, 16 - pose.Lift, pose, "closed");
        Curve(on, (34, 25), (37, 30), (26, 28), (19 + pose.Twitch, 27 - pose.Twitch * 2), 3);
    }
}
