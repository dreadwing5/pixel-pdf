using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PixelPdf.Ask.Helpers;

namespace PixelPdf.Ask.Tools;

/// <summary>A page that a search found.</summary>
public sealed record Found(string Title, string Address, string Says);

/// <summary>Searches the web without an account, and reads pages that a search found.</summary>
public static partial class WebSearch
{
    const int MostFound = 5,
        MostRedirects = 4,
        LargestPage = 2_000_000,
        SecondsToWait = 12;

    static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.All })
    {
        Timeout = TimeSpan.FromSeconds(SecondsToWait),
        MaxResponseContentBufferSize = LargestPage,
        DefaultRequestHeaders = { { "User-Agent", "PixelPDF/1.1 (Linux PDF reader)" }, { "Accept-Language", "en" } },
    };

    [GeneratedRegex("""<a[^>]*class="result__a"[^>]*href="([^"]+)"[^>]*>(.*?)</a>""", RegexOptions.Singleline)]
    private static partial Regex Result();

    [GeneratedRegex("""class="result__snippet"[^>]*>(.*?)</a>""", RegexOptions.Singleline)]
    private static partial Regex Snippet();

    [GeneratedRegex(
        @"<(script|style|noscript|svg|nav|header|footer|aside|form|template)\b.*?</\1\s*>|<!--.*?-->",
        RegexOptions.Singleline | RegexOptions.IgnoreCase
    )]
    private static partial Regex NotText();

    [GeneratedRegex(@"</?(p|div|br|li|ul|ol|h\d|tr|table|section|article|blockquote|pre)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex LineEnd();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex Mark();

    [GeneratedRegex(@"[^\S\n]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s*\n\s*")]
    private static partial Regex EmptyLines();

    public static async Task<List<Found>> Search(string words, CancellationToken stop)
    {
        using var form = new FormUrlEncodedContent([new("q", words)]);
        using var reply = await Http.PostAsync("https://html.duckduckgo.com/html/", form, stop);
        var found = reply.IsSuccessStatusCode ? In(await reply.Content.ReadAsStringAsync(stop)) : [];
        // NOTE: DuckDuckGo sometimes asks for proof of being human instead of answering. Wikipedia has a real interface for programs.
        return found.Count > 0 ? found : await Wikipedia(words, stop);
    }

    /// <summary>The results in DuckDuckGo's plain page, without the advertisements.</summary>
    public static List<Found> In(string page)
    {
        var all = new List<Found>();
        var results = Result().Matches(page);
        for (var i = 0; i < results.Count && all.Count < MostFound; i++)
        {
            var address = Target(WebUtility.HtmlDecode(results[i].Groups[1].Value));
            if (!IsOutside(address))
                continue;
            var end = i + 1 < results.Count ? results[i + 1].Index : page.Length;
            var says = Snippet().Match(page, results[i].Index, end - results[i].Index);
            all.Add(new(TextOf(results[i].Groups[2].Value), address, TextOf(says.Groups[1].Value)));
        }
        return all;
    }

    static string Target(string address)
    {
        const string Wrapped = "uddg=";
        if (address.Contains("duckduckgo.com/y.js"))
            return "";
        return address.IndexOf(Wrapped, StringComparison.Ordinal) is var at and >= 0
            ? Uri.UnescapeDataString(address[(at + Wrapped.Length)..].Split('&')[0])
            : address;
    }

    static async Task<List<Found>> Wikipedia(string words, CancellationToken stop)
    {
        var address = $"https://en.wikipedia.org/w/api.php?action=query&list=search&format=json&srlimit={MostFound}&srsearch={Uri.EscapeDataString(words)}";
        using var json = JsonDocument.Parse(await Http.GetStringAsync(address, stop));
        return
        [
            .. json
                .RootElement.GetProperty("query")
                .GetProperty("search")
                .EnumerateArray()
                .Select(r =>
                {
                    var title = r.GetProperty("title").GetString()!;
                    return new Found(
                        title,
                        $"https://en.wikipedia.org/wiki/{Uri.EscapeDataString(title.Replace(' ', '_'))}",
                        TextOf(r.GetProperty("snippet").GetString()!)
                    );
                }),
        ];
    }

    /// <summary>The words of a web page, or null when it cannot be read. Every address on the way is checked, so that a page cannot lead into the reader's own network.</summary>
    public static async Task<string?> Read(string address, CancellationToken stop)
    {
        for (var i = 0; i < MostRedirects; i++)
        {
            if (!IsOutside(address))
                break;
            using var reply = await Http.GetAsync(address, stop);
            if (reply.Headers.Location is { } next && (int)reply.StatusCode is >= 300 and < 400)
            {
                address = new Uri(new Uri(address), next).ToString();
                continue;
            }
            var kind = reply.Content.Headers.ContentType?.MediaType ?? "";
            return reply.IsSuccessStatusCode && (kind.StartsWith("text/") || kind.EndsWith("xhtml+xml"))
                ? TextOf(await reply.Content.ReadAsStringAsync(stop))
                : null;
        }
        return null;
    }

    /// <summary>Whether an address is a secure one on the internet, not in the reader's own network.</summary>
    public static bool IsOutside(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "https" && !LocalServer.IsNear(address);

    public static string TextOf(string html)
    {
        var text = Mark().Replace(LineEnd().Replace(NotText().Replace(html, " "), "\n"), "");
        return EmptyLines().Replace(Spaces().Replace(WebUtility.HtmlDecode(text), " "), "\n").Trim();
    }
}
