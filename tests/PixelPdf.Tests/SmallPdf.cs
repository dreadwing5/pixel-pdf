using System.Text;

namespace PixelPdf.Tests;

/// <summary>Writes tiny PDFs to test with: one line of text on each page.</summary>
static class SmallPdf
{
    public static string Write(params (string Text, int Turn)[] pages)
    {
        var body = new StringBuilder("%PDF-1.7\n");
        var starts = new List<int>();
        void Add(string item)
        {
            starts.Add(body.Length);
            body.Append($"{starts.Count} 0 obj\n{item}\nendobj\n");
        }
        Add("<< /Type /Catalog /Pages 2 0 R >>");
        Add($"<< /Type /Pages /Count {pages.Length} /Kids [{string.Join(' ', pages.Select((_, i) => $"{4 + 2 * i} 0 R"))}] >>");
        Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        foreach (var (text, turn) in pages)
        {
            var words = $"BT /F1 20 Tf 72 700 Td ({text}) Tj ET";
            Add(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 600 800] /Rotate {turn} /Resources << /Font << /F1 3 0 R >> >> /Contents {starts.Count + 2} 0 R >>"
            );
            Add($"<< /Length {words.Length} >>\nstream\n{words}\nendstream");
        }
        var table = body.Length;
        body.Append($"xref\n0 {starts.Count + 1}\n0000000000 65535 f \n");
        foreach (var start in starts)
            body.Append($"{start:0000000000} 00000 n \n");
        body.Append($"trailer\n<< /Size {starts.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        var path = Path.Combine(Path.GetTempPath(), $"pixel-pdf-test-{Guid.NewGuid():N}.pdf");
        File.WriteAllText(path, body.ToString(), Encoding.Latin1);
        return path;
    }
}
