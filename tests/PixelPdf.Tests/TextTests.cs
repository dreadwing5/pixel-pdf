using PixelPdf.Books;
using PixelPdf.Ui;

namespace PixelPdf.Tests;

public sealed class TextTests
{
    static int? Page(string name) => int.TryParse(name, out var n) && n < 400 ? n + 1 : null;

    [Theory]
    [InlineData("**Bold** and *slanted* and `code`", "<b>Bold</b> and <i>slanted</i> and <tt>code</tt>")]
    [InlineData("2 * 3 * 4 < 30 & more", "2 * 3 * 4 &lt; 30 &amp; more")]
    [InlineData("## A heading", "<b>A heading</b>")]
    [InlineData("- one\n- two", "  •  one\n  •  two")]
    [InlineData("See [p. 15].", "See <a href=\"page:16\">p. 15</a>.")]
    [InlineData("See [pp. 15, 17].", "See <a href=\"page:16\">p. 15</a>, <a href=\"page:18\">p. 17</a>.")]
    [InlineData("No such [p. 999].", "No such [p. 999].")]
    [InlineData("**unfinished", "**unfinished")]
    public void AnAnswerBecomesWhatALabelShows(string answer, string shown) => Assert.Equal(shown, Rich.Of(answer, Page));

    [Theory]
    [InlineData("Designing Data-Intensive Applications", "/x/a.pdf", "Designing Data-Intensive Applications")]
    [InlineData("untitled", "/x/My_Book.pdf", "My Book")]
    [InlineData("Microsoft Word - chapter1.doc", "/x/My Book (site.com).pdf", "My Book")]
    [InlineData("", "/x/System Design_ An insider's guide -- Alex Xu -- 2, 2020 -- 27f.pdf", "System Design An insider's guide")]
    [InlineData("", "/x/(2020).pdf", "(2020)")]
    public void ABookGetsAReadableName(string title, string path, string name) => Assert.Equal(name, Titles.For(title, path));
}
