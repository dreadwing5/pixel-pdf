using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static PixelPdf.Pdf.Native;

namespace PixelPdf.Pdf;

public enum MarkKind
{
    Ink,
    Highlight,
    Underline,
    StrikeOut,
    Text,
    Box,
    Other,
}

/// <summary>Letter shapes as lines and curves: M, L, C and Z, with their points one after the other.</summary>
public sealed record Outline(string Steps, double[] Points);

/// <summary>
/// One annotation. Places are in points as the page is seen. Number is set when it carries the reader's comment; Words is the printed text it marks.
/// </summary>
public sealed record Mark(string Id, int Page, MarkKind Kind, uint Colour, Area Bounds)
{
    public double Width { get; init; } = 2;
    public double Opacity { get; init; } = 1;

    /// <summary>For ink: x and y after each other, one array for each stroke.</summary>
    public double[][] Strokes { get; init; } = [];
    public Area[] Rows { get; init; } = [];
    public string Text { get; init; } = "";
    public string Font { get; init; } = "";
    public double Size { get; init; } = 12;
    public Outline? Letters { get; init; }
    public int Number { get; init; }
    public string Words { get; init; } = "";

    /// <summary>What a pen stroke does to the text under it, such as "ticked". Worked out, not stored.</summary>
    public string Deed { get; init; } = "";

    public static string NewId() => Guid.NewGuid().ToString("N");

    public Mark Moved(double dx, double dy) =>
        this with
        {
            Bounds = Bounds.Move(dx, dy),
            Rows = [.. Rows.Select(r => r.Move(dx, dy))],
            Strokes = [.. Strokes.Select(s => s.Select((v, i) => v + (i % 2 == 0 ? dx : dy)).ToArray())],
            Letters = Letters is { } l ? l with { Points = [.. l.Points.Select((v, i) => v + (i % 2 == 0 ? dx : dy))] } : null,
        };

    public bool Touches(double x, double y, double reach)
    {
        if (!Bounds.Holds(x, y, reach + Width))
            return false;
        if (Kind != MarkKind.Ink || Strokes.Length == 0)
            return Rows.Length == 0 || Rows.Any(r => r.Holds(x, y, reach));
        var near = reach + Width / 2;
        foreach (var s in Strokes)
        {
            if (s.Length == 2 && Curves.Distance(s[0], s[1], s[0], s[1], x, y) <= near)
                return true;
            for (var i = 0; i + 3 < s.Length; i += 2)
                if (Curves.Distance(s[i], s[i + 1], s[i + 2], s[i + 3], x, y) <= near)
                    return true;
        }
        return false;
    }
}

public static class Curves
{
    public static double Distance(double ax, double ay, double bx, double by, double x, double y)
    {
        var (dx, dy) = (bx - ax, by - ay);
        var length = dx * dx + dy * dy;
        var t = length == 0 ? 0 : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / length, 0, 1);
        return Math.Sqrt(Math.Pow(ax + t * dx - x, 2) + Math.Pow(ay + t * dy - y, 2));
    }

    /// <summary>A smooth line through the middles of a pen's points, so a stroke has no corners.</summary>
    public static Outline Smooth(double[] p)
    {
        if (p.Length < 6)
            return new("M" + new string('L', Math.Max(1, p.Length / 2 - 1)), p.Length == 2 ? [p[0], p[1], p[0], p[1]] : p);
        var steps = new StringBuilder("ML");
        var points = new List<double> { p[0], p[1], (p[0] + p[2]) / 2, (p[1] + p[3]) / 2 };
        for (var i = 2; i + 3 < p.Length; i += 2)
        {
            var (x0, y0, cx, cy) = (points[^2], points[^1], p[i], p[i + 1]);
            var (x, y) = ((cx + p[i + 2]) / 2, (cy + p[i + 3]) / 2);
            steps.Append('C');
            points.AddRange([x0 + 2 * (cx - x0) / 3, y0 + 2 * (cy - y0) / 3, x + 2 * (cx - x) / 3, y + 2 * (cy - y) / 3, x, y]);
        }
        steps.Append('L');
        points.AddRange([p[^2], p[^1]]);
        return new(steps.ToString(), [.. points]);
    }
}

/// <summary>Reads and writes annotations as ordinary PDF ones, so any reader shows them.</summary>
static partial class MarkFile
{
    const int Text = 1,
        FreeText = 3,
        Square = 5,
        Highlight = 9,
        Underline = 10,
        Squiggly = 11,
        StrikeOut = 12,
        Ink = 15;
    const int Link = 2,
        Widget = 20,
        Popup = 16;
    const int Hidden = 2,
        Print = 4,
        ColourOf = 0;
    const string NumberKey = "PixelNumber",
        FontKey = "PixelFont",
        SizeKey = "PixelSize";

    [GeneratedRegex(@"(?<![\d.])([\d.]+)\s+w\b")]
    private static partial Regex PenWidth();

    [GeneratedRegex(@"([\d.]+)\s+Tf")]
    private static partial Regex LetterSize();

    [GeneratedRegex(@"([\d.]+)\s+([\d.]+)\s+([\d.]+)\s+rg")]
    private static partial Regex Rgb();

    [GeneratedRegex(@"([\d.]+)\s+g\b")]
    private static partial Regex Grey();

    static double Number(string s) => double.TryParse(s, CultureInfo.InvariantCulture, out var v) ? v : 0;

    public static bool IsHidden(nint annot) => (FPDFAnnot_GetFlags(annot) & Hidden) != 0;

    public static void Hide(nint annot, bool hidden) =>
        FPDFAnnot_SetFlags(annot, hidden ? FPDFAnnot_GetFlags(annot) | Hidden : FPDFAnnot_GetFlags(annot) & ~Hidden);

    public static unsafe Mark? Read(nint annot, int page, PageMap map)
    {
        var type = FPDFAnnot_GetSubtype(annot);
        if (type is Link or Widget or Popup or 0 || IsHidden(annot))
            return null;
        var kind = type switch
        {
            Ink => MarkKind.Ink,
            Highlight => MarkKind.Highlight,
            Underline or Squiggly => MarkKind.Underline,
            StrikeOut => MarkKind.StrikeOut,
            FreeText => MarkKind.Text,
            Square => MarkKind.Box,
            _ => MarkKind.Other,
        };
        FPDFAnnot_GetRect(annot, out var rect);
        var id = Annotated(annot, "NM");
        if (id == "")
        {
            id = Mark.NewId();
            FPDFAnnot_SetStringValue(annot, "NM", id);
        }
        uint colour = 0x1e1e1e;
        double opacity = 1;
        // NOTE: PDFium gives no colour for annotations that already have an appearance, so the drawing itself is read then.
        var look = Native.Text((b, n) => FPDFAnnot_GetAP(annot, 0, b, n));
        if (FPDFAnnot_GetColor(annot, ColourOf, out var r, out var g, out var bl, out var a) != 0)
        {
            colour = r << 16 | g << 8 | bl;
            opacity = a / 255.0;
        }
        else if (Strokes(look) is { } drawn)
            colour = drawn;
        var size = Number(Annotated(annot, SizeKey));
        if (kind == MarkKind.Text)
        {
            var style = Annotated(annot, "DA");
            if (size == 0)
                size = LetterSize().Match(style) is { Success: true } m ? Number(m.Groups[1].Value) : 12;
            if (Rgb().Match(style) is { Success: true } c)
                colour = Colour(c);
            else if (Grey().Match(style) is { Success: true } w)
            {
                var level = (uint)Math.Round(Number(w.Groups[1].Value) * 255);
                colour = level << 16 | level << 8 | level;
            }
        }
        var width =
            FPDFAnnot_GetBorder(annot, out _, out _, out var border) != 0 && border > 0 ? border
            : PenWidth().Match(look) is { Success: true } p ? Number(p.Groups[1].Value)
            : 1;
        var rows = new List<Area>();
        for (nuint i = 0; i < FPDFAnnot_CountAttachmentPoints(annot); i++)
            if (FPDFAnnot_GetAttachmentPoints(annot, i, out var q) != 0)
            {
                var corners = new[] { map.ToSeen(q.X1, q.Y1), map.ToSeen(q.X2, q.Y2), map.ToSeen(q.X3, q.Y3), map.ToSeen(q.X4, q.Y4) };
                rows.Add(new(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y)));
            }
        var strokes = new List<double[]>();
        for (uint i = 0; kind == MarkKind.Ink && i < FPDFAnnot_GetInkListCount(annot); i++)
        {
            var points = new PointF[FPDFAnnot_GetInkListPath(annot, i, null, 0)];
            if (points.Length == 0)
                continue;
            fixed (PointF* at = points)
                FPDFAnnot_GetInkListPath(annot, i, at, (uint)points.Length);
            strokes.Add([
                .. points.SelectMany(q =>
                {
                    var (x, y) = map.ToSeen(q.X, q.Y);
                    return new[] { x, y };
                }),
            ]);
        }
        return new(id, page, kind, colour, map.ToSeen(rect))
        {
            Width = kind is MarkKind.Ink or MarkKind.Box ? width : 0,
            Opacity = opacity,
            Rows = [.. rows],
            Strokes = [.. strokes],
            Text = Annotated(annot, "Contents").ReplaceLineEndings("\n"),
            Font = Annotated(annot, FontKey),
            Size = size == 0 ? 12 : size,
            Number = (int)Number(Annotated(annot, NumberKey)),
        };
    }

    [GeneratedRegex(@"([\d.]+)\s+([\d.]+)\s+([\d.]+)\s+RG")]
    private static partial Regex StrokeRgb();

    static uint? Strokes(string look) =>
        StrokeRgb().Match(look) is { Success: true } m ? Colour(m)
        : Rgb().Match(look) is { Success: true } f ? Colour(f)
        : null;

    static uint Colour(Match m) =>
        Enumerable.Range(1, 3).Aggregate(0u, (all, i) => all << 8 | (uint)Math.Round(Math.Clamp(Number(m.Groups[i].Value), 0, 1) * 255));

    public static unsafe void Add(nint page, Mark m, PageMap map)
    {
        var annot = FPDFPage_CreateAnnot(
            page,
            m.Kind switch
            {
                MarkKind.Ink => Ink,
                MarkKind.Highlight => Highlight,
                MarkKind.Underline => Underline,
                MarkKind.StrikeOut => StrikeOut,
                MarkKind.Text => FreeText,
                MarkKind.Box => Square,
                _ => Text,
            }
        );
        if (annot == 0)
            throw new InvalidOperationException("The annotation could not be added.");
        try
        {
            FPDFAnnot_SetFlags(annot, Print);
            FPDFAnnot_SetRect(annot, map.ToPdf(m.Bounds));
            // NOTE: a free text's /C would be its background, so its colour stands only in /DA and in the drawing.
            if (m.Kind != MarkKind.Text)
                FPDFAnnot_SetColor(annot, ColourOf, m.Colour >> 16 & 255, m.Colour >> 8 & 255, m.Colour & 255, (uint)Math.Round(m.Opacity * 255));
            FPDFAnnot_SetStringValue(annot, "NM", m.Id);
            FPDFAnnot_SetStringValue(annot, "M", DateTime.UtcNow.ToString("'D:'yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture));
            if (m.Text != "")
                FPDFAnnot_SetStringValue(annot, "Contents", m.Text);
            if (m.Number > 0)
                FPDFAnnot_SetStringValue(annot, NumberKey, $"{m.Number}");
            foreach (var r in m.Rows)
            {
                (float X, float Y) At(double x, double y)
                {
                    var p = map.ToPdf(x, y);
                    return ((float)p.X, (float)p.Y);
                }
                var (a, b, c, d) = (At(r.X0, r.Y0), At(r.X1, r.Y0), At(r.X0, r.Y1), At(r.X1, r.Y1));
                FPDFAnnot_AppendAttachmentPoints(
                    annot,
                    new Quad
                    {
                        X1 = a.X,
                        Y1 = a.Y,
                        X2 = b.X,
                        Y2 = b.Y,
                        X3 = c.X,
                        Y3 = c.Y,
                        X4 = d.X,
                        Y4 = d.Y,
                    }
                );
            }
            foreach (var s in m.Strokes)
            {
                var points = s.Chunk(2).Select(p => map.ToPdf(p[0], p[1])).Select(p => new PointF { X = (float)p.X, Y = (float)p.Y }).ToArray();
                fixed (PointF* at = points)
                    FPDFAnnot_AddInkStroke(annot, at, (nuint)points.Length);
            }
            if (m.Width > 0 && m.Kind is MarkKind.Ink or MarkKind.Box)
                FPDFAnnot_SetBorder(annot, 0, 0, (float)m.Width);
            var look = new StringBuilder();
            if (m.Kind == MarkKind.Ink)
            {
                look.Append(CultureInfo.InvariantCulture, $"{Paint(m.Colour)} RG {m.Width:0.##} w 1 J 1 j ");
                foreach (var s in m.Strokes)
                    Draw(look, Curves.Smooth(s), map);
                look.Append('S');
            }
            if (m is { Kind: MarkKind.Text, Letters: { } letters })
            {
                FPDFAnnot_SetStringValue(annot, FontKey, m.Font);
                FPDFAnnot_SetStringValue(annot, SizeKey, m.Size.ToString(CultureInfo.InvariantCulture));
                FPDFAnnot_SetStringValue(annot, "DA", string.Create(CultureInfo.InvariantCulture, $"/Helv {m.Size:0.##} Tf {Paint(m.Colour)} rg"));
                look.Append(Paint(m.Colour)).Append(" rg ");
                Draw(look, letters, map);
                look.Append('f');
            }
            if (look.Length > 0)
                FPDFAnnot_SetAP(annot, 0, (m.Opacity < 1 ? "/GS gs " : "") + look);
        }
        finally
        {
            FPDFPage_CloseAnnot(annot);
        }
    }

    static string Paint(uint c) =>
        string.Create(CultureInfo.InvariantCulture, $"{(c >> 16 & 255) / 255.0:0.###} {(c >> 8 & 255) / 255.0:0.###} {(c & 255) / 255.0:0.###}");

    static void Draw(StringBuilder look, Outline o, PageMap map)
    {
        var at = 0;
        foreach (var step in o.Steps)
        {
            for (
                var n = step switch
                {
                    'C' => 3,
                    'Z' => 0,
                    _ => 1,
                };
                n > 0;
                n--, at += 2
            )
            {
                var (x, y) = map.ToPdf(o.Points[at], o.Points[at + 1]);
                look.Append(CultureInfo.InvariantCulture, $"{x:0.##} {y:0.##} ");
            }
            look.Append(
                step switch
                {
                    'M' => "m ",
                    'L' => "l ",
                    'C' => "c ",
                    _ => "h ",
                }
            );
        }
    }
}
