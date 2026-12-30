using System.Text.RegularExpressions;
using PixelPdf.Pdf;

namespace PixelPdf.Ask;

/// <summary>For a PDF without bookmarks: finds the contents list printed at the front, with its chapters, units and sections.</summary>
static partial class PrintedContents
{
    const int MinRows = 5,
        SmallestStep = 5,
        LargestStep = 50;
    const double MinShareOfPage = 0.4,
        MinRising = 0.8,
        Indent = 8,
        SameHeight = 1.15,
        Heading = 1.2,
        MostHeadings = 0.4;

    // NOTE: recognised text has "pl0" and "p1O" for p10.
    [GeneratedRegex(@"^(?:(?<p>pp?)[.\s]*(?<page>[\dlIO]{1,4})|(?<page>\d{1,4}))$")]
    private static partial Regex OnlyPage();

    [GeneratedRegex(@"^(?<title>.*?\p{L}{2}.*?)[\s.·•…_\uFFFD]*(?<![\d.,])(?<page>\d{1,4})$")]
    private static partial Regex RowWithPage();

    [GeneratedRegex(@"^(?<title>.*?\p{L}{2}.*?)[\s.·•…_]+pp?[.\s]*(?<page>[\dlIO]{1,4})$")]
    private static partial Regex RowWithP();

    [GeneratedRegex(@"^\d+[.\-]\d")]
    private static partial Regex SubNumber();

    [GeneratedRegex(@"^(chapter|part|unit|module|lesson|appendix)\b|^\d+[.:)]?\s*\p{L}", RegexOptions.IgnoreCase)]
    private static partial Regex MainNumber();

    [GeneratedRegex(@"^(\d{1,2})[.:)_–\s]*(?=\p{L})")]
    private static partial Regex LeadingNumber();

    [GeneratedRegex(@"^(table of )?contents$", RegexOptions.IgnoreCase)]
    private static partial Regex OwnTitle();

    [GeneratedRegex(@"[–—,:-]$|\b(and|or|of|the|a|an|to|in|for|with)$", RegexOptions.IgnoreCase)]
    private static partial Regex GoesOn();

    /// <summary>A title in the list. Page is the printed number, or null for a heading without one.</summary>
    sealed record Entry(string Title, int? Page, double X, double Tall)
    {
        public int? Number => Counting(Title);
    }

    /// <summary>The chapters in the list on the first pages. Place finds the page of the PDF with a printed number.</summary>
    public static List<Chapter> Read(IEnumerable<List<Line>> pages, Func<int, int?> place)
    {
        var list = new List<Entry>();
        foreach (var lines in pages)
        {
            var (entries, rows) = On(lines);
            var numbers = entries.Where(e => e.Page is not null).Select(e => e.Page!.Value).ToList();
            var isList =
                numbers.Count >= MinRows
                && numbers.Count >= rows * MinShareOfPage
                && numbers.Zip(numbers.Skip(1)).Count(p => p.Second >= p.First) >= (numbers.Count - 1) * MinRising;
            if (isList)
                list.AddRange(entries);
            else if (list.Count > 0)
                break;
        }
        return list.Count < MinRows ? [] : Nested(list, place);
    }

    /// <summary>The titles on one page and how many rows it has. A long title may run over several rows.</summary>
    static (List<Entry> Entries, int Rows) On(List<Line> lines)
    {
        var entries = new List<Entry>();
        var rows = 0;
        var withP = lines.Count(l => OnlyPage().Match(l.Text).Groups["p"].Success || RowWithP().IsMatch(l.Text)) >= MinRows;
        var usual = Layout.Median(lines.Where(l => !OnlyPage().IsMatch(l.Text)).Select(l => l.Tall));
        foreach (var block in Layout.Blocks(lines, l => l.Place))
        {
            Entry? open = null;
            void End()
            {
                if (open is { } left && left.Tall >= usual * Heading && !OwnTitle().IsMatch(left.Title))
                    entries.Add(left);
                open = null;
            }
            var justNumbered = false;
            foreach (var row in Layout.Rows(block, l => l.Place))
            {
                rows++;
                var fresh = true;
                foreach (var line in row)
                {
                    var alone = OnlyPage().Match(line.Text) is { Success: true } m && (m.Groups["p"].Success || !withP) ? Number(m) : null;
                    if (alone is not null && open is not null && open.Title.Any(char.IsLetter))
                    {
                        entries.Add(open with { Page = alone });
                        (open, justNumbered) = (null, true);
                        continue;
                    }
                    var text = line.Text;
                    if (open is not null && (!fresh || RunsOn(open, line)))
                        open = open with { Title = $"{open.Title} {text}", Tall = open.Title.Any(char.IsLetter) ? open.Tall : line.Tall };
                    else if (open is null && fresh && justNumbered && char.IsLower(text[0]) && row.Count == 1)
                        entries[^1] = entries[^1] with { Title = $"{entries[^1].Title} {text}" };
                    else
                    {
                        End();
                        open = new(text, null, line.Place.X0, line.Tall);
                    }
                    (fresh, justNumbered) = (false, false);
                    if (open is not null && line == row[^1] && (withP ? RowWithP() : RowWithPage()).Match(open.Title) is { Success: true } whole)
                    {
                        entries.Add(open with { Title = whole.Groups["title"].Value, Page = Number(whole) });
                        (open, justNumbered) = (null, true);
                    }
                }
            }
            End();
        }
        return ([.. entries.Select(e => e with { Title = Clean(e.Title) })], rows);
    }

    /// <summary>The number in front of a title.</summary>
    static int? Counting(string title) => LeadingNumber().Match(title) is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    static int? Number(Match m) => int.TryParse(m.Groups["page"].Value.Replace('l', '1').Replace('I', '1').Replace('O', '0'), out var page) ? page : null;

    static string Clean(string title) => LeadingNumber().Replace(title, "$1 ").Trim(' ', '.', '·', '…', '_', '■', '\uFFFD');

    /// <summary>Whether a line goes on with a title that had no page number yet.</summary>
    static bool RunsOn(Entry open, Line next) =>
        char.IsLower(next.Text[0])
        || !open.Title.Any(char.IsLetter)
        || GoesOn().IsMatch(open.Title)
        || LeadingNumber().IsMatch(open.Title)
            && !char.IsDigit(next.Text[0])
            && next.Place.X0 > open.X + Indent
            && Math.Max(open.Tall, next.Tall) < Math.Min(open.Tall, next.Tall) * SameHeight;

    static List<Chapter> Nested(List<Entry> list, Func<int, int?> place)
    {
        var levels = Levels(list);
        var top = new List<Chapter>();
        var open = new Stack<(int Level, List<Chapter> Inside)>();
        open.Push((-1, top));
        for (var i = 0; i < list.Count; i++)
        {
            var page = list.Skip(i).Select(e => e.Page).FirstOrDefault(p => p is not null);
            if (page is null || place(page.Value) is not { } at)
                continue;
            while (open.Peek().Level >= levels[i])
                open.Pop();
            var chapter = new Chapter(list[i].Title, at, 0, []);
            open.Peek().Inside.Add(chapter);
            open.Push((levels[i], chapter.Inside));
        }
        return Counted(top);
    }

    /// <summary>Adds the numbers that were not recognised, where the others in a row show what they are.</summary>
    static List<Chapter> Counted(List<Chapter> row)
    {
        var numbers = row.Select(c => Counting(c.Title)).ToList();
        // NOTE: only up to the last number that was recognised, because the practice tests after the units of a book are not counted.
        var last = numbers.FindLastIndex(n => n is not null);
        var counted = numbers.Select((n, i) => n is null || n == i + 1).All(right => right);
        return
        [
            .. row.Select((c, i) => c with { Title = counted && i < last && numbers[i] is null ? $"{i + 1} {c.Title}" : c.Title, Inside = Counted(c.Inside) }),
        ];
    }

    /// <summary>How deep each title is: 0 for headings in large print, 1 for chapters or units, 2 for what is in them.</summary>
    static int[] Levels(List<Entry> list)
    {
        var usual = Layout.Median(list.Select(e => e.Tall));
        var large = list.Select(e => e.Tall >= usual * Heading).ToArray();
        if (large.Count(l => l) > list.Count * MostHeadings)
            large = new bool[list.Count];
        // NOTE: when the counting starts at 1 again and again, those numbers count the sections of each unit.
        var sections = list.Count(e => e.Number == 1) > 1;
        var edge = list.Min(e => e.X);
        var levels = new int[list.Count];
        Entry? before = null;
        for (var i = 0; i < list.Count; i++)
        {
            var e = list[i];
            var next = i + 1 < list.Count ? list[i + 1] : null;
            var inside =
                sections
                && (
                    e.Number == 1 && !(next?.Number == 1 && next.X > e.X + SmallestStep)
                    || before is not null && e.Number == before.Number + 1 && !(e.X < before.X - SmallestStep && e.X > before.X - LargestStep)
                );
            if (sections)
                (levels[i], before) = (
                    inside ? 2
                    : large[i] ? 0
                    : 1,
                    inside ? e : null
                );
            else if (large[i])
                levels[i] = 0;
            else
                levels[i] = i == 0 || !SubNumber().IsMatch(e.Title) && (MainNumber().IsMatch(e.Title) || e.X < edge + Indent) ? 1 : 2;
        }
        return levels;
    }
}
