using System.Runtime.InteropServices;
using PixelPdf.Pdf;

namespace PixelPdf.Ui;

/// <summary>Turns typed text into letter shapes, so it looks the same in every PDF reader and in every language, with no fonts to embed.</summary>
static unsafe class Lettering
{
    public static readonly (string Id, string Name, string Family)[] Fonts =
    [
        ("hand", "Handwriting", "Excalifont"),
        ("plain", "Plain", "Sans"),
        ("code", "Code", "Comic Shanns Regular"),
    ];

    public static string Family(string id) => Fonts.FirstOrDefault(f => f.Id == id) is { Family: not null } f ? f.Family : "Sans";

    const double PangoUnits = 1024;
    const int MoveTo = 0,
        LineTo = 1,
        CurveTo = 2;

    [StructLayout(LayoutKind.Sequential)]
    struct Path
    {
        public int Status;
        public Step* Steps;
        public int Count;
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    struct Step
    {
        [FieldOffset(0)]
        public int Kind;

        [FieldOffset(4)]
        public int Length;

        [FieldOffset(0)]
        public double X;

        [FieldOffset(8)]
        public double Y;
    }

    [DllImport("libcairo.so.2")]
    static extern Path* cairo_copy_path(nint context);

    [DllImport("libcairo.so.2")]
    static extern void cairo_path_destroy(Path* path);

    public static Pango.Layout Lay(Cairo.Context on, string text, string font, double size, double width = 0)
    {
        var layout = PangoCairo.Functions.CreateLayout(on);
        // NOTE: letters placed on whole dots stand unevenly in small text, and its lines would end elsewhere than while typing.
        layout.GetContext().SetRoundGlyphPositions(false);
        var look = Pango.FontDescription.New();
        look.SetFamily(Family(font));
        look.SetAbsoluteSize(size * PangoUnits);
        layout.SetFontDescription(look);
        layout.SetText(text, -1);
        if (width > 0)
        {
            layout.SetWidth((int)(width * PangoUnits));
            layout.SetWrap(Pango.WrapMode.WordChar);
        }
        return layout;
    }

    /// <summary>The shapes of a text whose top left corner is at x and y, and the area it takes. Lines longer than a width go on below.</summary>
    public static (Outline Letters, Area Place) Shape(string text, string font, double size, double x, double y, double most = 0)
    {
        using var dot = new Cairo.ImageSurface(Cairo.Format.A1, 1, 1);
        using var ruler = new Cairo.Context(dot);
        Lay(ruler, text, font, size, most).GetPixelSize(out var width, out var height);
        // NOTE: Cairo leaves out letters that lie further outside a surface than ten times their size, so this one has room for them all.
        using var surface = new Cairo.ImageSurface(Cairo.Format.A1, Math.Max(1, width), Math.Max(1, height));
        using var on = new Cairo.Context(surface);
        var layout = Lay(on, text, font, size, most);
        PangoCairo.Functions.LayoutPath(on, layout);
        var path = cairo_copy_path(on.Handle.DangerousGetHandle());
        var steps = new System.Text.StringBuilder();
        var points = new List<double>();
        for (var i = 0; i < path->Count; i += path->Steps[i].Length)
        {
            var kind = path->Steps[i].Kind;
            steps.Append(
                kind switch
                {
                    MoveTo => 'M',
                    LineTo => 'L',
                    CurveTo => 'C',
                    _ => 'Z',
                }
            );
            for (var p = 1; p < path->Steps[i].Length; p++)
            {
                points.Add(x + path->Steps[i + p].X);
                points.Add(y + path->Steps[i + p].Y);
            }
        }
        cairo_path_destroy(path);
        return (new(steps.ToString(), [.. points]), new(x - 2, y - 1, x + width + 2, y + height + 1));
    }

    public static void Trace(this Cairo.Context on, Outline o, Func<double, double, (double X, double Y)> to)
    {
        var at = 0;
        (double X, double Y) Next()
        {
            var p = to(o.Points[at], o.Points[at + 1]);
            at += 2;
            return p;
        }
        foreach (var step in o.Steps)
            switch (step)
            {
                case 'M':
                {
                    var p = Next();
                    on.MoveTo(p.X, p.Y);
                    break;
                }
                case 'L':
                {
                    var p = Next();
                    on.LineTo(p.X, p.Y);
                    break;
                }
                case 'C':
                {
                    var (a, b, c) = (Next(), Next(), Next());
                    on.CurveTo(a.X, a.Y, b.X, b.Y, c.X, c.Y);
                    break;
                }
                default:
                    on.ClosePath();
                    break;
            }
    }

    public static void Colour(this Cairo.Context on, uint colour, double alpha = 1) =>
        on.SetSourceRgba((colour >> 16 & 255) / 255.0, (colour >> 8 & 255) / 255.0, (colour & 255) / 255.0, alpha);

    public static uint Hex(string colour) => Convert.ToUInt32(colour[1..], 16);
}
