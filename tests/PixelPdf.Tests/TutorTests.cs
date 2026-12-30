using System.Text.Json;
using PixelPdf.Ask;
using PixelPdf.Data;
using PixelPdf.Pdf;

namespace PixelPdf.Tests;

/// <summary>Which pages a question is answered from.</summary>
[Collection(SmallServer.Alone)]
public sealed class TutorTests
{
    const string Filler = "and it says so in enough words that this page is taken for a real page of a book";

    static readonly (string, int)[] Book =
    [
        ($"The Harbour Book teaches sailing {Filler}", 0),
        ($"Tides rise when the moon pulls {Filler}", 0),
        ($"Pilots board large ships {Filler}", 0),
        ($"Anchors hold in clay {Filler}", 0),
    ];

    /// <summary>What the model is given for a question that is asked while a page is open.</summary>
    static async Task<string> Given(string question, int open, Selection? selected = null)
    {
        var before = Store.Settings.Helper;
        var path = SmallPdf.Write(Book);
        using var server = new SmallServer(body =>
            (200, body.Contains("\"stream\":true") ? "data: [DONE]\n\n" : """{"choices":[{"message":{"content":""}}]}""")
        );
        try
        {
            Store.Settings.Helper = "server";
            var doc = await Document.Open(path);
            var insight = new Insight(doc);
            await insight.Gather(_ => { }, default);
            await new Tutor(doc, "Harbour", insight, (_, _) => Task.FromResult<byte[]>([1])).Answer(
                question,
                open,
                selected,
                null,
                _ => { },
                _ => { },
                default
            );
            await doc.Close();
            using var json = JsonDocument.Parse(server.Asked[^1]);
            return json.RootElement.GetProperty("messages")[1].GetProperty("content")[0].GetProperty("text").GetString()!;
        }
        finally
        {
            Store.Settings.Helper = before;
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("What is this about?")]
    [InlineData("hey, summarise this PDF")]
    public async Task AGeneralQuestionIsAboutTheWholeBook(string question) => Assert.StartsWith("### [p. 1]", await Given(question, open: 3));

    [Theory]
    [InlineData("At what page could I read about pilots?", "### [p. 3]")]
    [InlineData("Why does this happen with tides?", "### [p. 2]")]
    public async Task TheBestPageIsFoundWhereverTheReaderIs(string question, string page) => Assert.StartsWith(page, await Given(question, open: 3));

    [Fact]
    public async Task TheOpenPageCountsWhenItIsNamed() => Assert.StartsWith("### [p. 4]", await Given("What is this page about?", open: 3));

    [Fact]
    public async Task ASelectionIsWhatTheQuestionIsAbout()
    {
        var given = await Given("What is this about?", open: 0, new(2, "Pilots board", null));
        Assert.StartsWith("### [p. 3]", given);
        Assert.DoesNotContain("[p. 1]", given);
    }

    [Theory]
    [InlineData("what is this about", true)]
    [InlineData("Give me an overview of the whole document", true)]
    [InlineData("what is this chapter on tides about", false)]
    public void QuestionsAboutTheWholeAreKnown(string question, bool general) => Assert.Equal(general, Ranking.AreGeneral(question));
}
