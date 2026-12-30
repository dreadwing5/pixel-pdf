namespace PixelPdf.Ui.Pixel;

/// <summary>What the cat decides to do, one tick at a time. Nothing here draws.</summary>
sealed class CatMind
{
    public const int TicksPerSecond = 10;
    const int QuietThingsFirst = 3;
    const double ChanceOfSomethingBig = 0.6;

    static readonly string[] Big = ["lick", "stretch", "yawn", "sleep"];
    static readonly string[] Small = ["blink", "slowBlink", "ear", "left", "right"];
    static readonly int[] Paws = [1, 0, 2, 0];

    readonly Random random = new();
    readonly Queue<string> bag = new();
    List<Pose> frames;
    string action = "rest";
    int at,
        ticks,
        sinceBig;

    public CatMind() => frames = Script("rest");

    static IEnumerable<Pose> Hold(int count, Pose pose) => Enumerable.Repeat(pose, count);

    public void Pet() => Start("happy");

    public void Step()
    {
        ticks++;
        if (++at >= frames.Count)
            Start(Choose());
    }

    public Pose Pose(bool busy)
    {
        var (breath, tail) = (ticks % 30 < 14, ticks / 8.0);
        if (busy && action != "happy")
            return new()
            {
                Breath = breath,
                Tail = tail,
                Typing = Paws[ticks / 2 % Paws.Length],
            };
        return frames[at] with { Breath = frames[at].Kind == CatKind.Sleep ? frames[at].Breath : breath, Tail = tail };
    }

    /// <summary>Things are shuffled, with quiet ones in between, so that it never looks like a loop. A cat that was petted washes itself.</summary>
    string Choose()
    {
        if (action == "happy")
            return "lick";
        if (action != "rest")
            return "rest";
        if (sinceBig++ < QuietThingsFirst || random.NextDouble() >= ChanceOfSomethingBig)
            return Small[random.Next(Small.Length)];
        if (bag.Count == 0)
            foreach (var name in Big.OrderBy(_ => random.Next()))
                bag.Enqueue(name);
        sinceBig = 0;
        return bag.Dequeue();
    }

    void Start(string next)
    {
        (action, at) = (next, 0);
        frames = Script(next);
    }

    List<Pose> Script(string name)
    {
        Pose half = new() { Eyes = "half" },
            closed = new() { Eyes = "closed" },
            plain = new(),
            ear = new() { Ear = true };
        Pose Stretch(int reach) => new() { Kind = CatKind.Stretch, Reach = reach };
        return name switch
        {
            "blink" => [.. Hold(1, half), .. Hold(2, closed), .. Hold(1, half)],
            "slowBlink" => [.. Hold(3, half), .. Hold(8, closed), .. Hold(3, half)],
            "ear" => [.. Hold(2, ear), .. Hold(2, plain), .. Hold(2, ear)],
            "left" => [.. Hold(18, new() { Turn = -1 })],
            "right" => [.. Hold(18, new() { Turn = 1 })],
            "lick" =>
            [
                .. Hold(3, half with { Paw = 3 }),
                .. Enumerable
                    .Range(0, 6)
                    .SelectMany(_ => Hold(3, closed with { Paw = 1, Drop = 1, Mouth = "tongue" }).Concat(Hold(3, closed with { Paw = 0 }))),
                .. Hold(3, half with { Paw = 3 }),
            ],
            "stretch" =>
            [
                .. Hold(4, Stretch(0)),
                .. Hold(4, Stretch(1)),
                .. Hold(16, Stretch(2)),
                .. Hold(5, Stretch(1)),
                .. Hold(4, Stretch(0) with { Eyes = "half" }),
            ],
            "yawn" => [.. Hold(4, half), .. Hold(14, closed with { Mouth = "yawn" }), .. Hold(4, closed), .. Hold(4, half)],
            "sleep" =>
            [
                .. Hold(6, closed with { Drop = 1 }),
                .. Enumerable.Range(0, 110 + random.Next(80)).Select(Asleep),
                .. Hold(
                    8,
                    new()
                    {
                        Kind = CatKind.Sleep,
                        Eyes = "half",
                        Lift = 1,
                    }
                ),
                .. Hold(
                    12,
                    new()
                    {
                        Kind = CatKind.Sleep,
                        Eyes = "open",
                        Lift = 2,
                    }
                ),
            ],
            "happy" =>
            [
                .. Enumerable
                    .Range(0, 20)
                    .Select(i => new Pose
                    {
                        Eyes = "happy",
                        Blush = true,
                        Heart = Math.Min(6, 1 + i / 2),
                    }),
            ],
            _ => [.. Hold(25 + random.Next(30), plain)],
        };
    }

    static Pose Asleep(int i) =>
        new()
        {
            Kind = CatKind.Sleep,
            Breath = i % 32 < 16,
            Zed = 1 + i / 8 % 3,
            Ear = i % 47 > 42,
            Twitch =
                i % 61 <= 48 ? 0
                : i % 4 < 2 ? 1
                : 2,
        };
}
