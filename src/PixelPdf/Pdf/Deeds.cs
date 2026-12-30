namespace PixelPdf.Pdf;

/// <summary>Works out from coordinates which words an annotation marks, and whether a pen stroke underlines, ticks, circles or crosses them out.</summary>
static class Deeds
{
    const double MinStroke = 8,
        MaxUnderlineHeight = 16,
        MinWidthToHeight = 2.5,
        ClosedLoopShare = 0.35,
        NearPoints = 7,
        MinTickBend = 0.075;
    const int WordsAfterMark = 6,
        LinesAbove = 2;

    public static Mark Name(Mark m, PageText text)
    {
        if (m.Kind is MarkKind.Highlight or MarkKind.Underline or MarkKind.StrikeOut)
            return m with { Words = string.Join(' ', m.Rows.Select(text.Inside).Where(w => w != "")) };
        if (m.Kind == MarkKind.Text)
            return m with { Words = Beside(m.Bounds, text) };
        if (m.Kind != MarkKind.Ink || m.Strokes.Length == 0)
            return m;
        var area = Area.Around(m.Strokes.SelectMany(s => s.Chunk(2)).Select(p => new Area(p[0], p[1], p[0], p[1])));
        if (area.Width >= MinStroke && area.Height < MaxUnderlineHeight && area.Width > area.Height * MinWidthToHeight)
            return With("underlined", text.Inside(new(area.X0 - 2, area.MiddleY - 14, area.X1 + 2, area.MiddleY + 2)));
        var points = m.Strokes.MaxBy(s => s.Length)!.Chunk(2).ToList();
        if (points.Count < 3 || area.Width < MinStroke || area.Height < MinStroke)
            return m;
        var (first, last) = (points[0], points[^1]);
        var chord = Math.Max(1, Math.Sqrt(Math.Pow(last[0] - first[0], 2) + Math.Pow(last[1] - first[1], 2)));
        if (chord < ClosedLoopShare * Math.Max(area.Width, area.Height))
            return With("circled", text.Inside(area));
        // NOTE: measured on the IELTS guide, the strokes of a cross bend 0.06 or less of their length and ticks 0.09 or more. A tick is aimed with its corner.
        double Bend(double[] p) => Math.Abs((last[0] - first[0]) * (p[1] - first[1]) - (last[1] - first[1]) * (p[0] - first[0])) / chord;
        var corner = points.MaxBy(Bend)!;
        return m.Strokes.Length == 1 && Bend(corner) > MinTickBend * chord
            ? With("ticked", After(corner[0], corner[1] - 3))
            : With("crossed out", After(area.X0, area.MiddleY));

        Mark With(string deed, string words) => words == "" ? m : m with { Deed = deed, Words = words };
        string After(double x, double y)
        {
            var line = text.Lines()
                .Where(l => l.Place.Holds(Math.Clamp(x, l.Place.X0 - 30, l.Place.X1), y, NearPoints) && l.Place.X1 > x - 10)
                .MinBy(l => Math.Abs(l.Place.MiddleY - y));
            if (line is null)
                return "";
            return string.Join(
                ' ',
                text.Inside(line.Place with { X0 = Math.Max(line.Place.X0, x - 12), Y0 = line.Place.Y0 - 1, Y1 = line.Place.Y1 + 1 })
                    .Split(' ')
                    .Take(WordsAfterMark)
            );
        }
    }

    /// <summary>The printed line that typed text stands next to or just under, such as the question it answers.</summary>
    public static string Beside(Area typed, PageText text)
    {
        var near = text.Lines().Where(l => l.Place.MiddleY < typed.Y1 && l.Place.Y1 > typed.Y0 - LinesAbove * l.Place.Height && l.Place.X0 < typed.X1);
        return near.MinBy(l => Math.Abs(l.Place.MiddleY - typed.MiddleY) + Math.Max(0, typed.X0 - l.Place.X1))?.Text ?? "";
    }
}
