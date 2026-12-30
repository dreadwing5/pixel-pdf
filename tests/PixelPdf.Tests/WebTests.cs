using PixelPdf.Ask.Helpers;
using PixelPdf.Ask.Tools;
using PixelPdf.Ui;

namespace PixelPdf.Tests;

public sealed class WebTests
{
    const string Page = """
        <div class="result results_links result--ad"><a rel="nofollow" class="result__a" href="https://duckduckgo.com/y.js?ad_domain=shop.example">Buy tides</a></div>
        <div class="result"><h2><a rel="nofollow" class="result__a" href="//duckduckgo.com/l/?uddg=https%3A%2F%2Fexample.org%2Fspring%2Dtide&amp;rut=1">Spring <b>tide</b> &amp; neap tide</a></h2>
        <a class="result__snippet" href="x">The <b>largest</b> range.</a></div>
        <div class="result"><h2><a rel="nofollow" class="result__a" href="http://192.168.1.1/admin">Router</a></h2></div>
        """;

    [Fact]
    public void ResultsAreReadWithoutAdvertisementsAndHomeAddresses()
    {
        var found = Assert.Single(WebSearch.In(Page));
        Assert.Equal(new("Spring tide & neap tide", "https://example.org/spring-tide", "The largest range."), found);
    }

    [Theory]
    [InlineData("https://example.org/a", true)]
    [InlineData("http://example.org/a", false)]
    [InlineData("https://192.168.1.1/", false)]
    [InlineData("https://127.0.0.1/", false)]
    [InlineData("https://nas/", false)]
    [InlineData("file:///etc/passwd", false)]
    public void OnlyTheOpenWebIsRead(string address, bool outside) => Assert.Equal(outside, WebSearch.IsOutside(address));

    [Fact]
    public async Task ABookIsNeverSentAsASearch()
    {
        var said = new List<string>();
        var words = string.Join(' ', Enumerable.Repeat("tide", 60));
        var reply = await new WebTools(said.Add).Box.Use(new("", "search_web", $$"""{"words":"{{words}}"}"""), default);
        Assert.StartsWith("That is too long to search for.", reply);
        Assert.Empty(said);
    }

    [Theory]
    [InlineData("nothing", "{}", "There is no tool called nothing.")]
    [InlineData("search_web", "{}", "words is missing.")]
    [InlineData("search_web", "not JSON", "That did not work.")]
    public async Task AWrongCallIsToldToTheModel(string tool, string given, string reply) =>
        Assert.StartsWith(reply, await new WebTools(_ => { }).Box.Use(new("", tool, given), default));

    [Fact]
    public void TheMostFittingPassagesAreKept()
    {
        var text = string.Join('\n', "Menu", new string('x', 100), "A spring tide comes at full moon and at new moon.", new string('y', 100));
        Assert.Equal("A spring tide comes at full moon and at new moon.", WebTools.About(text, "spring tide", 60));
    }

    [Fact]
    public void ALinkShowsWhereItLeads()
    {
        Assert.Equal(
            "See <a href=\"https://www.example.org/a?b=1&amp;c=2\">Tides</a> (example.org).",
            Rich.Of("See [Tides](https://www.example.org/a?b=1&c=2).", _ => null)
        );
        Assert.Equal("[x](file:///etc/passwd)", Rich.Of("[x](file:///etc/passwd)", _ => null));
    }

    [Fact]
    public void OnlySomeHelpersGetTheAppsOwnTools()
    {
        Assert.Equal(WebAccess.WithTools, new LocalServer().Web);
        Assert.Equal(WebAccess.ByItself, new ClaudeCode().Web);
        Assert.Equal(WebAccess.ByItself, new Codex().Web);
        Assert.Equal(WebAccess.None, new Antigravity().Web);
    }
}
