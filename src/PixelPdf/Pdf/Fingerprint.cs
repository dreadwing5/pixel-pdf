using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PixelPdf.Pdf;

/// <summary>Names a book by its page sizes and first words, which annotations do not change.</summary>
static class Fingerprint
{
    public const int Pages = 4;

    public static string Of(int count, (double W, double H)[] sizes, string[] words)
    {
        var all = new StringBuilder($"{count}\n");
        foreach (var (w, h) in sizes)
            all.Append(CultureInfo.InvariantCulture, $"{w:0}x{h:0} ");
        foreach (var t in words)
            all.Append('\n').Append(t);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(all.ToString())))[..24].ToLowerInvariant();
    }
}
