using System.Text.RegularExpressions;

namespace PixelPdf.Ask;

/// <summary>Finds the pages that are about something, best first (BM25), from their text and from what was written about their pictures.</summary>
public sealed partial class Ranking
{
    const double Saturation = 1.2,
        LengthWeight = 0.75;
    static readonly HashSet<string> Common =
    [
        .. "a an the of to in on at for and or is are was were be do does did how what which who whom when where why i me my we you your it its this that these those can could should would will with about from as by if not have has had tell show give find explain please book page pages there any some mean means between".Split(
            ' '
        ),
    ];

    static readonly HashSet<string> General =
    [
        .. "what's whats who's about summary summarise summarize overview topic topics cover covers covered contain contains teach teaches learn pdf book document file paper text whole entire all short brief quick general generally main idea ideas subject content contents kind type sort read reading hey hi hello ok okay so just really want know".Split(
            ' '
        ),
    ];

    readonly Dictionary<string, List<(int Page, int Times)>> places = [];
    readonly Dictionary<int, int> lengths = [];
    long total;

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}]+(?:['’][\p{L}]+)?(?:[#+]+)?")]
    private static partial Regex Word();

    public static List<string> Terms(string text)
    {
        var all = Word().Matches(text.ToLowerInvariant()).Select(m => m.Value).ToList();
        var useful = all.Where(w => !Common.Contains(w) && (w.Length > 1 || char.IsDigit(w[0]))).ToList();
        return useful.Count > 0 ? useful : all;
    }

    /// <summary>Whether words are about a document as a whole, such as "what is this book about", and so stand on no page in particular.</summary>
    public static bool AreGeneral(string text) => Terms(text).All(w => Common.Contains(w) || General.Contains(w));

    /// <summary>A rough word stem, the same for "indexes", "indexing" and "index".</summary>
    static string Stem(string w)
    {
        if (w.Length > 3 && (w.EndsWith("'s") || w.EndsWith("’s")))
            w = w[..^2];
        foreach (var (end, put) in new[] { ("ies", "y"), ("sses", "ss"), ("ing", ""), ("ed", ""), ("es", ""), ("s", "") })
            if (w.Length - end.Length + put.Length >= 3 && w.EndsWith(end) && !(end == "s" && w.EndsWith("ss")))
            {
                w = w[..^end.Length] + put;
                break;
            }
        return w.Length > 3 && w[^1] == 'e' ? w[..^1]
            : w.Length > 4 && w[^1] == w[^2] ? w[..^1]
            : w;
    }

    public void Clear()
    {
        lock (places)
        {
            places.Clear();
            lengths.Clear();
            total = 0;
        }
    }

    public void Add(int page, string text)
    {
        lock (places)
        {
            var words = Word().Matches(text.ToLowerInvariant()).Select(m => Stem(m.Value)).ToList();
            lengths[page] = lengths.GetValueOrDefault(page) + words.Count;
            total += words.Count;
            foreach (var g in words.GroupBy(w => w))
            {
                if (!places.TryGetValue(g.Key, out var list))
                    places[g.Key] = list = [];
                list.Add((page, g.Count()));
            }
        }
    }

    public List<(int Page, double Score)> Best(IEnumerable<(string Word, double Weight)> words, int most)
    {
        lock (places)
        {
            var score = new Dictionary<int, double>();
            if (lengths.Count == 0)
                return [];
            var usual = Math.Max(1, (double)total / lengths.Count);
            foreach (
                var (word, weight) in words
                    .Select(w => (Stem(w.Word.ToLowerInvariant()), w.Weight))
                    .GroupBy(w => w.Item1)
                    .Select(g => (g.Key, g.Max(w => w.Weight)))
            )
            {
                if (!places.TryGetValue(word, out var list))
                    continue;
                var rare = Math.Log(1 + (lengths.Count - list.Count + 0.5) / (list.Count + 0.5));
                foreach (var (page, times) in list)
                    score[page] =
                        score.GetValueOrDefault(page)
                        + weight * rare * times * (Saturation + 1) / (times + Saturation * (1 - LengthWeight + LengthWeight * lengths[page] / usual));
            }
            return [.. score.OrderByDescending(s => s.Value).ThenBy(s => s.Key).Take(most).Select(s => (s.Key, s.Value))];
        }
    }
}
