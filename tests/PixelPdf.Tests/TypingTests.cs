using PixelPdf.Pdf;
using PixelPdf.Ui;

namespace PixelPdf.Tests;

/// <summary>What is typed on a page must be there in full, inside the page, and where it was dropped.</summary>
public sealed class TypingTests
{
    static TypingTests() => PangoCairo.Module.Initialize();

    const string Long = "This is the mistake I don't know why I can't see the rest of it";

    /// <summary>The places of all dark dots of a page, from the left edge to the right one and from the top to the bottom.</summary>
    static async Task<Area?> Inked(Document doc, int page)
    {
        var (w, h) = ((int)doc.Sizes[page].W, (int)doc.Sizes[page].H);
        var pixels = await doc.Draw(Rank.Now, page, w, h, 0, true, (0, 0, w, h), default);
        var dark = Enumerable.Range(0, w * h).Where(i => pixels[i * 4 + 1] < 160).Select(i => (X: i % w, Y: i / w)).ToList();
        return dark.Count == 0 ? null : new(dark.Min(d => d.X), dark.Min(d => d.Y), dark.Max(d => d.X), dark.Max(d => d.Y));
    }

    static Mark Typed(string text, double x, double y)
    {
        var (letters, place) = Lettering.Shape(text, "plain", 9, x, y);
        return new(Mark.NewId(), 0, MarkKind.Text, 0x1a4fd6, place)
        {
            Text = text,
            Font = "plain",
            Size = 9,
            Letters = letters,
        };
    }

    [Fact]
    public async Task LongTextIsDrawnToItsEnd()
    {
        var path = SmallPdf.Write(("", 0));
        try
        {
            var doc = await Document.Open(path);
            var mark = Typed(Long, 50, 300);
            await doc.Change(null, mark);
            var drawn = await Inked(doc, 0);
            Assert.InRange(drawn!.Value.X1, mark.Bounds.X1 - 8, mark.Bounds.X1);
            await doc.Close();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void TextGoesOnInTheNextLineAtTheEdge()
    {
        const double Width = 120;
        var (_, one) = Lettering.Shape(Long, "plain", 9, 470, 100);
        var (_, wrapped) = Lettering.Shape(Long, "plain", 9, 470, 100, Width);
        Assert.True(one.Width > Width * 1.5);
        Assert.True(wrapped.Width <= Width + 5);
        Assert.True(wrapped.Height > one.Height * 1.8);
    }

    [Fact]
    public async Task TextInHandIsNotDrawnByThePage()
    {
        var path = SmallPdf.Write(("", 0));
        try
        {
            var doc = await Document.Open(path);
            var mark = Typed("Hello", 50, 300);
            await doc.Change(null, mark);
            var without = await doc.Draw(Rank.Now, 0, 600, 800, 0, true, (0, 0, 600, 800), default, mark.Id);
            Assert.DoesNotContain(Enumerable.Range(0, 600 * 800), i => without[i * 4 + 1] < 160);
            Assert.NotNull(await Inked(doc, 0));
            await doc.Close();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task TextCanBeTakenToAnotherPageAndBack()
    {
        var path = SmallPdf.Write(("", 0), ("", 90));
        try
        {
            var doc = await Document.Open(path);
            var here = Typed("Hello", 50, 300);
            await doc.Change(null, here);
            var there = here.Moved(100, 40) with { Page = 1 };
            await doc.Change(here, there);
            Assert.Null(await Inked(doc, 0));
            Assert.InRange((await Inked(doc, 1))!.Value.X0, 148, 160);
            await doc.Save(path);
            await doc.Close();

            doc = await Document.Open(path);
            await doc.Look(0);
            await doc.Look(1);
            Assert.Empty(doc.Marks[0]!);
            var back = Assert.Single(doc.Marks[1]!);
            Assert.Equal("Hello", back.Text);
            await doc.Change(back, here);
            Assert.Null(await Inked(doc, 1));
            Assert.InRange((await Inked(doc, 0))!.Value.X0, 48, 60);
            await doc.Close();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ClearedTextIsGone()
    {
        var path = SmallPdf.Write(("", 0));
        try
        {
            var doc = await Document.Open(path);
            var mark = Typed("Hello", 50, 300);
            await doc.Change(null, mark);
            await doc.Change(mark, null);
            Assert.Null(await Inked(doc, 0));
            await doc.Close();
        }
        finally
        {
            File.Delete(path);
        }
    }
}
