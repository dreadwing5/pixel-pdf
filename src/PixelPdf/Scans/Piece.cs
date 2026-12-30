using System.Text;
using PixelPdf.Pdf;

namespace PixelPdf.Scans;

public sealed record Word(string Text, Area Place);

/// <summary>Words that stand together in one row of a scanned page.</summary>
public sealed record Piece(List<Word> Words)
{
    const double Margin = 0.1;

    public Area Place { get; } = Area.Around(Words.Select(w => w.Place));

    /// <summary>The words of a page as text in reading order, with a place for every letter.</summary>
    public static PageText Together(List<Piece> pieces)
    {
        var letters = new StringBuilder();
        var boxes = new List<float>();
        void Add(char letter, Area at)
        {
            letters.Append(letter);
            boxes.AddRange([(float)at.X0, (float)at.Y0, (float)at.X1, (float)at.Y1]);
        }
        foreach (var row in Layout.Blocks(pieces, p => p.Place).SelectMany(block => Layout.Rows(block, p => p.Place)))
        {
            Word? last = null;
            foreach (var (piece, word) in row.SelectMany(p => p.Words.Select(w => (p, w))))
            {
                if (last is not null)
                {
                    var gap = word.Place.X0 - last.Place.X1;
                    var near = word != piece.Words[0] || gap < word.Place.Height;
                    Add(near ? ' ' : '\n', near && gap > 0 ? Letter(last.Place, last.Place.X1, word.Place.X0) : default);
                }
                var wide = word.Place.Width / word.Text.Length;
                for (var i = 0; i < word.Text.Length; i++)
                    Add(word.Text[i], Letter(word.Place, word.Place.X0 + i * wide, word.Place.X0 + (i + 1) * wide));
                last = word;
            }
            Add('\n', default);
        }
        return new(letters.ToString(), [.. boxes]);

        // NOTE: the recogniser leaves a margin around words, with which the rows would overlap when they are selected.
        static Area Letter(Area word, double from, double to) => new(from, word.Y0 + word.Height * Margin, to, word.Y1 - word.Height * Margin);
    }

    /// <summary>One word on each line after its place in points, and an empty line after each piece.</summary>
    public static string Write(List<Piece> pieces) =>
        string.Concat(
            pieces.Select(p => string.Concat(p.Words.Select(w => $"{w.Place.X0:0.#} {w.Place.Y0:0.#} {w.Place.X1:0.#} {w.Place.Y1:0.#} {w.Text}\n")) + "\n")
        );

    /// <summary>Reads what Write wrote. Null when the file is damaged, so that the page is recognised again.</summary>
    public static List<Piece>? Read(string written)
    {
        var all = new List<Piece>();
        foreach (var piece in written.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var words = new List<Word>();
            foreach (var line in piece.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = line.Split(' ', 5);
                var place = parts.Take(4).Select(p => double.TryParse(p, out var at) ? at : double.NaN).ToArray();
                if (parts.Length < 5 || place.Any(double.IsNaN))
                    return null;
                words.Add(new(parts[4], new(place[0], place[1], place[2], place[3])));
            }
            all.Add(new(words));
        }
        return all;
    }
}
