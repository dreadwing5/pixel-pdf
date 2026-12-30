namespace PixelPdf.Ui.Pixel;

/// <summary>The animated picture over the shelf. Drawn frame by frame, with the cat between what is behind and in front of it.</summary>
abstract class Scene
{
    public const int Width = 201,
        Height = 50,
        CatX = 134;

    readonly Surface still = new(Width, Height),
        on = new(Width, Height);

    /// <summary>The row the cat sits on.</summary>
    protected abstract int Ledge { get; }
    protected abstract uint Rim { get; }
    protected abstract void Background(Surface on);
    protected abstract void Behind(Surface on, int frame);

    protected Scene() => Background(still);

    public static Scene For(Look look) => look.Dark ? new LoFiScene() : new DuskScene();

    public int CatY => Ledge - Cat.Height + 1;

    public Surface Draw(int frame, Pose cat)
    {
        on.Copy(still);
        Behind(on, frame);
        on.Lay(CatX, CatY, Cat.Draw(cat, Rim));
        return on;
    }

    /// <summary>Where something is that crosses the picture again and again.</summary>
    protected static int Across(int frame, double speed) => (int)Math.Floor(frame * speed) % (Width + 80) - 40;

    protected static void Cloud(Surface on, int x, int y, (int X, int Y, int Width)[] puffs, uint top, uint under)
    {
        foreach (var (dx, dy, wide) in puffs)
        {
            on.Rect(x + dx + 2, y + dy - 1, wide - 4, 1, top);
            on.Rect(x + dx, y + dy, wide, 1, top);
            on.Rect(x + dx + 1, y + dy + 1, wide - 2, 1, under);
        }
    }

    protected static void Wire(Surface on, (int X, int Y) from, (int X, int Y) to, int sag, uint colour)
    {
        for (var x = from.X; x <= to.X; x++)
        {
            var t = (double)(x - from.X) / (to.X - from.X);
            on.Dot(x, Surface.Round(from.Y + (to.Y - from.Y) * t + sag * 4 * t * (1 - t)), colour);
        }
    }
}

/// <summary>A rooftop at sunset, with birds, clouds and a city whose windows light up.</summary>
sealed class DuskScene : Scene
{
    static readonly uint Night = Surface.Rgb("#3a2a5e"),
        Plum = Surface.Rgb("#643b74"),
        Rose = Surface.Rgb("#a5527e"),
        Coral = Surface.Rgb("#dc7072"),
        Amber = Surface.Rgb("#f49c66"),
        Gold = Surface.Rgb("#fdc878"),
        Sun = Surface.Rgb("#ffeeb4"),
        Far = Surface.Rgb("#8b4a76"),
        Near = Surface.Rgb("#4a2c5a"),
        Roof = Surface.Rgb("#2a1d42"),
        Edge = Surface.Rgb("#6f4670"),
        Lamp = Surface.Rgb("#ffd484"),
        Ink = Surface.Rgb("#1c1230"),
        Leaf = Surface.Rgb("#4f8a6c");
    static readonly Dictionary<char, uint> Bird = new() { ['b'] = Ink },
        Leaves = new() { ['l'] = Leaf };
    const int Chimney = 189,
        ChimneyTop = 30;

    // NOTE: filled by Background, which the base constructor calls. An initialiser here would run first and is not needed.
    List<(int X, int Y)>? windows;

    protected override int Ledge => 43;
    protected override uint Rim => Surface.Rgb("#ffb47c");

    protected override void Background(Surface on)
    {
        on.Rect(0, 0, Width, Ledge, Gold);
        on.Bands(0, 37, [Night, Plum, Rose, Coral, Amber, Gold], 4);
        foreach (var (x, y) in new[] { (9, 3), (31, 6), (77, 2), (113, 5), (171, 3), (190, 8) })
            on.Dot(x, y, Gold);
        SunSet(on);
        City(on);
        WaterTower(on);
        on.Rect(14, 9, 2, Ledge - 9, Ink);
        on.Rect(9, 12, 12, 1, Ink);
        on.Rect(10, 16, 10, 1, Ink);
        Wire(on, (15, 12), (200, 4), 17, Ink);
        Wire(on, (15, 16), (200, 11), 18, Near);
        Rooftop(on);
    }

    static void SunSet(Surface on)
    {
        on.Disc(58, 29, 13, Gold);
        on.Disc(58, 29, 10, Sun);
        on.Rect(45, 29, 27, 1, Amber);
        on.Rect(45, 32, 27, 1, Amber);
        on.Rect(45, 34, 27, 2, Coral);
    }

    void City(Surface on)
    {
        var dice = new Dice(11);
        for (var x = -3; x < Width; )
        {
            var (wide, top) = (8 + dice.Below(11), 30 + dice.Below(8));
            on.Rect(x, top, wide - 1, Ledge - top, Far);
            if (dice.Next() > 0.6)
                on.Rect(x + 2, top - 2, 3, 2, Far);
            for (var wx = x + 2; wx < x + wide - 3; wx += 3)
                if (dice.Next() > 0.7)
                    on.Dot(wx, top + 2 + dice.Below(3) * 2, Gold);
            x += wide;
        }
        windows = [];
        for (var x = 1; x < Width; )
        {
            var (wide, top) = (11 + dice.Below(12), 35 + dice.Below(5));
            on.Rect(x, top, wide, Ledge - top, Near);
            on.Rect(x, top, wide, 1, Far);
            for (var wx = x + 2; wx < x + wide - 2; wx += 4)
            for (var wy = top + 2; wy < Ledge - 2; wy += 4)
                if (dice.Next() > 0.45)
                    windows.Add((wx, wy));
            x += wide + dice.Below(4);
        }
    }

    static void WaterTower(Surface on)
    {
        on.Rect(94, 22, 11, 8, Near);
        on.Rect(96, 20, 7, 2, Near);
        on.Rect(99, 18, 1, 2, Near);
        on.Rect(94, 25, 11, 1, Far);
        on.Rect(95, 30, 1, 10, Near);
        on.Rect(103, 30, 1, 10, Near);
        for (var x = 96; x < 103; x++)
            on.Dot(x, 30 + (x - 95), Near);
    }

    void Rooftop(Surface on)
    {
        on.Rect(0, Ledge, Width, 1, Edge);
        on.Rect(0, Ledge + 1, Width, 1, Ink);
        on.Rect(0, Ledge + 2, Width, Height - Ledge - 2, Roof);
        for (var x = 3; x < Width; x += 12)
        {
            on.Rect(x, Ledge + 3, 6, 1, Near);
            on.Rect(x + 6, Ledge + 5, 6, 1, Near);
        }
        on.Rect(185, 33, 9, 10, Roof);
        on.Rect(184, 31, 11, 2, Edge);
        on.Rect(185, 37, 9, 1, Near);
        on.Rect(119, 39, 7, 4, Coral);
        on.Rect(118, 38, 9, 1, Amber);
        on.Art(117, 30, ["....ll.....", ".ll.lll.ll.", "lllllllllll", ".lll.llll..", "..llllll.ll", "ll.lllllll.", ".llllllll..", "...llll...."], Leaves);
        foreach (var (x, y) in new[] { (121, 32), (124, 35), (119, 36) })
            on.Dot(x, y, Gold);
    }

    protected override void Behind(Surface on, int frame)
    {
        Cloud(on, Across(frame, 0.06), 8, [(0, 0, 22), (8, -2, 12), (14, 2, 20)], Coral, Rose);
        Cloud(on, Across(frame + 2600, 0.04), 16, [(0, 0, 17), (5, -2, 9)], Amber, Coral);
        Cloud(on, Across(frame + 700, 0.09), 4, [(0, 0, 13), (4, 2, 14)], Rose, Plum);
        for (var i = 0; i < windows!.Count; i++)
        {
            var lit = ((frame + i * 37) / 90 * 7 + i) % 9 != 0;
            on.Rect(windows[i].X, windows[i].Y, 2, 2, lit ? Lamp : Roof);
        }
        Birds(on, frame);
        Smoke(on, frame);
        on.Dot(99, 17, frame % 30 < 8 ? Gold : Ink);
    }

    static void Birds(Surface on, int frame)
    {
        var flight = frame % 320 - 20;
        foreach (var (dx, dy) in new[] { (0, 0), (-7, 3), (-12, -1) })
        {
            var up = (int)Math.Floor((frame + dx) / 3.0) % 2 != 0;
            on.Art(
                Math.Floor(flight * 1.3) + dx,
                17 + dy + Surface.Round(Math.Sin(flight / 24.0)),
                up ? ["b...b", ".b.b.", "..b.."] : [".....", "bb.bb", "..b.."],
                Bird
            );
        }
        on.Art(66, 20, frame % 130 < 40 ? ["bb...", ".bbb.", ".bbbb", "..b.."] : ["...bb", ".bbb.", "bbbb.", "..b.."], Bird);
    }

    static void Smoke(Surface on, int frame)
    {
        for (var puff = 0; puff < 4; puff++)
        {
            var age = (frame / 3.0 + puff * 6) % 24;
            on.Rect(
                Chimney + Surface.Round(Math.Sin(age / 4) * 2 + age / 5),
                ChimneyTop - Math.Floor(age / 2),
                age > 10 ? 3 : 2,
                age > 16 ? 1 : 2,
                age > 14 ? Plum : Far
            );
        }
    }
}

/// <summary>A warm room on a rainy night: books, a record player and a window over the city.</summary>
sealed class LoFiScene : Scene
{
    static readonly uint Wall = Surface.Rgb("#4a2d36"),
        Shade = Surface.Rgb("#3a222e"),
        Dark = Surface.Rgb("#2a1822"),
        Wood = Surface.Rgb("#8a5138"),
        WoodLight = Surface.Rgb("#b97a4a"),
        Sky = Surface.Rgb("#2b3458"),
        SkyLow = Surface.Rgb("#465078"),
        Town = Surface.Rgb("#1f2442"),
        Rain = Surface.Rgb("#8e9cc8"),
        Lamp = Surface.Rgb("#ffd98a"),
        Amber = Surface.Rgb("#f0a35c"),
        Red = Surface.Rgb("#c65d57"),
        Green = Surface.Rgb("#5f8c66"),
        Cream = Surface.Rgb("#f3e2c4"),
        Ink = Surface.Rgb("#170d16");
    const int WindowX = 82,
        WindowY = 3,
        WindowWidth = 92,
        WindowHeight = 35;

    List<(int X, int Start, double Speed)>? drops;

    protected override int Ledge => 43;
    protected override uint Rim => Surface.Rgb("#ffc47a");

    protected override void Background(Surface on)
    {
        var dice = new Dice(5);
        on.Rect(0, 0, Width, Height, Wall);
        for (var x = 5; x < Width; x += 9)
            on.Rect(x, 0, 1, Ledge, Shade);
        Window(on, dice);
        Curtains(on);
        Books(on, 12, 17, dice);
        Books(on, 12, 32, dice);
        Plant(on);
        Desk(on);
        RecordPlayer(on);
        DeskLamp(on);
        drops = [.. Enumerable.Range(0, 34).Select(_ => (dice.Below(WindowWidth - 2), dice.Below(WindowHeight), 1 + dice.Next() * 1.4))];
    }

    static void Window(Surface on, Dice dice)
    {
        on.Rect(WindowX - 3, WindowY - 2, WindowWidth + 6, WindowHeight + 5, Dark);
        on.Rect(WindowX - 2, WindowY - 1, WindowWidth + 4, WindowHeight + 2, Wood);
        on.Rect(WindowX, WindowY, WindowWidth, WindowHeight, Sky);
        on.Dither(WindowX, WindowY + 14, WindowWidth, 6, SkyLow, 0.5);
        on.Rect(WindowX, WindowY + 20, WindowWidth, WindowHeight - 20, SkyLow);
        for (var at = WindowX; at < WindowX + WindowWidth; )
        {
            var wide = Math.Min(6 + dice.Below(9), WindowX + WindowWidth - at);
            var top = WindowY + 17 + dice.Below(11);
            on.Rect(at, top, wide, WindowY + WindowHeight - top, Town);
            for (var wx = at + 1; wx < at + wide - 1; wx += 3)
            for (var wy = top + 2; wy < WindowY + WindowHeight - 1; wy += 3)
                if (dice.Next() > 0.72)
                    on.Dot(wx, wy, dice.Next() > 0.3 ? Amber : Lamp);
            at += wide;
        }
        on.Disc(WindowX + 14, WindowY + 8, 4, Cream);
        on.Disc(WindowX + 16, WindowY + 7, 3, Sky);
        on.Rect(WindowX + 30, WindowY, 2, WindowHeight, Wood);
        on.Rect(WindowX + 61, WindowY, 2, WindowHeight, Wood);
        on.Rect(WindowX, WindowY + 15, WindowWidth, 1, Wood);
        on.Rect(WindowX - 5, WindowY + WindowHeight + 1, WindowWidth + 10, 2, WoodLight);
    }

    static void Curtains(Surface on)
    {
        foreach (var (at, isLeft) in new[] { (WindowX - 9, true), (WindowX + WindowWidth + 2, false) })
        {
            for (var row = 0; row < 39; row++)
            {
                var wide = row < 24 ? 8 - row / 8 : 5 + (row - 24) / 4;
                var from = isLeft ? at : at + 8 - wide;
                on.Rect(from, 1 + row, wide, 1, Red);
                for (var fold = 1; fold < wide; fold += 3)
                    on.Dot(from + fold, 1 + row, Shade);
            }
            on.Rect(isLeft ? at : at + 3, 25, 5, 1, Amber);
        }
        on.Rect(WindowX - 11, 0, WindowWidth + 22, 1, Ink);
    }

    static void Books(Surface on, int x, int shelf, Dice dice)
    {
        uint[] colours = [Red, Green, Cream, Amber, SkyLow, WoodLight];
        for (var at = x; at < x + 40; )
        {
            var (wide, tall) = (2 + dice.Below(2), 6 + dice.Below(4));
            on.Rect(at, shelf - tall, wide, tall, colours[dice.Below(colours.Length)]);
            on.Rect(at, shelf - tall + 1, wide, 1, Dark);
            at += wide + (dice.Next() > 0.8 ? 2 : 0);
        }
        on.Rect(x - 2, shelf, 45, 2, Wood);
        on.Rect(x - 2, shelf + 2, 45, 1, Dark);
    }

    static void Plant(Surface on)
    {
        on.Rect(58, 9, 9, 6, WoodLight);
        on.Rect(57, 8, 11, 2, Amber);
        on.Rect(62, 0, 1, 8, Ink);
        foreach (var (x, length) in new[] { (57, 16), (61, 9), (66, 21) })
            for (var row = 0; row < length; row++)
            {
                var sway = Surface.Round(Math.Sin(row / 2.4));
                on.Dot(x + sway, 10 + row, Green);
                if (row % 3 == 0)
                    on.Rect(x + sway + (row % 2 != 0 ? 1 : -2), 10 + row, 2, 2, Green);
            }
        on.Art(59, 3, ["..ll..l", ".lllll.", "lll.lll", ".l.lll.", "..lll.."], new Dictionary<char, uint> { ['l'] = Green });
    }

    void Desk(Surface on)
    {
        on.Rect(0, Ledge, Width, 1, WoodLight);
        on.Rect(0, Ledge + 1, Width, 6, Wood);
        on.Rect(0, Ledge + 2, Width, 1, Dark);
        for (var at = 7; at < Width; at += 31)
            on.Rect(at, Ledge + 4, 12, 1, WoodLight);
        on.Rect(125, 37, 8, 6, Cream);
        on.Rect(125, 39, 8, 1, Red);
        on.Rect(133, 38, 2, 1, Cream);
        on.Rect(134, 39, 1, 2, Cream);
        on.Rect(133, 41, 2, 1, Cream);
    }

    static void RecordPlayer(Surface on)
    {
        on.Rect(83, 30, 12, 13, Cream);
        on.Disc(89, 36, 3, Red);
        on.Rect(96, 39, 25, 4, WoodLight);
        on.Rect(96, 39, 25, 1, Cream);
        on.Rect(99, 37, 17, 2, Ink);
        on.Rect(101, 36, 13, 1, Ink);
        on.Rect(101, 39, 13, 1, Ink);
        on.Rect(105, 36, 5, 2, Red);
        on.Rect(107, 35, 1, 1, Cream);
        on.Rect(119, 32, 1, 8, Cream);
        on.Rect(115, 35, 4, 1, Cream);
        on.Dot(118, 41, Lamp);
        on.Dot(115, 41, Ink);
    }

    static void DeskLamp(Surface on)
    {
        for (var row = 0; row < 13; row++)
            on.Dither(174 - row, 31 + row, 17 + row, 1, Amber, 0.25);
        on.Rect(186, 41, 9, 2, Ink);
        for (var row = 0; row < 16; row++)
            on.Rect(190 - Math.Max(0, 8 - row) / 2, 26 + row, 2, 1, Ink);
        on.Art(
            175,
            21,
            [".....gggg....", "...gggggggg..", "..gggggggggg.", ".gggggggggggg", "ggggggggggggg", "..lllllllll.."],
            new Dictionary<char, uint> { ['g'] = Green, ['l'] = Lamp }
        );
    }

    protected override void Behind(Surface on, int frame)
    {
        foreach (var (dx, start, speed) in drops!)
        {
            var row = (int)Math.Floor(start + frame * speed) % (WindowHeight - 3);
            if (dx is < 29 or (> 32 and < 60) or > 63)
                on.Rect(WindowX + dx, WindowY + row, 1, 3, Rain);
        }
        foreach (var (dx, offset) in new[] { (7, 0), (44, 40), (78, 90) })
            on.Rect(WindowX + dx, WindowY + (frame + offset) / 7 % (WindowHeight - 3), 1, 2, Cream);
        Steam(on, frame);
        Music(on, frame);
        for (var bulb = 0; bulb < 16; bulb++)
        {
            var at = WindowX - 8 + bulb * 7;
            on.Dot(at, 1, Ink);
            on.Rect(at, 2, 1, 2, (frame / 14 + bulb) % 4 != 0 ? Amber : Cream);
        }
    }

    static void Steam(Surface on, int frame)
    {
        for (var wisp = 0; wisp < 2; wisp++)
        for (var age = 0; age < 8; age++)
            if ((age + frame / 3 + wisp * 3) % 4 != 0)
                on.Dot(127 + wisp * 3 + Surface.Round(Math.Sin((age * 2 - frame / 4.0) / 3 + wisp)), 35 - age, age > 4 ? Rain : Cream);
    }

    static void Music(Surface on, int frame)
    {
        var turn = frame / 2 % 6;
        on.Rect(new[] { 101, 104, 110, 112, 109, 103 }[turn], new[] { 37, 36, 36, 37, 38, 38 }[turn], 2, 1, Rain);
        var note = frame / 3 % 24;
        if (note < 16)
            on.Art(
                104 + Surface.Round(Math.Sin(note / 3.0) * 2),
                29 - note,
                [".nn", ".n.", "nn.", "nn."],
                new Dictionary<char, uint> { ['n'] = note > 10 ? Rain : Cream }
            );
    }
}
