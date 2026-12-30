namespace PixelPdf.Pdf;

/// <summary>An area in points from the top left of a page as it is seen.</summary>
public readonly record struct Area(double X0, double Y0, double X1, double Y1)
{
    public double Width => X1 - X0;
    public double Height => Y1 - Y0;
    public double MiddleX => (X0 + X1) / 2;
    public double MiddleY => (Y0 + Y1) / 2;

    public bool Holds(double x, double y, double slack = 0) => x >= X0 - slack && x <= X1 + slack && y >= Y0 - slack && y <= Y1 + slack;

    public Area Union(Area o) => new(Math.Min(X0, o.X0), Math.Min(Y0, o.Y0), Math.Max(X1, o.X1), Math.Max(Y1, o.Y1));

    public Area Grow(double by) => new(X0 - by, Y0 - by, X1 + by, Y1 + by);

    public Area Move(double dx, double dy) => new(X0 + dx, Y0 + dy, X1 + dx, Y1 + dy);

    public static Area Of(double ax, double ay, double bx, double by) => new(Math.Min(ax, bx), Math.Min(ay, by), Math.Max(ax, bx), Math.Max(ay, by));

    public static Area Around(IEnumerable<Area> all) => all.Aggregate((a, b) => a.Union(b));
}

/// <summary>Turns PDF coordinates (from the bottom left of an unturned page) into what is seen, and back.</summary>
readonly record struct PageMap(double Left, double Bottom, double Right, double Top, int Turn)
{
    public (double X, double Y) ToSeen(double x, double y) =>
        Turn switch
        {
            1 => (y - Bottom, x - Left),
            2 => (Right - x, y - Bottom),
            3 => (Top - y, Right - x),
            _ => (x - Left, Top - y),
        };

    public (double X, double Y) ToPdf(double x, double y) =>
        Turn switch
        {
            1 => (Left + y, Bottom + x),
            2 => (Right - x, Bottom + y),
            3 => (Right - y, Top - x),
            _ => (Left + x, Top - y),
        };

    public Area ToSeen(Native.RectF r)
    {
        var (a, b) = ToSeen(r.Left, r.Top);
        var (c, d) = ToSeen(r.Right, r.Bottom);
        return Area.Of(a, b, c, d);
    }

    public Native.RectF ToPdf(Area a)
    {
        var (x0, y0) = ToPdf(a.X0, a.Y0);
        var (x1, y1) = ToPdf(a.X1, a.Y1);
        return new()
        {
            Left = (float)Math.Min(x0, x1),
            Right = (float)Math.Max(x0, x1),
            Bottom = (float)Math.Min(y0, y1),
            Top = (float)Math.Max(y0, y1),
        };
    }
}
