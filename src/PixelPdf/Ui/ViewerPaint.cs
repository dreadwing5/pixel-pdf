using PixelPdf.Ask;
using PixelPdf.Pdf;

namespace PixelPdf.Ui;

/// <summary>This part draws what lies over the pages: selected words, search hits, comment numbers and whatever the hand is doing.</summary>
public sealed partial class Viewer
{
    const uint HitColour = 0xf2b03d,
        HereColour = 0xb4532f,
        WordColour = 0x5b8dff;
    const double BadgeHeight = 20,
        EraserReach = 7;

    List<Hit> hits = [];
    int hitNow = -1;

    /// <summary>Colours the places that were found, one of them more strongly. With go, that one is brought into view.</summary>
    public void ShowHits(List<Hit> found, int now, bool go)
    {
        (hits, hitNow) = (found, now);
        glass.QueueDraw();
        if (go && now >= 0)
            Parts.Go(() => RevealHit(found[now]), Tell);
    }

    async Task RevealHit(Hit hit)
    {
        var info = await doc!.Look(hit.Page, Rank.Now);
        if (info.Text.Rows(hit.From, hit.To) is { Count: > 0 } rows)
            Reveal(hit.Page, Area.Around(rows));
        else
            GoTo(hit.Page, remember: false);
        glass.QueueDraw();
    }

    (double X, double Y) ToView(int page, double x, double y)
    {
        var (cx, cy) = ToCanvas(page, x, y);
        return (cx - Left, cy - Top);
    }

    Area ToView(int page, Area a)
    {
        var (x0, y0) = ToView(page, a.X0, a.Y0);
        var (x1, y1) = ToView(page, a.X1, a.Y1);
        return Area.Of(x0, y0, x1, y1);
    }

    static void Box(Cairo.Context on, Area a) => on.Rectangle(a.X0, a.Y0, a.Width, a.Height);

    void Paint(Cairo.Context on)
    {
        if (doc is null)
            return;
        foreach (var n in OnScreen())
        {
            if (doc.Known(n) is not { } info)
                continue;
            PaintWords(on, n, info.Text);
            if (ShowMarks)
                PaintBadges(on, n);
        }
        foreach (var (_, after, _) in waiting)
            if (after is not null && after.Id != HeldOn(after.Page))
                PaintMark(on, after, 1);
        if (carried is not null)
            PaintMark(on, carried, 1);
        if ((carried ?? chosen) is { } mark && ShowMarks)
            PaintChosen(on, mark);
        PaintHand(on);
    }

    void PaintWords(Cairo.Context on, int n, PageText text)
    {
        for (var i = FirstHitOn(n); i < hits.Count && hits[i].Page == n; i++)
            Fill(on, n, text.Rows(hits[i].From, hits[i].To), i == hitNow ? HereColour : HitColour, i == hitNow ? 0.45 : 0.35);
        if (SelectedOn(n) is var (from, to))
            Fill(on, n, text.Rows(from, to), WordColour, 0.32);
    }

    int FirstHitOn(int n)
    {
        var (low, high) = (0, hits.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (hits[middle].Page < n)
                low = middle + 1;
            else
                high = middle;
        }
        return low;
    }

    void Fill(Cairo.Context on, int n, List<Area> rows, uint colour, double alpha)
    {
        foreach (var r in rows)
            Box(on, ToView(n, r));
        on.Colour(colour, alpha);
        on.Fill();
    }

    /// <summary>The numbers of commented places, at the top right of each.</summary>
    void PaintBadges(Cairo.Context on, int n)
    {
        foreach (var m in doc!.Marks[n] ?? [])
        {
            if (m.Number == 0)
                continue;
            var badge = Badge(m);
            on.Colour(HereColour);
            Box(on, badge);
            on.Fill();
            var layout = Lettering.Lay(on, $"{m.Number}", "plain", 12);
            layout.GetPixelSize(out var w, out var h);
            on.Colour(0xfffefa);
            on.MoveTo(badge.MiddleX - w / 2.0, badge.MiddleY - h / 2.0);
            PangoCairo.Functions.ShowLayout(on, layout);
        }
    }

    Area Badge(Mark m)
    {
        var place = ToView(m.Page, m.Rows.Length > 0 ? m.Rows[0] : m.Bounds);
        var wide = BadgeHeight + 7 * ($"{m.Number}".Length - 1);
        return new(place.X1 - wide / 2, place.Y0 - BadgeHeight / 2, place.X1 + wide / 2, place.Y0 + BadgeHeight / 2);
    }

    void PaintMark(Cairo.Context on, Mark m, double alpha)
    {
        (double, double) To(double x, double y) => ToView(m.Page, x, y);
        on.Colour(m.Colour, m.Opacity * alpha);
        switch (m.Kind)
        {
            case MarkKind.Ink:
                on.LineWidth = m.Width * Zoom;
                on.LineCap = Cairo.LineCap.Round;
                on.LineJoin = Cairo.LineJoin.Round;
                foreach (var s in m.Strokes)
                    on.Trace(Curves.Smooth(s), To);
                on.Stroke();
                break;
            case MarkKind.Text when m.Letters is { } letters:
                on.Trace(letters, To);
                on.Fill();
                break;
            case MarkKind.Highlight:
                on.Colour(m.Colour, 0.4 * alpha);
                foreach (var r in m.Rows)
                    Box(on, ToView(m.Page, r));
                on.Fill();
                break;
            case MarkKind.Underline or MarkKind.StrikeOut:
                on.LineWidth = Math.Max(1, Zoom);
                foreach (var r in m.Rows)
                {
                    var y = m.Kind == MarkKind.Underline ? r.Y1 - 1 : r.MiddleY;
                    var (a, b) = (To(r.X0, y), To(r.X1, y));
                    on.MoveTo(a.Item1, a.Item2);
                    on.LineTo(b.Item1, b.Item2);
                }
                on.Stroke();
                break;
            default:
                on.LineWidth = Math.Max(1, m.Width * Zoom);
                Box(on, ToView(m.Page, m.Bounds));
                on.Stroke();
                break;
        }
    }

    void PaintChosen(Cairo.Context on, Mark mark)
    {
        on.Colour(HereColour);
        on.LineWidth = 1.5;
        on.SetDash([4, 3], 0);
        Box(on, ToView(mark.Page, mark.Bounds.Grow(3 / Zoom)));
        on.Stroke();
        on.SetDash([], 0);
    }

    void PaintHand(Cairo.Context on)
    {
        if (stroke is { Points.Count: > 0 } drawn)
            PaintMark(on, Inked(drawn.Page, [.. drawn.Points]), 1);
        if (box is { } marked)
        {
            var place = ToView(marked.Page, marked.Part);
            on.Colour(HereColour, 0.13);
            Box(on, place);
            on.FillPreserve();
            on.Colour(HereColour);
            on.LineWidth = 2;
            on.Stroke();
        }
        if (Tool == Tool.Erase && pointer is var (x, y))
        {
            on.Arc(x, y, EraserReach, 0, 2 * Math.PI);
            on.Colour(0xffffff, 0.8);
            on.FillPreserve();
            on.Colour(0x242329);
            on.LineWidth = 1.5;
            on.Stroke();
        }
    }
}
