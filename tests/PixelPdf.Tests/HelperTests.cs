using PixelPdf.Ask.Helpers;
using PixelPdf.Ask.Tools;
using PixelPdf.Data;

namespace PixelPdf.Tests;

[Collection(SmallServer.Alone)]
public sealed class HelperTests
{
    [Theory]
    [InlineData("http://127.0.0.1:1234/v1", true)]
    [InlineData("http://rtx:11434/v1", true)]
    [InlineData("http://192.168.1.20/v1", true)]
    [InlineData("http://[::1]:8080/v1", true)]
    [InlineData("https://api.openai.com/v1", false)]
    [InlineData("http://8.8.8.8/v1", false)]
    public void OnlyTheReadersOwnNetworkIsLocal(string address, bool local) => Assert.Equal(local, LocalServer.IsNear(address));

    [Theory]
    [InlineData("""{"a": 1}""", """{"a": 1}""")]
    [InlineData("Here it is:\n```json\n{\"a\": {\"b\": 2}}\n```\nDone.", "{\"a\": {\"b\": 2}}")]
    [InlineData("no JSON at all", "no JSON at all")]
    public void JsonIsFoundAmongWords(string answer, string json) => Assert.Equal(json, Helper.JsonIn(answer));

    [Fact]
    public void ABookIsNeverStudiedInTheCloud()
    {
        var before = Store.Settings.Helper;
        foreach (var helper in Choice.All)
        {
            Store.Settings.Helper = helper.Id;
            Assert.Same(helper, Choice.ForQuestions);
            Assert.True(Choice.ForStudy.IsLocal);
        }
        Store.Settings.Helper = before;
    }

    static string Words(string words) => $"data: {{\"choices\":[{{\"delta\":{{\"content\":\"{words}\"}}}}]}}\n\ndata: [DONE]\n\n";

    [Fact]
    public async Task AModelThatCannotSeeAnswersFromTheWords()
    {
        using var server = new SmallServer(body =>
            body.Contains("image_url") ? (400, """{"error":{"message":"this model cannot see"}}""") : (200, Words("Forty"))
        );
        var helper = new LocalServer();
        Assert.Null(await helper.Connect(default));
        Assert.Equal("small-model", helper.Model);
        Assert.Equal("Forty", await All(helper.Stream([new("user", "How many?", [1, 2, 3])], 10, default)));
        Assert.Contains("How many?", server.Asked[^1]);
    }

    [Fact]
    public async Task AServerWithoutToolsStillAnswers()
    {
        using var server = new SmallServer(body => body.Contains("\"tools\"") ? (400, """{"error":"tools need another template"}""") : (200, Words("Forty")));
        var helper = new LocalServer();
        Assert.Equal("Forty", await All(helper.Stream([new("user", "How many?")], 10, default, new WebTools(_ => { }))));
        Assert.Equal(2, server.Asked.Count);
        await All(helper.Stream([new("user", "And now?")], 10, default, new WebTools(_ => { })));
        Assert.Equal(3, server.Asked.Count);
    }

    [Fact]
    public async Task AToolIsUsedAndItsResultGoesBackToTheModel()
    {
        // NOTE: servers send the name and the words of a call in pieces. The address was never found, so nothing leaves this PC.
        const string Wish =
            "data: {\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"a1\",\"function\":{\"name\":\"read_web_page\",\"arguments\":\"{\\\"addr\"}}]}}]}\n\n"
            + "data: {\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"arguments\":\"ess\\\":\\\"https://example.com/?book=words\\\"}\"}}]}}]}\n\ndata: [DONE]\n\n";
        using var server = new SmallServer(body => (200, body.Contains("tool_call_id") ? Words("Done") : Wish));
        Assert.Equal("Done", await All(new LocalServer().Stream([new("user", "Look it up")], 10, default, new WebTools(_ => { }))));
        Assert.Contains("Only an address that search_web gave can be read.", server.Asked[^1]);
    }

    [Fact]
    public async Task OllamaUsesToolsAndThenPutsThePictureAway()
    {
        const string Wish =
            """{"message":{"role":"assistant","content":"","tool_calls":[{"function":{"name":"read_web_page","arguments":{"address":"https://example.com/"}}}]},"done":true}""";
        using var server = new SmallServer(body => (200, body.Contains("tool_name") ? """{"message":{"content":"Done"},"done":true}""" : Wish));
        var before = Store.Settings.LocalPort;
        Store.Settings.LocalPort = server.Port;
        try
        {
            Assert.Equal("Done", await All(new LaptopOllama().Stream([new("user", "Look it up", [1, 2, 3])], 10, default, new WebTools(_ => { }))));
        }
        finally
        {
            Store.Settings.LocalPort = before;
        }
        Assert.Contains("\"images\"", server.Asked[0]);
        Assert.DoesNotContain("\"images\"", server.Asked[1]);
        Assert.Contains("Only an address that search_web gave can be read.", server.Asked[1]);
    }

    [Fact]
    public async Task AModelThatNeverStopsSearchingIsStopped()
    {
        const string Wish = "data: {\"choices\":[{\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"name\":\"none\",\"arguments\":\"{}\"}}]}}]}\n\n";
        using var server = new SmallServer(_ => (200, Wish));
        await All(new LocalServer().Stream([new("user", "Look it up")], 10, default, new WebTools(_ => { })));
        Assert.Equal(Toolbox.MostRounds + 1, server.Asked.Count);
        Assert.DoesNotContain("\"tools\"", server.Asked[^1]);
    }

    static async Task<string> All(IAsyncEnumerable<string> pieces)
    {
        var all = "";
        await foreach (var piece in pieces)
            all += piece;
        return all;
    }
}
