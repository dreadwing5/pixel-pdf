using System.Text;
using System.Text.Json;
using PixelPdf.Ask.Helpers;
using PixelPdf.Data;
using static PixelPdf.Ask.Helpers.Schema;

namespace PixelPdf.Ask;

/// <summary>One of the reader's answers next to the book's own.</summary>
public sealed record Checked(string Exercise, string Question, string ReaderWrote, string BookSays, bool Same);

/// <summary>Sets the reader's answers beside the answer key. A small model misses mistakes when it has to compare and explain in one go.</summary>
public static class Checker
{
    const int AnswerTokens = 1000;
    const string Task = """
        A reader filled in exercises in a book. Below are the exercise page, what the reader wrote, ticked, circled or underlined on it, and the book's answer key.
        For every numbered question that the request below is about, copy the reader's answer from the reader's list and the book's answer from the answer key under the same exercise and question number. A ticked, circled or underlined option is the reader's answer: give its letter. The words after "beside" say which question a written answer belongs to. If one question has several gaps, list each apart and add the name of the gap. "question" is only the number or letter printed before the question. If the reader numbered lettered options, or lettered numbered ones, turn both sides the same way round before comparing.
        "same" is true only if both mean the same: capitals, spaces and other spellings the key allows do not matter, but a different number, word or letter is not the same. Leave out questions the reader did not answer and questions that are not in the answer key below.
        """;

    public static async Task<List<Checked>> Compare(Helper helper, string request, string page, string marks, string key, CancellationToken stop)
    {
        var format = Shape(
            ("answers", List(Shape(("exercise", Text()), ("question", Text()), ("reader_wrote", Text()), ("book_says", Text()), ("same", Truth()))))
        );
        var reply = await helper.Ask(
            [new("user", $"{Task}\n\n### The page\n{page}\n\n### The reader's list\n{marks}\n\n### The answer key\n{key}\n\n### The request\n{request}")],
            AnswerTokens,
            stop,
            format
        );
        try
        {
            var all = JsonSerializer.Deserialize(reply, Shapes.Default.CheckedAnswers)?.Answers ?? [];
            return
            [
                .. all.Where(a => a.ReaderWrote.Trim() != "" && IsPrinted(a, key)).Select(a => a with { Same = a.Same || Agree(a.ReaderWrote, a.BookSays) }),
            ];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    static string Plain(string s) => string.Concat(s.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '.'));

    /// <summary>Whether the key has this exercise and this answer. A small model makes one up when it cannot find it.</summary>
    public static bool IsPrinted(Checked a, string key) =>
        Plain(a.BookSays.Split('/')[0]) is { Length: > 0 } says
        && Plain(key).Contains(says)
        && key.Contains(a.Exercise.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether an answer is one of those the key allows, such as "3.5 / three and a half".</summary>
    public static bool Agree(string wrote, string says) => says.Split('/').Append(says).Any(s => Plain(s) == Plain(wrote));

    /// <summary>The comparison as an answer to read, mistakes first.</summary>
    public static string Tell(List<Checked> all, string page, string key)
    {
        var wrong = all.Where(a => !a.Same).ToList();
        string Name(Checked a) => string.Join(", ", new[] { a.Exercise, a.Question }.Where(x => x.Trim() != ""));
        var said = new StringBuilder(
            wrong.Count switch
            {
                0 when all.Count == 1 => "Yes, that is right.",
                0 => $"No mistakes: all {all.Count} answers match the book.",
                1 when all.Count == 1 => "Not quite.",
                1 => $"One mistake in {all.Count} answers.",
                _ => $"{wrong.Count} mistakes in {all.Count} answers.",
            }
        ).Append($" Yours are on [p. {page}], the book's on [p. {key}].\n");
        if (wrong.Count > 0)
            said.Append('\n');
        foreach (var a in wrong)
            said.Append($"- **{Name(a)}**: you have **{a.ReaderWrote}**, the book says **{a.BookSays}**\n");
        if (all.Count > wrong.Count)
            said.Append("\nRight: ").AppendJoin("; ", all.Where(a => a.Same).Select(a => $"{Name(a)} ({a.ReaderWrote})"));
        return said.ToString().TrimEnd();
    }
}

public sealed record CheckedAnswers(List<Checked> Answers);
