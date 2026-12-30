using System.Globalization;
using System.Text;

namespace PixelPdf.Ask;

/// <summary>A place where the words stand: a page and the letters from From up to To.</summary>
public readonly record struct Hit(int Page, int From, int To);

/// <summary>Finds words as typed, whatever their capitals, accents or line breaks.</summary>
public static class Finder
{
    /// <summary>The text in plain small letters with single spaces, and for each letter its place in the original.</summary>
    static (string Plain, List<int> At) Fold(string text)
    {
        var plain = new StringBuilder(text.Length);
        var at = new List<int>(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            // NOTE: a word split over two lines counts as one word.
            if (c == '-' && i + 1 < text.Length && text[i + 1] is '\r' or '\n' && i > 0 && char.IsLetter(text[i - 1]))
            {
                var next = i + 1;
                while (next < text.Length && char.IsWhiteSpace(text[next]))
                    next++;
                if (next < text.Length && char.IsLower(text[next]))
                {
                    i = next - 1;
                    continue;
                }
            }
            if (char.IsWhiteSpace(c))
            {
                if (plain.Length > 0 && plain[^1] != ' ')
                {
                    plain.Append(' ');
                    at.Add(i);
                }
                continue;
            }
            foreach (var p in Simple(c))
            {
                plain.Append(p);
                at.Add(i);
            }
        }
        return (plain.ToString(), at);
    }

    static string Simple(char c) =>
        c switch
        {
            < '\u0080' => char.ToLowerInvariant(c).ToString(),
            '‘' or '’' => "'",
            '“' or '”' => "\"",
            '–' or '—' or '‐' or '‑' => "-",
            'ﬁ' => "fi",
            'ﬂ' => "fl",
            'ﬀ' => "ff",
            'ﬃ' => "ffi",
            'ﬄ' => "ffl",
            '…' => "...",
            _ when char.IsSurrogate(c) => c.ToString(),
            _ => string.Concat(c.ToString().Normalize(NormalizationForm.FormD).Where(x => char.GetUnicodeCategory(x) != UnicodeCategory.NonSpacingMark))
                .ToLowerInvariant(),
        };

    public static List<Hit> On(int page, string text, string words)
    {
        var wanted = Fold(words).Plain.Trim();
        var hits = new List<Hit>();
        if (wanted == "")
            return hits;
        var (plain, at) = Fold(text);
        for (var i = plain.IndexOf(wanted, StringComparison.Ordinal); i >= 0; i = plain.IndexOf(wanted, i + wanted.Length, StringComparison.Ordinal))
            hits.Add(new(page, at[i], at[i + wanted.Length - 1] + 1));
        return hits;
    }

    /// <summary>The words around a hit, on one line.</summary>
    public static (string Before, string Words, string After) Around(string text, Hit h, int letters = 45)
    {
        static string Flat(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var from = Math.Max(0, h.From - letters);
        var to = Math.Min(text.Length, h.To + letters);
        while (from > 0 && from < h.From && !char.IsWhiteSpace(text[from - 1]))
            from++;
        while (to < text.Length && to > h.To && !char.IsWhiteSpace(text[to]))
            to--;
        var (before, after) = (text[from..h.From], text[h.To..to]);
        return (
            Flat(before) + (before.Length > 0 && char.IsWhiteSpace(before[^1]) ? " " : ""),
            Flat(text[h.From..h.To]),
            (after.Length > 0 && char.IsWhiteSpace(after[0]) ? " " : "") + Flat(after)
        );
    }
}
