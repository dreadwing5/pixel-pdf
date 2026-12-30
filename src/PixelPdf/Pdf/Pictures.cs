using static PixelPdf.Pdf.Native;

namespace PixelPdf.Pdf;

/// <summary>Tells a page with real text from one that is only a picture of text.</summary>
static class Pictures
{
    const int PictureObject = 3,
        FormObject = 5,
        FewLetters = 40,
        PlentyOfLetters = 500;
    const double MostlyPicture = 0.5,
        MinReadable = 0.85;

    /// <summary>
    /// Whether the words have to be read from the picture of the page. A stamp from a website does not make a scan readable,
    /// and neither does text in a font without letters.
    /// </summary>
    public static bool HoldTheText(string text, bool empty, double pictureShare)
    {
        if (empty)
            return false;
        var letters = text.Count(c => !char.IsWhiteSpace(c));
        return letters < FewLetters
            || letters < PlentyOfLetters && pictureShare > MostlyPicture
            || text.Count(c => char.IsLetterOrDigit(c) || c is > ' ' and < '\u007f' or >= '\u2010' and <= '\u2044') < letters * MinReadable;
    }

    public static bool HoldTheText(nint page, string text, Area seen, PageMap map)
    {
        var share = 0.0;
        var count = FPDFPage_CountObjects(page);
        for (var i = 0; i < count; i++)
        {
            var item = FPDFPage_GetObject(page, i);
            if (HasPicture(item) && FPDFPageObj_GetBounds(item, out var left, out var bottom, out var right, out var top) != 0)
                share = Math.Max(
                    share,
                    Overlap(
                        map.ToSeen(
                            new RectF
                            {
                                Left = left,
                                Top = top,
                                Right = right,
                                Bottom = bottom,
                            }
                        ),
                        seen
                    )
                );
        }
        return HoldTheText(text, count == 0, share);
    }

    static bool HasPicture(nint item) =>
        FPDFPageObj_GetType(item) switch
        {
            PictureObject => true,
            FormObject => Enumerable.Range(0, FPDFFormObj_CountObjects(item)).Any(i => HasPicture(FPDFFormObj_GetObject(item, (uint)i))),
            _ => false,
        };

    static double Overlap(Area a, Area page) =>
        Math.Max(0, Math.Min(a.X1, page.X1) - Math.Max(a.X0, page.X0))
        * Math.Max(0, Math.Min(a.Y1, page.Y1) - Math.Max(a.Y0, page.Y0))
        / (page.Width * page.Height);
}
