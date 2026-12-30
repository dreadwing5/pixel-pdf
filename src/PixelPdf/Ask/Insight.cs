using System.Text.RegularExpressions;
using PixelPdf.Data;
using PixelPdf.Pdf;

namespace PixelPdf.Ask;

/// <summary>What is known about a whole book once its pages were read: printed page numbers, contents, captions and an index of what each page is about.</summary>
public sealed partial class Insight(Document doc)
{
    const double Edge = 0.12,
        SameRow = 5,
        Indent = 8,
        MinShareOfPage = 0.4,
        MinRising = 0.8;
    const int Neighbours = 3,
        LongestGap = 7,
        FirstPages = 40,
        MinRows = 5,
        MostNumberLines = 3;
    const string Things = @"Figure|Fig\.|Table|Exercise|Example|Listing|Box|Diagram|Map|Chart|Problem|Theorem",
        Many = @"(\d{1,3}(?:[.\-–]\d{1,3})*)";

    [GeneratedRegex(@"^\d{1,4}$")]
    private static partial Regex OnlyNumber();

    [GeneratedRegex(@"^(\d{1,4})\s{0,3}\D.*|.*\D\s{0,3}?(\d{1,4})$")]
    private static partial Regex NumberAtEnd();

    [GeneratedRegex($@"^({Things})\s*{Many}(?!\d)\s*([:.–—-]?)\s*(\P{{Ll}}.*)?$")]
    private static partial Regex Caption();

    [GeneratedRegex(@"^(\d{1,2}\.\d{1,2})(?![\d.%])\s*(?:$|\d{0,2}\s*\p{Lu})")]
    private static partial Regex Step();

    [GeneratedRegex(@"^(the )?(answers?|solutions?)( key)?$|^answers? to\b", RegexOptions.IgnoreCase)]
    private static partial Regex KeyTitle();

    [GeneratedRegex($@"\b({Things})\s*{Many}(?!\d)")]
    private static partial Regex ThingMention();

    [GeneratedRegex(@"\b[Cc]hapter\s*(\d{1,3})\b(?!\.\d)")]
    private static partial Regex ChapterMention();

    [GeneratedRegex(@"\b(?:[Pp]ages?|pp?\.)\s*(\d{1,4})\b")]
    private static partial Regex PageMention();

    [GeneratedRegex(@"\bhttps?://[^\s<>""()\[\]{}]+[^\s<>""()\[\]{}.,;:!?'’]")]
    private static partial Regex WebAddress();

    [GeneratedRegex(@"^(?<title>.*?\p{L}{2}.*?)[\s.·•…_]*(?<![\d.,])(?<page>\d{1,4})$")]
    private static partial Regex PrintedRow();

    [GeneratedRegex(@"^\d+[.\-]\d")]
    private static partial Regex SubNumber();

    [GeneratedRegex(@"^(chapter|part|unit|module|lesson|appendix)\b|^\d+[.:)]?\s*\p{L}", RegexOptions.IgnoreCase)]
    private static partial Regex MainNumber();

    [GeneratedRegex(@"^(?:chapter|unit|module|lesson)?\s*(\d{1,3})\b(?![.\-]\d)", RegexOptions.IgnoreCase)]
    private static partial Regex ChapterNumber();

    readonly Dictionary<int, (HashSet<int> Alone, HashSet<int> Mixed)> numbers = [];
    readonly Dictionary<string, (int Page, double Y, string Text, bool Marked)> captions = [];
    readonly Dictionary<string, List<int>> steps = [];
    readonly Dictionary<int, List<Line>> front = [];
    Dictionary<string, int> labels = Labelled(doc);

    public Ranking Pages { get; } = new();
    public Dictionary<int, Study> Studies { get; } = [];
    public List<Chapter> Chapters { get; private set; } = doc.Chapters;
    public int Read { get; private set; }
    public bool Ready { get; private set; }

    void Forget()
    {
        lock (Studies)
            Studies.Clear();
        captions.Clear();
        steps.Clear();
        numbers.Clear();
        front.Clear();
        Pages.Clear();
        (Read, Ready) = (0, false);
    }

    /// <summary>Reads every page once, behind all other work, starting from nothing.</summary>
    public async Task Gather(Action<int> progress, CancellationToken stop)
    {
        Forget();
        for (var n = 0; n < doc.Count; n++)
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                var page = n;
                var info = await doc.Look(n, Rank.Background);
                await Task.Run(() => Learn(page, info.Text), stop);
            }
            catch (InvalidDataException)
            {
                doc.Text[n] = "";
                doc.Marks[n] ??= [];
            }
            Read = n + 1;
            progress(Read);
        }
        await Task.Run(Finish, stop);
        Ready = true;
        progress(Read);
    }

    void Learn(int n, PageText text)
    {
        var lines = text.Lines();
        var height = doc.Sizes[n].H;
        if (n < FirstPages)
            front[n] = lines;
        var edge = lines.Where(l => l.Place.MiddleY < height * Edge || l.Place.MiddleY > height * (1 - Edge)).ToList();
        var alone = new HashSet<int>();
        var mixed = new HashSet<int>();
        foreach (var l in edge.OrderBy(l => Math.Min(l.Place.MiddleY, height - l.Place.MiddleY)).Take(MostNumberLines * 2))
            if (OnlyNumber().IsMatch(l.Text))
                alone.Add(int.Parse(l.Text) - n);
            else if (NumberAtEnd().Match(l.Text) is { Success: true } m)
                mixed.Add(int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) - n);
        numbers[n] = (alone, mixed);
        foreach (var l in lines)
            if (
                Caption().Match(l.Text) is { Success: true } m
                && (m.Groups[3].Length > 0 || m.Groups[4].Success)
                && Name(m) is var key
                && (!captions.TryGetValue(key, out var old) || m.Groups[3].Length > 0 && !old.Marked)
            )
                captions[key] = (n, l.Place.Y0, l.Text, m.Groups[3].Length > 0);
        foreach (var l in lines)
            if (Step().Match(l.Text) is { Success: true } m)
            {
                if (!steps.TryGetValue(m.Groups[1].Value, out var at))
                    steps[m.Groups[1].Value] = at = [];
                if (!at.Contains(n))
                    at.Add(n);
            }
        Pages.Add(n, text.Text);
        if (Store.Read(Store.StudyOf(doc.Key, n), Shapes.Default.Study) is { } known)
            Studied(n, known);
    }

    public void Studied(int n, Study s)
    {
        lock (Studies)
            Studies[n] = s;
        Pages.Add(
            n,
            string.Join(
                '\n',
                s.Visuals.Select(v => $"{v.Kind} {v.Description} {v.ReadableValues}")
                    .Concat(s.Tips.Select(t => t.Text))
                    .Append(s.Title)
                    .Append(s.Summary)
                    .Concat(s.Topics)
            )
        );
    }

    static string Name(Match m) => $"{m.Groups[1].Value.Replace("Fig.", "Figure")} {m.Groups[2].Value.Replace('–', '-')}".ToLowerInvariant();

    void Finish()
    {
        if (!doc.HasLabels && Printed() is { Count: > 0 } found)
            doc.NamePages([.. Enumerable.Range(0, doc.Count).Select(n => found.TryGetValue(n, out var p) ? $"{p}" : $"[{n + 1}]")]);
        labels = Labelled(doc);
        if (Chapters.Count == 0)
            Chapters = FromPrintedList();
        front.Clear();
        numbers.Clear();
    }

    /// <summary>The page numbers printed on the pages. A number counts when neighbouring pages run on from it; gaps are filled only between two that agree.</summary>
    Dictionary<int, int> Printed()
    {
        Dictionary<int, int> By(Func<(HashSet<int> Alone, HashSet<int> Mixed), IEnumerable<int>> pick)
        {
            var seen = numbers.ToDictionary(p => p.Key, p => pick(p.Value).ToHashSet());
            int Support(int n, int drift) =>
                Enumerable.Range(n - Neighbours, 2 * Neighbours + 1).Count(m => seen.TryGetValue(m, out var s) && s.Contains(drift));
            return seen.Where(s => s.Value.Count > 0)
                .Select(s => (s.Key, Drift: s.Value.MaxBy(d => Support(s.Key, d))))
                .Where(s => Support(s.Key, s.Drift) >= 3)
                .ToDictionary(s => s.Key, s => s.Drift);
        }
        var good = By(n => n.Alone);
        if (good.Count < doc.Count / 4)
            good = By(n => n.Alone.Concat(n.Mixed));
        if (good.Count < Math.Min(MinRows, doc.Count))
            return [];
        foreach (var n in Enumerable.Range(0, doc.Count).Where(n => !good.ContainsKey(n)).ToList())
        {
            var before = Enumerable.Range(1, LongestGap).Select(k => n - k).Where(good.ContainsKey).Take(1).ToList();
            var after = Enumerable.Range(1, LongestGap).Select(k => n + k).Where(good.ContainsKey).Take(1).ToList();
            if (before.Count > 0 && after.Count > 0 && good[before[0]] == good[after[0]])
                good[n] = good[before[0]];
        }
        var pages = good.Where(g => g.Key + g.Value > 0).ToDictionary(g => g.Key, g => g.Key + g.Value);
        return pages.Values.Distinct().Count() == pages.Count && pages.Any(p => p.Value != p.Key + 1) ? pages : [];
    }

    /// <summary>For a PDF without bookmarks: the contents list printed at the front.</summary>
    List<Chapter> FromPrintedList()
    {
        var rows = new List<(string Title, int Page, double X)>();
        var numbered = doc.Labels.Select((l, i) => (l, i)).Where(l => int.TryParse(l.l, out _)).ToDictionary(l => int.Parse(l.l), l => l.i);
        foreach (var (n, lines) in front.OrderBy(f => f.Key))
        {
            var joined = new List<(string Text, double X)>();
            Line? last = null;
            foreach (var l in lines)
            {
                if (last is not null && Math.Abs(l.Place.MiddleY - last.Place.MiddleY) < SameRow && l.Place.X0 >= last.Place.X1 - 2)
                    joined[^1] = ($"{joined[^1].Text} {l.Text}", joined[^1].X);
                else
                    joined.Add((l.Text, l.Place.X0));
                last = l;
            }
            var hits = joined
                .Select(r => (r.X, Row: PrintedRow().Match(r.Text)))
                .Where(r => r.Row.Success)
                .Select(r => (Title: r.Row.Groups["title"].Value.Trim(' ', '.', '·', '…', '_'), Page: int.Parse(r.Row.Groups["page"].Value), r.X))
                .ToList();
            if (
                hits.Count < MinRows
                || hits.Count < joined.Count * MinShareOfPage
                || hits.Zip(hits.Skip(1)).Count(p => p.Second.Page >= p.First.Page) < (hits.Count - 1) * MinRising
            )
            {
                if (rows.Count > 0)
                    break;
                continue;
            }
            rows.AddRange(hits.Where(h => numbered.ContainsKey(h.Page)).Select(h => (h.Title, numbered[h.Page], h.X)));
        }
        var all = new List<Chapter>();
        if (rows.Count < MinRows)
            return all;
        var edge = rows.Min(r => r.X);
        foreach (var (title, page, x) in rows)
            if (all.Count == 0 || !SubNumber().IsMatch(title) && (MainNumber().IsMatch(title) || x < edge + Indent))
                all.Add(new(title, page, 0, []));
            else
                all[^1].Inside.Add(new(title, page, 0, []));
        return all;
    }

    static Dictionary<string, int> Labelled(Document doc) =>
        doc.Labels.Select((l, i) => (Name: l.ToLowerInvariant(), Page: i)).GroupBy(l => l.Name).ToDictionary(g => g.Key, g => g.First().Page);

    /// <summary>The page someone means by "45": the page with that number printed on it, or else the 45th.</summary>
    public int? PageNamed(string label) =>
        labels.TryGetValue(label.Trim().ToLowerInvariant(), out var i) ? i
        : int.TryParse(label, out var n) && n >= 1 && n <= doc.Count ? n - 1
        : null;

    public int? ChapterStart(int number) =>
        Chapters
            .Concat(Chapters.SelectMany(c => c.Inside))
            .FirstOrDefault(c => ChapterNumber().Match(c.Title) is { Success: true } m && int.Parse(m.Groups[1].Value) == number)
            ?.Page;

    public int? ThingNamed(string kind, string number) => captions.TryGetValue($"{kind} {number}".ToLowerInvariant(), out var c) ? c.Page : null;

    /// <summary>
    /// The pages with an exercise that is only numbered, such as "3.3". Every unit may have one,
    /// so the ones whose chapter and section are named in the rest of the question come first.
    /// </summary>
    public List<int> StepsNamed(string number, string rest, int most)
    {
        if (!steps.TryGetValue(number, out var at))
            return [];
        var words = Ranking.Terms(rest).ToHashSet();
        var about = Pages.Best(words.Select(w => (w, 1.0)), doc.Count).ToDictionary(p => p.Page, p => p.Score);
        return
        [
            .. at.OrderByDescending(n => Ranking.Terms($"{ChapterOf(n)?.Title} {SectionOf(n)}").Distinct().Count(words.Contains))
                .ThenByDescending(n => about.GetValueOrDefault(n))
                .Take(most),
        ];
    }

    /// <summary>Where the answer key at the back starts on the section that a page is in, or on one numbered exercise of it.</summary>
    public (int Page, int At)? KeyTo(int page, string? step)
    {
        var words = Ranking.Terms(SectionOf(page));
        if (words.Count == 0 || Chapters.LastOrDefault(c => KeyTitle().IsMatch(c.Title.Trim())) is not { } key || key.Page <= page)
            return null;
        var title = new Regex(string.Join(@"\W+(?:\w+\W+){0,2}?", words.Select(Regex.Escape)), RegexOptions.IgnoreCase);
        for (var n = key.Page; n < ChapterOf(key.Page)!.Value.To; n++)
        {
            var text = doc.Text[n] ?? "";
            if (title.Match(text) is { Success: true } m)
                return (n, step is null ? m.Index : Math.Max(m.Index, text.IndexOf($"\n{step}", m.Index, StringComparison.Ordinal)));
        }
        return null;
    }

    /// <summary>The title of the smallest part of the book that a page is in.</summary>
    public string SectionOf(int page)
    {
        static IEnumerable<Chapter> All(IEnumerable<Chapter> chapters) => chapters.SelectMany(c => All(c.Inside).Prepend(c));
        return All(Chapters).LastOrDefault(c => c.Page <= page)?.Title ?? "";
    }

    /// <summary>The chapter a page is in, with the first page after it.</summary>
    public (string Title, int From, int To)? ChapterOf(int page)
    {
        for (var i = Chapters.Count - 1; i >= 0; i--)
            if (Chapters[i].Page <= page)
                return (
                    Chapters[i].Title,
                    Chapters[i].Page,
                    i + 1 < Chapters.Count ? Chapters.Skip(i + 1).Select(c => c.Page).FirstOrDefault(p => p > Chapters[i].Page, doc.Count) : doc.Count
                );
        return null;
    }

    /// <summary>Links that are only words on a page: "see page 45", "Figure 3.2", "chapter 7" and web addresses.</summary>
    public List<Jump> Mentions(int n, PageText text)
    {
        var all = new List<Jump>();
        if (!Ready)
            return all;
        var s = text.Text;
        void Add(Match m, int? page, double y, string? address = null)
        {
            if (page != n && text.Rows(m.Index, m.Index + m.Length) is { Count: > 0 } rows)
                all.Add(new([.. rows], page, y, address));
        }
        foreach (Match m in ThingMention().Matches(s))
            if (captions.TryGetValue(Name(m), out var c))
                Add(m, c.Page, c.Y);
        foreach (Match m in ChapterMention().Matches(s))
            if (ChapterStart(int.Parse(m.Groups[1].Value)) is { } start)
                Add(m, start, 0);
        foreach (Match m in PageMention().Matches(s))
            if (labels.TryGetValue(m.Groups[1].Value, out var page))
                Add(m, page, 0);
        foreach (Match m in WebAddress().Matches(s))
            Add(m, null, 0, m.Value);
        return all;
    }
}
