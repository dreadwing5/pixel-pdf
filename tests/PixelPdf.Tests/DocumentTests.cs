using PixelPdf.Pdf;

namespace PixelPdf.Tests;

public sealed class DocumentTests : IDisposable
{
    readonly List<string> files = [];

    string File(params (string, int)[] pages)
    {
        files.Add(SmallPdf.Write(pages));
        return files[^1];
    }

    public void Dispose() => files.ForEach(System.IO.File.Delete);

    static readonly Area Place = new(100, 120, 220, 150);

    static Mark New(MarkKind kind) => new(Mark.NewId(), 0, kind, 0x1a4fd6, Place);

    public static TheoryData<int, MarkKind> TurnsAndKinds()
    {
        var all = new TheoryData<int, MarkKind>();
        foreach (var turn in new[] { 0, 90, 180, 270 })
        foreach (var kind in new[] { MarkKind.Ink, MarkKind.Highlight, MarkKind.Underline, MarkKind.StrikeOut, MarkKind.Text, MarkKind.Box })
            all.Add(turn, kind);
        return all;
    }

    [Theory]
    [MemberData(nameof(TurnsAndKinds))]
    public async Task AnAnnotationComesBackAsItWasSaved(int turn, MarkKind kind)
    {
        var path = File(("Hello there", turn));
        var mark = New(kind) with
        {
            Width = 4,
            Strokes =
                kind == MarkKind.Ink
                    ?
                    [
                        [104, 124, 160, 146, 216, 126],
                    ]
                    : [],
            Rows = kind is MarkKind.Highlight or MarkKind.Underline or MarkKind.StrikeOut ? [Place] : [],
            Text = kind == MarkKind.Text ? "Grüße, नमस्ते\nsecond line" : "",
            Font = kind == MarkKind.Text ? "hand" : "",
            Size = 16,
            Letters = kind == MarkKind.Text ? new("MLLZ", [104, 124, 160, 146, 216, 126]) : null,
        };
        var doc = await Document.Open(path);
        await doc.Look(0);
        await doc.Change(null, mark);
        await doc.Save(path);
        await doc.Close();

        var again = await Document.Open(path);
        await again.Look(0);
        var back = Assert.Single(again.Marks[0]!);
        Assert.Equal((mark.Id, kind, mark.Colour, mark.Text, mark.Font), (back.Id, back.Kind, back.Colour, back.Text, back.Font));
        Near(mark.Bounds, back.Bounds);
        foreach (var (before, after) in mark.Rows.Zip(back.Rows))
            Near(before, after);
        Assert.Equal(mark.Rows.Length, back.Rows.Length);
        if (kind == MarkKind.Ink)
        {
            Assert.Equal(4, back.Width, 1.0);
            Assert.All(mark.Strokes[0].Zip(back.Strokes[0]), p => Assert.Equal(p.First, p.Second, 0.1));
        }
        await again.Close();
    }

    static void Near(Area a, Area b) => Assert.All(new[] { a.X0 - b.X0, a.Y0 - b.Y0, a.X1 - b.X1, a.Y1 - b.Y1 }, gap => Assert.InRange(gap, -0.1, 0.1));

    /// <summary>The share of pixels in the middle of the annotation that are not white.</summary>
    static async Task<(int Red, int Green, int Blue)> Colour(Document doc, double x, double y)
    {
        var (w, h) = ((int)doc.Sizes[0].W, (int)doc.Sizes[0].H);
        var pixels = await doc.Draw(Rank.Now, 0, w, h, 0, true, (0, 0, w, h), default);
        var at = ((int)y * w + (int)x) * 4;
        return (pixels[at + 2], pixels[at + 1], pixels[at]);
    }

    [Fact]
    public async Task AMarkerStrokeLetsThePageShowThrough()
    {
        var doc = await Document.Open(File(("Hello", 0)));
        await doc.Change(
            null,
            New(MarkKind.Ink) with
            {
                Colour = 0xff0000,
                Width = 20,
                Opacity = 0.4,
                Strokes =
                [
                    [104, 135, 216, 135],
                ],
            }
        );
        var (red, green, _) = await Colour(doc, 160, 135);
        Assert.Equal(255, red);
        Assert.InRange(green, 120, 185);
        await doc.Close();
    }

    [Fact]
    public async Task AnErasedAnnotationComesBackWithUndoAndIsGoneAfterSaving()
    {
        var path = File(("Hello", 0));
        var mark = New(MarkKind.Ink) with
        {
            Width = 10,
            Strokes =
            [
                [104, 135, 216, 135],
            ],
        };
        var doc = await Document.Open(path);
        await doc.Change(null, mark);
        await doc.Change(mark, null);
        Assert.Equal((255, 255, 255), await Colour(doc, 160, 135));
        await doc.Change(null, mark);
        Assert.NotEqual((255, 255, 255), await Colour(doc, 160, 135));
        await doc.Change(mark, null);
        await doc.Save(path);
        await doc.Close();
        var again = await Document.Open(path);
        await again.Look(0);
        Assert.Empty(again.Marks[0]!);
        await again.Close();
    }

    [Fact]
    public async Task ACopyIsANewFileAndLeavesTheOriginalAlone()
    {
        var (path, copy) = (File(("Hello", 0)), File(("Hello", 0)));
        System.IO.File.Delete(copy);
        var before = System.IO.File.ReadAllBytes(path);
        var doc = await Document.Open(path);
        await doc.Change(null, New(MarkKind.Box));
        await doc.Save(copy);
        await doc.Close();
        Assert.Equal(before, System.IO.File.ReadAllBytes(path));
        var again = await Document.Open(copy);
        await again.Look(0);
        Assert.Single(again.Marks[0]!);
        await again.Close();
    }

    [Fact]
    public async Task AMovedAnnotationIsOnlyThereOnce()
    {
        var path = File(("Hello", 0));
        var mark = New(MarkKind.Ink) with
        {
            Width = 10,
            Strokes =
            [
                [104, 135, 216, 135],
            ],
        };
        var doc = await Document.Open(path);
        await doc.Change(null, mark);
        await doc.Change(mark, mark.Moved(0, 200));
        Assert.Equal((255, 255, 255), await Colour(doc, 160, 135));
        await doc.Save(path);
        Assert.NotEqual((255, 255, 255), await Colour(doc, 160, 335));
        await doc.Close();
        var again = await Document.Open(path);
        await again.Look(0);
        Assert.Equal(320, Assert.Single(again.Marks[0]!).Bounds.Y0, 1.0);
        await again.Close();
    }

    [Fact]
    public async Task TheTextStandsWhereItIsPrinted()
    {
        var doc = await Document.Open(File(("Hello there", 0), ("Turned page", 90)));
        var first = (await doc.Look(0)).Text;
        Assert.Equal("Hello there", first.Text.Trim());
        var row = Assert.Single(first.Rows(0, 5));
        Assert.InRange(row.X0, 70, 75);
        Assert.InRange(row.MiddleY, 88, 102);
        Assert.Equal((6, 11), first.WordAt(8));
        Assert.Equal((800, 600), doc.Sizes[1]);
        await doc.Close();
    }

    [Fact]
    public async Task ABookIsRecognisedWhateverIsMarkedInIt()
    {
        var path = File(("Hello there", 0), ("Second", 0));
        var other = File(("Hello there", 0), ("Another", 0));
        var doc = await Document.Open(path);
        var key = doc.Key;
        await doc.Change(null, New(MarkKind.Box));
        await doc.Save(path);
        await doc.Close();
        var (again, different) = (await Document.Open(path), await Document.Open(other));
        Assert.Equal(key, again.Key);
        Assert.NotEqual(key, different.Key);
        await again.Close();
        await different.Close();
    }

    [Fact]
    public async Task AFileThatChangedElsewhereIsNoticed()
    {
        var path = File(("Hello", 0));
        var doc = await Document.Open(path);
        Assert.False(doc.ChangedElsewhere());
        await System.IO.File.AppendAllTextAsync(path, "\n");
        Assert.True(doc.ChangedElsewhere());
        await doc.Close();
    }

    [Fact]
    public async Task SomethingThatIsNoPdfIsRefused()
    {
        var path = File(("Hello", 0));
        await System.IO.File.WriteAllTextAsync(path, "not a PDF");
        await Assert.ThrowsAsync<InvalidDataException>(() => Document.Open(path));
    }
}
