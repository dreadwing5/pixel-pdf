using System.Net;
using System.Text;
using PixelPdf.Ask.Helpers;
using PixelPdf.Data;

namespace PixelPdf.Tests;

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

    [Fact]
    public async Task AModelThatCannotSeeAnswersFromTheWords()
    {
        using var server = new HttpListener();
        var address = $"http://127.0.0.1:{Random.Shared.Next(20000, 50000)}/v1/";
        server.Prefixes.Add(address);
        server.Start();
        var asked = new List<string>();
        var serving = Task.Run(async () =>
        {
            for (var i = 0; i < 3; i++)
            {
                var call = await server.GetContextAsync();
                var body = await new StreamReader(call.Request.InputStream).ReadToEndAsync();
                asked.Add(body);
                var blind = body.Contains("image_url");
                call.Response.StatusCode = blind ? 400 : 200;
                var reply =
                    call.Request.Url!.AbsolutePath.EndsWith("models") ? """{"data":[{"id":"small-model"}]}"""
                    : blind ? """{"error":{"message":"this model cannot see"}}"""
                    : "data: {\"choices\":[{\"delta\":{\"content\":\"For\"}}]}\n\ndata: {\"choices\":[{\"delta\":{\"content\":\"ty\"}}]}\n\ndata: [DONE]\n\n";
                call.Response.Close(Encoding.UTF8.GetBytes(reply), true);
            }
        });
        Store.Settings.Server = address;
        var helper = new LocalServer();
        Assert.Null(await helper.Connect(default));
        Assert.Equal("small-model", helper.Model);
        var answer = "";
        await foreach (var piece in helper.Stream([new("user", "How many?", [1, 2, 3])], 10, default))
            answer += piece;
        await serving;
        Assert.Equal("Forty", answer);
        Assert.Contains("How many?", asked[2]);
    }
}
