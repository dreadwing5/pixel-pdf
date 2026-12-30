using PixelPdf.Ask;
using PixelPdf.Pdf;
using PixelPdf.Ui;

namespace PixelPdf.Tests;

public sealed class SearchTests
{
    static string[] Found(string text, string words) => [.. Finder.On(0, text, words).Select(h => text[h.From..h.To])];

    [Theory]
    [InlineData("The Garage is wide", "garage", "Garage")]
    [InlineData("a café here", "cafe", "café")]
    [InlineData("two\r\nwords", "two words", "two\r\nwords")]
    [InlineData("an identi-\r\nfying word", "identifying", "identi-\r\nfying")]
    [InlineData("don’t do it", "don't", "don’t")]
    public void WordsAreFoundAsAReaderSeesThem(string text, string words, string found) => Assert.Equal([found], Found(text, words));

    [Fact]
    public void NothingIsFoundForNothing() => Assert.Empty(Found("some text", "  "));

    [Fact]
    public void TheWordsAroundAHitAreWhole()
    {
        const string Text = "one two three four five six seven eight nine ten";
        var (before, words, after) = Finder.Around(Text, Finder.On(0, Text, "five")[0], 8);
        Assert.Equal(("four ", "five", " six"), (before, words, after));
    }

    [Fact]
    public void ThePageAboutSomethingComesFirst()
    {
        var pages = new Ranking();
        pages.Add(0, "This page mentions an index once among many other words about databases and disks");
        pages.Add(1, "Indexes. Building an index. When indexing helps, and what an index costs");
        pages.Add(2, "Nothing of interest");
        Assert.Equal([1, 0], pages.Best([("index", 1)], 4).Select(p => p.Page));
        pages.Clear();
        Assert.Empty(pages.Best([("index", 1)], 4));
    }

    [Theory]
    [InlineData("What is a load balancer?", 0, true)]
    [InlineData("explain consistent hashing", 12, true)]
    [InlineData("load balancer", 12, false)]
    [InlineData("balancer", 0, false)]
    [InlineData("things that stand nowhere", 0, true)]
    [InlineData("", 0, false)]
    public void AQuestionIsToldFromWordsToFind(string words, int places, bool question) => Assert.Equal(question, AskBar.IsQuestion(words, places));

    [Fact]
    public async Task AnExerciseThatIsOnlyNumberedIsFound()
    {
        var path = SmallPdf.Write(("3.3 Read about tides", 0), ("Nothing", 0), ("3.3 6Listen to the garage owner", 0), ("It costs 3.3 pounds", 0));
        try
        {
            var doc = await Document.Open(path);
            var insight = new Insight(doc);
            await insight.Gather(_ => { }, default);
            Assert.Equal([2, 0], insight.StepsNamed("3.3", "how wide is the garage?", 4));
            var tutor = new Tutor(doc, "Tides", insight, (_, _) => Task.FromResult<byte[]>([]));
            Assert.Equal([2, 0], tutor.Named("what is exercise 3.3 about the garage?", 0));
            Assert.Equal([0, 2], tutor.Named("what is exercise 3.3 about the garage on this page?", 0));
            await doc.Close();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("3.5", "3.5 / three and a half", true)]
    [InlineData("hlp528", "HLP 528", true)]
    [InlineData("4.5", "3.5 / three and a half", false)]
    [InlineData("35", "3.5", false)]
    public void AnAnswerMustBeOneTheKeyAllows(string wrote, string says, bool same) => Assert.Equal(same, Checker.Agree(wrote, says));

    [Fact]
    public void MistakesAreToldWithBothSides()
    {
        var said = Checker.Tell([new("3.3", "3", "4.5", "3.5", false), new("3.3", "4", "B", "B", true)], "17", "366");
        Assert.StartsWith("One mistake in 2 answers.", said);
        Assert.Contains("- **3.3, 3**: you have **4.5**, the book says **3.5**", said);
        Assert.EndsWith("Right: 3.3, 4 (B)", said);
    }
}
