namespace PixelPdf.Pdf;

/// <summary>Puts what stands on a page in the order it is read: column by column, and row by row in each.</summary>
static class Layout
{
    const double SameRow = 0.5,
        FromMiddle = 0.2,
        MostCrossing = 0.2,
        ColumnWidth = 3.5,
        Overlap = 2,
        MostNarrow = 0.35,
        MostNarrowStarts = 0.5;
    const int FewestInColumn = 4;

    /// <summary>The page in blocks to read one after the other. A line across two columns ends the blocks above it.</summary>
    public static List<List<T>> Blocks<T>(IReadOnlyCollection<T> all, Func<T, Area> place)
    {
        if (Gutter([.. all.Select(place)]) is not { } at)
            return all.Count == 0
                ? []
                :
                [
                    [.. all],
                ];
        var blocks = new List<List<T>>();
        var top = double.MinValue;
        void Between(double end)
        {
            var here = all.Where(i => !Crosses(place(i), at) && place(i).MiddleY >= top && place(i).MiddleY < end).ToList();
            blocks.AddRange(Blocks([.. here.Where(i => place(i).X1 <= at)], place));
            blocks.AddRange(Blocks([.. here.Where(i => place(i).X1 > at)], place));
            top = end;
        }
        foreach (var wide in all.Where(i => Crosses(place(i), at)).OrderBy(i => place(i).MiddleY))
        {
            Between(place(wide).MiddleY);
            blocks.Add([wide]);
        }
        Between(double.MaxValue);
        return blocks;
    }

    /// <summary>The rows of a block from top to bottom, each from left to right.</summary>
    public static List<List<T>> Rows<T>(IEnumerable<T> block, Func<T, Area> place)
    {
        var rows = new List<List<T>>();
        foreach (var item in block.OrderBy(i => place(i).MiddleY))
            if (rows.Count > 0 && Beside(place(item), rows[^1]))
                rows[^1].Add(item);
            else
                rows.Add([item]);
        foreach (var row in rows)
            row.Sort((a, b) => place(a).X0.CompareTo(place(b).X0));
        return rows;

        // NOTE: on a page that was scanned at an angle the rows lie close together, but what stands under a word is never beside it.
        bool Beside(Area next, List<T> row) =>
            row.All(i => place(i).X1 <= next.X0 + Overlap || place(i).X0 >= next.X1 - Overlap)
            && next.MiddleY - place(row[^1]).MiddleY < Math.Min(place(row[^1]).Height, next.Height) * SameRow;
    }

    static bool Crosses(Area a, double x) => a.X0 < x && a.X1 > x;

    /// <summary>Where the empty strip between two columns is, or null when the page has only one.</summary>
    static double? Gutter(List<Area> all)
    {
        if (all.Count < 2 * FewestInColumn)
            return null;
        var page = Area.Around(all);
        var tall = Median(all.Select(a => a.Height));
        double? best = null;
        var (fewest, widest) = (all.Count * MostCrossing, 0.0);
        foreach (var x in all.Select(a => a.X1).Where(x => x > page.X0 + page.Width * FromMiddle && x < page.X1 - page.Width * FromMiddle).Distinct())
        {
            var crossing = all.Count(a => Crosses(a, x));
            var right = all.Where(a => a.X0 >= x).ToList();
            if (crossing > fewest || right.Count < FewestInColumn)
                continue;
            var gap = right.Min(a => a.X0) - x;
            if (crossing == fewest && gap <= widest)
                continue;
            // NOTE: the page numbers of a contents list or the figures of a table stand in a strip of their own too, but are too narrow for a column.
            if (!IsColumn(all.Where(a => a.X1 <= x)) || !IsColumn(right))
                continue;
            (best, fewest, widest) = (x + gap / 2, crossing, gap);
        }
        return best;

        bool IsColumn(IEnumerable<Area> side)
        {
            var rows = Rows(side, a => a);
            bool Narrow(Area a) => a.Width < tall * ColumnWidth;
            return rows.Count >= FewestInColumn
                && rows.Count(r => r.All(Narrow)) <= rows.Count * MostNarrow
                && rows.Count(r => Narrow(r[0])) <= rows.Count * MostNarrowStarts;
        }
    }

    public static double Median(IEnumerable<double> all) => all.Order().ToList() is { Count: > 0 } sorted ? sorted[sorted.Count / 2] : 0;
}
