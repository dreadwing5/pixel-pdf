using System.Text.RegularExpressions;

namespace PixelPdf.Books;

/// <summary>Finds a readable name for a book, because many PDFs carry a useless title and downloaded files have long names.</summary>
public static partial class Titles
{
    const int LeastLetters = 4;

    [GeneratedRegex(@"^(untitled|title|document\d*|microsoft word.*|.*\.(docx?|indd|pdf|tex|fm|qxd|dvi|ps))$", RegexOptions.IgnoreCase)]
    private static partial Regex Useless();

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]")]
    private static partial Regex InBrackets();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();

    public static string For(string title, string path)
    {
        title = title.Trim();
        if (title.Length >= LeastLetters && title.Any(char.IsLetter) && !Useless().IsMatch(title))
            return title;
        var file = Path.GetFileNameWithoutExtension(path);
        // NOTE: book sites put the authors, publisher and codes after " -- ".
        var name = Spaces().Replace(InBrackets().Replace(file.Split(" -- ")[0], "").Replace('_', ' '), " ").Trim(' ', '-', '.');
        return name.Length > 0 ? name : file;
    }
}
