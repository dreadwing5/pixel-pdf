using PixelPdf.Ask;
using PixelPdf.Pdf;
using PixelPdf.Scans;

namespace PixelPdf.Tests;

public sealed class ScanTests
{
    const double Tall = 10;

    /// <summary>A row as the recogniser gives it: each word is as wide as five points for a letter.</summary>
    static Piece Row(double x, double y, string text, double tall = Tall)
    {
        var words = new List<Word>();
        foreach (var word in text.Split(' '))
        {
            words.Add(new(word, new(x, y, x + word.Length * 5, y + tall)));
            x += word.Length * 5 + 3;
        }
        return new(words);
    }

    [Theory]
    [InlineData("", true, 0, false)]
    [InlineData("", false, 1, true)]
    [InlineData("downloaded from a site that stamps every page of a scan", false, 1, true)]
    [InlineData("a short page of real text, such as the title page of a book", false, 0.1, false)]
    public void OnlyAPictureOfTextIsRecognised(string text, bool empty, double pictureShare, bool recognise) =>
        Assert.Equal(recognise, Pictures.HoldTheText(text, empty, pictureShare));

    [Fact]
    public void AFontWithoutLettersIsRecognised() => Assert.True(Pictures.HoldTheText(new string('\uE001', 900), false, 0));

    [Fact]
    public void ColumnsAreReadOneAfterTheOther()
    {
        var page = new List<Piece> { Row(50, 20, "A heading that runs across both of the columns on this page, from one side to the other") };
        for (var i = 0; i < 5; i++)
        {
            page.Add(Row(300, 50 + i * 12, $"right column number {i}"));
            page.Add(Row(50, 50 + i * 12, $"left column number {i}"));
        }
        var lines = Piece.Together(page).Text.Trim().Split('\n');
        Assert.StartsWith("A heading", lines[0]);
        Assert.Equal(Enumerable.Range(0, 5).Select(i => $"left column number {i}"), lines[1..6]);
        Assert.Equal(Enumerable.Range(0, 5).Select(i => $"right column number {i}"), lines[6..]);
    }

    [Fact]
    public void EveryLetterHasItsPlace()
    {
        var text = Piece.Together([Row(100, 200, "Garage width")]);
        Assert.Equal("Garage width", text.Inside(new(90, 190, 200, 220)));
        Assert.Equal("Garage", text.Inside(new(90, 190, 131, 220)));
        Assert.Single(text.Rows(0, 12));
    }

    [Fact]
    public void RecognisedWordsComeBackAsTheyWereKept()
    {
        var page = new List<Piece> { Row(50, 20.5, "3 Writing numbers"), Row(50, 40, "“Listen” – again") };
        Assert.Equal(Piece.Write(page), Piece.Write(Piece.Read(Piece.Write(page))!));
        Assert.Null(Piece.Read("50 20 half a line"));
    }

    static string Show(IEnumerable<Chapter> all, string indent = "") =>
        string.Concat(all.Select(c => $"{indent}{c.Title} {c.Page}\n{Show(c.Inside, indent + "  ")}"));

    static string Contents(params Piece[] page) => Show(PrintedContents.Read([Piece.Together([.. page]).Lines()], n => n)).ReplaceLineEndings("\n");

    [Fact]
    public void APrintedContentsListKeepsItsLevels()
    {
        var found = Contents(
            Row(50, 10, "Contents", 24),
            Row(50, 50, "Listening skills", 16),
            Row(280, 52, "p13"),
            Row(70, 70, "Getting ready to listen"),
            Row(280, 70, "p15"),
            Row(70, 84, "1 Understanding the context"),
            Row(280, 84, "p15"),
            Row(70, 98, "2 Using the features of a"),
            Row(82, 112, "Reading passage"),
            Row(280, 112, "pl6"),
            Row(40, 126, "2"),
            Row(70, 126, "Following a conversation"),
            Row(280, 126, "p18"),
            Row(70, 140, "1 Identifying the speakers"),
            Row(280, 140, "p18"),
            Row(70, 154, "2 Identifying their"),
            Row(82, 168, "function in a talk p19"),
            Row(50, 200, "Practice tests", 16),
            Row(50, 220, "Practice Test 1"),
            Row(280, 220, "p154"),
            Row(50, 240, "Answer key", 16),
            Row(280, 240, "p366")
        );
        Assert.Equal(
            """
            Listening skills 13
              1 Getting ready to listen 15
                1 Understanding the context 15
                2 Using the features of a Reading passage 16
              2 Following a conversation 18
                1 Identifying the speakers 18
                2 Identifying their function in a talk 19
            Practice tests 154
              Practice Test 1 154
            Answer key 366

            """,
            found
        );
    }

    [Fact]
    public void ANumberedContentsListIsRead() =>
        Assert.Equal(
            "Preface 9\n1 Foundations 13\n  1.1 Reliability 15\n  1.2 Scaling out 20\n2 Storage 41\n  2.1 Logs 44\n",
            Contents(
                Row(50, 50, "Preface . . . . 9"),
                Row(50, 64, "1 Foundations . . . . 13"),
                Row(70, 78, "1.1 Reliability . . . . 15"),
                Row(70, 92, "1.2 Scaling out . . . . 20"),
                Row(50, 106, "2 Storage . . . . 41"),
                Row(70, 120, "2.1 Logs . . . . 44")
            )
        );

    [Fact]
    public void AnOrdinaryPageIsNoContentsList() =>
        Assert.Equal(
            "",
            Contents([.. Enumerable.Range(0, 20).Select(i => Row(50, 50 + i * 12, $"A sentence of the text that says something about item {i % 3}"))])
        );
}
