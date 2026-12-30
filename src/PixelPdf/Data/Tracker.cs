namespace PixelPdf.Data;

/// <summary>
/// Knows how much of a book has really been read. A page counts once almost all of its height has been on screen and it was
/// looked at for long enough for its amount of text, so jumping or scrolling past does not count.
/// </summary>
public sealed class Tracker
{
    const int Bands = 20;
    const double NeededBands = 0.9,
        WordsPerSecond = 12,
        LeastSeconds = 2,
        MostSeconds = 45,
        MinSpeedSample = 5;
    public const double AwaySeconds = 90;

    readonly Book book;
    readonly bool[] read;
    readonly Dictionary<int, (int Seen, double Seconds)> looking = [];

    public Tracker(Book book, int pages)
    {
        this.book = book;
        read = new bool[pages];
        foreach (var part in book.Read.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = part.Split('-');
            if (!int.TryParse(ends[0], out var from) || !int.TryParse(ends[^1], out var to))
                continue;
            for (var i = Math.Max(0, from); i <= Math.Min(to, pages - 1); i++)
                read[i] = true;
        }
    }

    public int Pages => read.Length;
    public int Done => read.Count(r => r);
    public double Share => read.Length == 0 ? 0 : (double)Done / read.Length;
    public double Seconds => book.Seconds;
    public double Today => book.Days.GetValueOrDefault(Day);
    static string Day => DateTime.Now.ToString("yyyy-MM-dd");

    public bool IsRead(int page) => read[page];

    public string Percent => Of(Done, Pages);

    /// <summary>A percentage as shown, never more than the truth: one page of a long book is 0.2%, and 100% means every page.</summary>
    public static string Of(int done, int all)
    {
        const double Fine = 10;
        if (all == 0 || done == 0)
            return "0%";
        var share = 100.0 * done / all;
        return share < Fine ? $"{Math.Max(0.1, Math.Floor(share * 10) / 10):0.#}%" : $"{Math.Floor(share)}%";
    }

    public int DoneBetween(int from, int to)
    {
        var n = 0;
        for (var i = from; i < Math.Min(to, Pages); i++)
            if (read[i])
                n++;
        return n;
    }

    /// <summary>How long the rest takes at the pace so far, or null while there is too little to go by.</summary>
    public TimeSpan? Left => Done >= MinSpeedSample && Done < Pages && book.Seconds > 0 ? TimeSpan.FromSeconds(book.Seconds / Done * (Pages - Done)) : null;

    public static double Needs(int words) => Math.Clamp(words / WordsPerSecond, LeastSeconds, MostSeconds);

    /// <summary>Counts time spent on what is on screen: for each page, which part of its height is visible, and its number of words. Returns true when a page became read.</summary>
    public bool Look(double seconds, IReadOnlyList<(int Page, double From, double To, int Words)> visible)
    {
        if (visible.Count == 0 || seconds <= 0)
            return false;
        book.Seconds += seconds;
        book.Days[Day] = Today + seconds;
        var all = visible.Sum(v => v.To - v.From);
        var fresh = false;
        if (all <= 0)
            return false;
        foreach (var (page, from, to, words) in visible)
        {
            if (read[page])
                continue;
            var (seen, spent) = looking.GetValueOrDefault(page);
            for (var b = 0; b < Bands; b++)
                if ((b + 0.5) / Bands >= from && (b + 0.5) / Bands <= to)
                    seen |= 1 << b;
            spent += seconds * (to - from) / all;
            looking[page] = (seen, spent);
            if (int.PopCount(seen) >= Bands * NeededBands && spent >= Needs(words))
            {
                read[page] = true;
                looking.Remove(page);
                fresh = true;
            }
        }
        if (fresh)
            Keep();
        return fresh;
    }

    public void Set(int from, int to, bool value)
    {
        for (var i = from; i <= to; i++)
        {
            read[i] = value;
            looking.Remove(i);
        }
        Keep();
    }

    public void Restart()
    {
        Array.Clear(read);
        looking.Clear();
        book.Seconds = 0;
        book.Days.Clear();
        Keep();
    }

    void Keep()
    {
        var parts = new List<string>();
        for (var i = 0; i < read.Length; i++)
        {
            if (!read[i])
                continue;
            var from = i;
            while (i + 1 < read.Length && read[i + 1])
                i++;
            parts.Add(from == i ? $"{i}" : $"{from}-{i}");
        }
        book.Read = string.Join(',', parts);
    }
}
