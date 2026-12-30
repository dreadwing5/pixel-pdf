using System.Text.RegularExpressions;
using PixelPdf.Data;
using PixelPdf.Pdf;
using PixelPdf.Scans;

namespace PixelPdf.Ask;

/// <summary>What is known about a whole book once its pages were read: printed page numbers, contents, captions and an index of what each page is about.</summary>
public sealed partial class Insight(Document doc)
{
    const double Edge = 0.12;
    const int Neighbours = 3,
        LongestGap = 7,
        FirstPages = 40,
        MinRows = 5,
        MostNumberLines = 3,
        ScansBetweenLooks = 20,
        LongestKey = 4,
        MostSteps = 20;
    const string Things = @"Figure|Fig\.|Table|Exercise|Example|Listing|Box|Diagram|Map|Chart|Problem|Theorem",
        Many = @"(\d{1,3}(?:[.\-–]\d{1,3})*)";

    [GeneratedRegex(@"^\d{1,4}$")]
    private static partial Regex OnlyNumber();

    [GeneratedRegex(@"^(\d{1,4})\s{0,3}\D.*|.*\D\s{0,3}?(\d{1,4})$")]
    private static partial Regex NumberAtEnd();

    [GeneratedRegex($@"^({Things})\s*{Many}(?!\d)\s*([:.–—-]?)\s*(\P{{Ll}}.*)?$")]
    private static partial Regex CaptionLine();

    [GeneratedRegex(@"^(\d{1,2}\.\d{1,2})(?![\d.%])\s*(?:$|\d{0,2}\s*\p{Lu})")]
    private static partial Regex Step();

    [GeneratedRegex(@"\b(?:unit|lesson)\s*(\d{1,3})\b", RegexOptions.IgnoreCase)]
    private static partial Regex NamedUnit();

    [GeneratedRegex("(?!)")]
    private static partial Regex NoTitle();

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

    [GeneratedRegex(@"^(?:chapter|unit|module|lesson)?\s*(\d{1,3})\b(?![.\-]\d)", RegexOptions.IgnoreCase)]
    private static partial Regex ChapterNumber();

    /// <summary>What was found on one page. Numbers are how far a printed number is ahead of the page's place in the PDF.</summary>
    sealed record Facts(HashSet<int> Alone, HashSet<int> Mixed, List<(string Name, Caption At)> Captions, List<string> Steps, List<Line> Lines);

    sealed record Caption(int Page, double Y, bool Marked);

    readonly Facts?[] facts = new Facts?[doc.Count];
    Dictionary<string, Caption> captions = [];
    Dictionary<string, List<int>> steps = [];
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
        Array.Clear(facts);
        Pages.Clear();
        (Read, Ready) = (0, false);
    }

    /// <summary>
    /// Reads every page once, behind all other work, starting from nothing. Pages with text come first and take seconds for a
    /// whole book. The words on scanned pages are then recognised, which takes about a second for each.
    /// </summary>
    public async Task Gather(Action<int> progress, CancellationToken stop)
    {
        Forget();
        async Task Learned(int n, PageText text)
        {
            await Task.Run(() => Learn(n, text), stop);
            Read++;
            progress(Read);
        }
        var scanned = new List<int>();
        for (var n = 0; n < doc.Count; n++)
        {
            stop.ThrowIfCancellationRequested();
            try
            {
                var info = await doc.Look(n, Rank.Background);
                if (info.InPicture && Known(n) is { } pieces)
                    info = await doc.Recognised(n, Piece.Together(pieces));
                if (info.InPicture)
                    scanned.Add(n);
                else
                    await Learned(n, info.Text);
            }
            catch (InvalidDataException)
            {
                doc.Text[n] = "";
                doc.Marks[n] ??= [];
                Read++;
            }
        }
        await Publish();
        if (scanned.Count == 0)
            return;
        var recognised = 0;
        await foreach (var (n, pieces) in ScanReader.Read(doc, scanned, stop))
        {
            Store.Write(Store.ScanOf(doc.Key, n), Piece.Write(pieces));
            await Learned(n, (await doc.Recognised(n, Piece.Together(pieces))).Text);
            // NOTE: a scan takes minutes, so its contents list is shown as soon as the first pages are recognised.
            if (++recognised % ScansBetweenLooks == 0)
                await Publish();
        }
        await Publish();

        async Task Publish()
        {
            await Task.Run(Finish, stop);
            Ready = true;
            progress(Read);
        }
    }

    /// <summary>The words that were recognised on a page at an earlier time.</summary>
    List<Piece>? Known(int n) => Store.ScanOf(doc.Key, n) is var file && File.Exists(file) ? Piece.Read(File.ReadAllText(file)) : null;

    void Learn(int n, PageText text)
    {
        var lines = text.Lines();
        var height = doc.Sizes[n].H;
        var edge = lines.Where(l => l.Place.MiddleY < height * Edge || l.Place.MiddleY > height * (1 - Edge)).ToList();
        var alone = new HashSet<int>();
        var mixed = new HashSet<int>();
        foreach (var l in edge.OrderBy(l => Math.Min(l.Place.MiddleY, height - l.Place.MiddleY)).Take(MostNumberLines * 2))
            if (OnlyNumber().IsMatch(l.Text))
                alone.Add(int.Parse(l.Text) - n);
            else if (NumberAtEnd().Match(l.Text) is { Success: true } m)
                mixed.Add(int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) - n);
        facts[n] = new(
            alone,
            mixed,
            [
                .. lines
                    .Select(l => (l.Place.Y0, Match: CaptionLine().Match(l.Text)))
                    .Where(l => l.Match.Success && (l.Match.Groups[3].Length > 0 || l.Match.Groups[4].Success))
                    .Select(l => (Name(l.Match), new Caption(n, l.Y0, l.Match.Groups[3].Length > 0))),
            ],
            [.. lines.Select(l => Step().Match(l.Text)).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct()],
            n < FirstPages ? lines : []
        );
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

    /// <summary>Puts together what is known about the pages so far. The window reads the results meanwhile, so each is replaced as a whole.</summary>
    void Finish()
    {
        if (!doc.HasLabels && Printed() is { Count: > 0 } printed)
        {
            // NOTE: while a scan is still being recognised, the pages to come are taken to count on, so its contents list works already.
            var last = printed.Keys.Max();
            for (var n = last + 1; n < doc.Count; n++)
                if (facts[n] is null)
                    printed[n] = printed[last] + n - last;
            doc.NamePages([.. Enumerable.Range(0, doc.Count).Select(n => printed.TryGetValue(n, out var p) ? $"{p}" : $"[{n + 1}]")]);
        }
        labels = Labelled(doc);
        captions = facts
            .OfType<Facts>()
            .SelectMany(f => f.Captions)
            .GroupBy(c => c.Name)
            .ToDictionary(g => g.Key, g => (g.FirstOrDefault(c => c.At.Marked) is { At: not null } marked ? marked : g.First()).At);
        steps = facts
            .SelectMany((f, n) => (f?.Steps ?? []).Select(s => (Name: s, Page: n)))
            .GroupBy(s => s.Name)
            .ToDictionary(g => g.Key, g => g.Select(s => s.Page).ToList());
        if (doc.Chapters.Count == 0)
        {
            var found = PrintedContents.Read(facts.Take(FirstPages).OfType<Facts>().Select(f => f.Lines), number =>
                labels.TryGetValue($"{number}", out var page) ? page : null
            );
            // NOTE: the window draws the list anew when it is another one, which loses the reader's place in it.
            if (!All(found).Select(c => (c.Title, c.Page)).SequenceEqual(All(Chapters).Select(c => (c.Title, c.Page))))
                Chapters = found;
        }
    }

    /// <summary>The page numbers printed on the pages. A number counts when neighbouring pages run on from it; gaps are filled only between two that agree.</summary>
    Dictionary<int, int> Printed()
    {
        Dictionary<int, int> By(Func<Facts, IEnumerable<int>> pick)
        {
            var seen = facts.Select((f, n) => (Page: n, Facts: f)).Where(f => f.Facts is not null).ToDictionary(f => f.Page, f => pick(f.Facts!).ToHashSet());
            int Support(int n, int drift) =>
                Enumerable.Range(n - Neighbours, 2 * Neighbours + 1).Count(m => seen.TryGetValue(m, out var s) && s.Contains(drift));
            return seen.Where(s => s.Value.Count > 0)
                .Select(s => (s.Key, Drift: s.Value.MaxBy(d => Support(s.Key, d))))
                .Where(s => Support(s.Key, s.Drift) >= 3)
                .ToDictionary(s => s.Key, s => s.Drift);
        }
        var good = By(n => n.Alone);
        if (good.Count < facts.Count(f => f is not null) / 4)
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
    /// so the ones in the unit whose number is named come first, then those whose chapter and section are named in the rest of the question.
    /// </summary>
    public List<int> StepsNamed(string number, string rest, int most)
    {
        if (!steps.TryGetValue(number, out var at))
            return [];
        var words = Ranking.Terms(rest).ToHashSet();
        var unit = NamedUnit().Match(rest);
        var about = Pages.Best(words.Select(w => (w, 1.0)), doc.Count).ToDictionary(p => p.Page, p => p.Score);
        return
        [
            .. at.OrderByDescending(n =>
                    unit is { Success: true } && PathTo(n, number).Any(c => c.Inside.Count > 0 && c.Title.StartsWith($"{unit.Groups[1].Value} "))
                )
                .ThenByDescending(n => Ranking.Terms($"{ChapterOf(n)?.Title} {SectionOf(n)}").Distinct().Count(words.Contains))
                .ThenByDescending(n => about.GetValueOrDefault(n))
                .Take(most),
        ];
    }

    /// <summary>Where the answer key at the back starts on the section that a page is in, or on one numbered exercise of it.</summary>
    public (int Page, int At)? KeyTo(int page, string? step)
    {
        if (Chapters.LastOrDefault(c => KeyTitle().IsMatch(c.Title.Trim())) is not { } key || key.Page <= page)
            return null;
        var end = ChapterOf(key.Page)!.Value.To;
        (int Page, int At) start = (key.Page, 0),
            unit = start;
        var path = PathTo(page, step);
        // NOTE: units often have sections of the same name, so the section is looked for behind the title of its own unit.
        foreach (var above in path.SkipLast(1))
            unit = Printed(TitleOf(above), unit, end) ?? unit;
        if (path.Count == 0 || (Printed(TitleOf(path[^1]), unit, end) ?? Printed(TitleOf(path[^1]), start, end)) is not { } section)
            return null;
        if (step is null)
            return section;
        if (Printed(StepOf(Regex.Escape(step)), section, Math.Min(section.Page + LongestKey, end)) is not { } found)
            return section;
        // NOTE: an exercise without printed answers would be taken for the one of that number in the next section. Then a later number comes first.
        var later =
            step.Split('.') is [var part, var number] && int.TryParse(number, out var k)
                ? StepOf($"{part}\\.(?:{string.Join('|', Enumerable.Range(k + 1, MostSteps))})")
                : NoTitle();
        return Printed(later, section, end) is { } passed && passed.CompareTo(found) < 0 ? section : found;
    }

    /// <summary>The first place from another place on, up to a page, where the text of the book is like this.</summary>
    (int Page, int At)? Printed(Regex words, (int Page, int At) from, int end)
    {
        for (var n = from.Page; n < end; n++)
        {
            var skip = n == from.Page ? from.At : 0;
            if (words.Match((doc.Text[n] ?? "")[skip..]) is { Success: true } m)
                return (n, skip + m.Index);
        }
        return null;
    }

    static Regex StepOf(string number) => new($@"^\s*{number}(?!\.?\d)", RegexOptions.Multiline);

    static Regex TitleOf(Chapter chapter)
    {
        var words = Ranking.Terms(chapter.Title);
        // NOTE: a slash in a scanned title is often recognised as an l, as in "chartldiagram".
        return words.Count == 0 ? NoTitle() : new(string.Join(@"[\WlI|]+(?:\w+\W+){0,2}?", words.Select(Regex.Escape)), RegexOptions.IgnoreCase);
    }

    /// <summary>The parts of the book around a page, from the largest to the smallest. Exercise 2.3 is in section 2, even when section 3 starts on the same page.</summary>
    List<Chapter> PathTo(int page, string? step)
    {
        var path = new List<Chapter>();
        var level = Chapters;
        while (level.LastOrDefault(c => c.Page <= page) is { } last)
        {
            var numbered =
                last.Inside.Count == 0 && step is not null ? level.LastOrDefault(c => c.Page <= page && c.Title.StartsWith($"{step.Split('.')[0]} ")) : null;
            path.Add(numbered ?? last);
            level = last.Inside;
        }
        return path;
    }

    static IEnumerable<Chapter> All(IEnumerable<Chapter> chapters) => chapters.SelectMany(c => All(c.Inside).Prepend(c));

    /// <summary>The title of the smallest part of the book that a page is in.</summary>
    public string SectionOf(int page)
    {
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
