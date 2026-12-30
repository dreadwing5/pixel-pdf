using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.ML.OnnxRuntime;
using PixelPdf.Pdf;
using RapidOcrNet;
using SkiaSharp;

namespace PixelPdf.Scans;

/// <summary>Reads the words in the picture of a page, on this PC. One of these reads one page at a time.</summary>
sealed partial class Recogniser : IDisposable
{
    /// <summary>The size in pixels at which lines are looked for. They are read from the full picture.</summary>
    const int SearchSide = 1024;
    const double MinSure = 0.5;

    [GeneratedRegex(@"^(\d{0,2})_+")]
    private static partial Regex GapAfterNumber();

    readonly RapidOcr reader = new();

    public Recogniser(int threads)
    {
        static string Model(string file) => Path.Combine(AppContext.BaseDirectory, "models", "v5", file);
        // NOTE: with these off it needs half the memory for a tenth more time, and leaves the processor alone between pages.
        using var options = new SessionOptions
        {
            IntraOpNumThreads = threads,
            EnableCpuMemArena = false,
            EnableMemoryPattern = false,
        };
        options.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
        reader.InitModels(
            Model("ch_PP-OCRv5_mobile_det.onnx"),
            Model("ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx"),
            Model("latin_PP-OCRv5_rec_mobile_infer.onnx"),
            Model("ppocrv5_latin_dict.txt"),
            options
        );
    }

    /// <summary>The pieces of text in a BGRA picture that has scale pixels to the point.</summary>
    public List<Piece> Read(byte[] pixels, int width, int height, double scale)
    {
        using var picture = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        Marshal.Copy(pixels, 0, picture.GetPixels(), pixels.Length);
        var found = reader.Detect(picture, RapidOcrOptions.Default with { ImgResize = SearchSide, DoAngle = false, ReturnWordBox = true });
        Area Place(IEnumerable<SKPointI> corners) => Area.Around(corners.Select(p => new Area(p.X / scale, p.Y / scale, p.X / scale, p.Y / scale)));
        return
        [
            .. found
                .TextBlocks.Select(b =>
                    (b.WordResults ?? [])
                        .Where(w => w.Score >= MinSure)
                        .Select(w => new Word(Clean(w.Text), Place(w.BoxPoints)))
                        .Where(w => w.Text != "" && w.Place is { Width: > 0, Height: > 0 })
                        .ToList()
                )
                .Where(words => words.Count > 0)
                .Select(words => new Piece(words)),
        ];
    }

    /// <summary>The wide gap after the number of an exercise is taken for a line to write on, as in "2_".</summary>
    static string Clean(string word) => GapAfterNumber().Replace(word.Trim(), "$1 ").Trim();

    public void Dispose() => reader.Dispose();
}
