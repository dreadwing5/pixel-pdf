using System.Text;
using System.Text.RegularExpressions;

namespace PixelPdf.Ui;

/// <summary>Turns the light Markdown of an answer into what a label shows, with the pages it cites as links.</summary>
public static partial class Rich
{
    public const string PageLink = "page:";

    [GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial Regex Bold();

    [GeneratedRegex(@"(?<![\w*])\*([^*\s][^*]*)\*(?![\w*])")]
    private static partial Regex Slanted();

    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex Code();

    [GeneratedRegex(@"\[(?:pp?\.|pages?)\s*([^\]]{1,60})\]", RegexOptions.IgnoreCase)]
    private static partial Regex Cited();

    [GeneratedRegex(@"\[([^\[\]]+)\]\((https://[^\s()""*`]+)\)")]
    private static partial Regex WebLink();

    [GeneratedRegex(@"\[?\b(\d{1,4}|[ivxl]{1,7})\b\]?")]
    private static partial Regex PageName();

    [GeneratedRegex(@"^(\s*)[-*•]\s+")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"^\s*#+\s*(.*)$")]
    private static partial Regex Heading();

    public static string Of(string answer, Func<string, int?> pageNamed)
    {
        var all = new StringBuilder();
        foreach (var line in Escape(answer).Trim().Split('\n'))
        {
            var words = Heading().Match(line) is { Success: true } head
                ? $"**{head.Groups[1].Value.Trim('*')}**"
                : Bullet().Replace(line, m => $"{m.Groups[1].Value}  •  ");
            words = WebLink().Replace(words, Outside);
            words = Code().Replace(words, "<tt>$1</tt>");
            words = Slanted().Replace(Bold().Replace(words, "<b>$1</b>"), "<i>$1</i>");
            all.Append(Cited().Replace(words, m => Links(m, pageNamed))).Append('\n');
        }
        return all.ToString().TrimEnd();
    }

    /// <summary>A link with the site it leads to beside it, because a title can say anything.</summary>
    static string Outside(Match link) =>
        Uri.TryCreate(link.Groups[2].Value, UriKind.Absolute, out var uri)
            ? $"<a href=\"{link.Groups[2].Value}\">{link.Groups[1].Value}</a> ({Escape(uri.Host.StartsWith("www.") ? uri.Host[4..] : uri.Host)})"
            : link.Value;

    static string Links(Match cited, Func<string, int?> pageNamed)
    {
        var found = PageName().Matches(cited.Groups[1].Value).Select(m => m.Groups[1].Value).Where(name => pageNamed(name) is not null).ToList();
        return found.Count == 0 ? cited.Value : string.Join(", ", found.Select(name => $"<a href=\"{PageLink}{pageNamed(name)}\">p. {name}</a>"));
    }

    public static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
