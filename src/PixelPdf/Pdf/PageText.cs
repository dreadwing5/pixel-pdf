using System.Text;
using static PixelPdf.Pdf.Native;

namespace PixelPdf.Pdf;

/// <summary>A printed line. Start and End are positions in the page's text, Tall is the height of its first letter.</summary>
public sealed record Line(string Text, Area Place, double Tall, int Start, int End);

/// <summary>The letters of a page and where each one stands. Letters without a place, such as line breaks, have an empty area.</summary>
public sealed class PageText(string text, float[] boxes)
{
    const double SameRow = 0.5,
        WordGap = 1.5;

    public string Text => text;
    public int Length => text.Length;

    public Area BoxOf(int i) => new(boxes[i * 4], boxes[i * 4 + 1], boxes[i * 4 + 2], boxes[i * 4 + 3]);

    public bool HasPlace(int i) => boxes[i * 4 + 2] > boxes[i * 4];

    internal static PageText Read(nint page, PageMap map)
    {
        var handle = FPDFText_LoadPage(page);
        if (handle == 0)
            return new("", []);
        try
        {
            var count = FPDFText_CountChars(handle);
            var letters = new StringBuilder(count);
            var boxes = new List<float>(count * 4);
            for (var i = 0; i < count; i++)
            {
                var code = FPDFText_GetUnicode(handle, i);
                // NOTE: PDFium marks a hyphen at the end of a line with 2 or FFFE.
                var letter =
                    code is 2 or 0xFFFE or 0xAD ? "-"
                    : code is 0 or 0xFFFF or > 0x10FFFF or (>= 0xD800 and < 0xE000) ? " "
                    : char.ConvertFromUtf32((int)code);
                var place = letter[0] is not ('\r' or '\n') && FPDFText_GetLooseCharBox(handle, i, out var box) != 0 ? map.ToSeen(box) : default;
                foreach (var part in letter)
                {
                    letters.Append(part);
                    boxes.AddRange([(float)place.X0, (float)place.Y0, (float)place.X1, (float)place.Y1]);
                }
            }
            return new(letters.ToString(), [.. boxes]);
        }
        finally
        {
            FPDFText_ClosePage(handle);
        }
    }

    /// <summary>The page's lines, split where the text breaks, jumps to another row or crosses to another column.</summary>
    public List<Line> Lines()
    {
        var all = new List<Line>();
        var start = -1;
        Area place = default;
        var last = -1;
        void Close(int end)
        {
            if (start >= 0 && text[start..end].Trim() is { Length: > 0 } words)
                all.Add(new(words, place, BoxOf(start).Height, start, end));
            start = -1;
        }
        for (var i = 0; i < Length; i++)
        {
            if (text[i] is '\r' or '\n')
            {
                Close(i);
                continue;
            }
            if (!HasPlace(i))
                continue;
            var box = BoxOf(i);
            if (start >= 0)
            {
                var before = BoxOf(last);
                var size = Math.Max(before.Height, box.Height);
                if (Math.Abs(box.MiddleY - before.MiddleY) > size * SameRow || box.X0 - before.X1 > size * WordGap || box.X1 < before.X0 - size)
                    Close(i);
            }
            if (start < 0)
            {
                start = i;
                place = box;
            }
            else
                place = place.Union(box);
            last = i;
        }
        Close(Length);
        return all;
    }

    /// <summary>The rows that cover the letters from one position up to another.</summary>
    public List<Area> Rows(int from, int to)
    {
        var rows = new List<Area>();
        for (var i = Math.Max(0, from); i < Math.Min(to, Length); i++)
        {
            if (!HasPlace(i))
                continue;
            var box = BoxOf(i);
            if (
                rows.Count > 0
                && rows[^1] is var row
                && Math.Abs(row.MiddleY - box.MiddleY) < Math.Max(row.Height, box.Height) * SameRow
                && box.X0 - row.X1 < Math.Max(row.Height, box.Height) * WordGap
                && box.X1 > row.X0
            )
                rows[^1] = row.Union(box);
            else if (text[i] != ' ')
                rows.Add(box);
        }
        return rows;
    }

    /// <summary>The position nearest to a point: before a letter's middle, or after it. Null when the page has no letters.</summary>
    public int? Nearest(double x, double y)
    {
        int? best = null;
        var least = double.MaxValue;
        for (var i = 0; i < Length; i++)
        {
            if (!HasPlace(i))
                continue;
            var b = BoxOf(i);
            var dx = Math.Max(0, Math.Max(b.X0 - x, x - b.X1));
            var dy = Math.Max(0, Math.Max(b.Y0 - y, y - b.Y1));
            // NOTE: a row above or below counts for more than letters to the side, so a drag past the end of a line stays on that line.
            var far = dx + dy * 4;
            if (far < least)
                (least, best) = (far, x > b.MiddleX ? i + 1 : i);
        }
        return best;
    }

    public bool IsOver(double x, double y)
    {
        for (var i = 0; i < Length; i++)
            if (HasPlace(i) && BoxOf(i).Holds(x, y, 1))
                return true;
        return false;
    }

    public (int From, int To) WordAt(int at)
    {
        bool Part(int i) => i >= 0 && i < Length && (char.IsLetterOrDigit(text[i]) || text[i] is '\'' or '’' or '_');
        if (!Part(at) && Part(at - 1))
            at--;
        if (!Part(at))
            return (at, Math.Min(Length, at + 1));
        var (from, to) = (at, at);
        while (Part(from - 1))
            from--;
        while (Part(to))
            to++;
        return (from, to);
    }

    public (int From, int To) LineAt(int at) => Lines().FirstOrDefault(l => at >= l.Start && at <= l.End) is { } l ? (l.Start, l.End) : (at, at);

    /// <summary>The words inside an area, in the order of the text.</summary>
    public string Inside(Area area)
    {
        var words = new StringBuilder();
        var skipped = false;
        for (var i = 0; i < Length; i++)
        {
            if (HasPlace(i))
            {
                var b = BoxOf(i);
                if (area.Holds(b.MiddleX, b.MiddleY))
                {
                    if (skipped && words.Length > 0)
                        words.Append(' ');
                    words.Append(text[i]);
                    skipped = false;
                }
                else
                    skipped = true;
            }
            else if (words.Length > 0)
                skipped = true;
        }
        return string.Join(' ', words.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
