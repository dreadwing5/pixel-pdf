using System.Text;
using System.Text.RegularExpressions;
using PixelPdf.Ask.Helpers;
using PixelPdf.Pdf;

namespace PixelPdf.Ask;

/// <summary>A question and its answer, as the next question knows them.</summary>
public sealed record Turn(string Question, string Answer);

/// <summary>What the reader pointed at before asking: words, or part of a page.</summary>
public sealed record Selection(int Page, string Words, Area? Part);

/// <summary>Finds the pages a question is about and has the chosen helper answer from them.</summary>
public sealed partial class Tutor(Document doc, string title, Insight insight, Func<int, Area?, Task<byte[]>> picture)
{
    const int MaxContext = 7000,
        MaxPages = 4,
        MaxPagesWithRoom = 8,
        MaxMarkedPages = 60,
        AnswerTokens = 900,
        MaxSelected = 1500,
        MaxEarlier = 500,
        FirstPageLetters = 2800,
        OtherPageLetters = 1500,
        MostAnnotationLetters = 1800,
        WordTokens = 60;
    const double SameRow = 8;

    [GeneratedRegex(@"\b(?:pages?|pp?\.)\s*(\d{1,4}|[ivxl]{1,7})\b", RegexOptions.IgnoreCase)]
    private static partial Regex NamedPage();

    [GeneratedRegex(@"\bchapter\s*(\d{1,3})\b(?!\.\d)", RegexOptions.IgnoreCase)]
    private static partial Regex NamedChapter();

    [GeneratedRegex(@"\b(figure|table|exercise|example|listing|box|diagram|map|chart|problem|theorem)\s*(\d{1,3}(?:[.\-]\d{1,3})*)", RegexOptions.IgnoreCase)]
    private static partial Regex NamedThing();

    [GeneratedRegex(@"\b(this|here|current)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ThisPage();

    [GeneratedRegex(
        @"\b(my|mine|i|me)\b.*\b(annotations?|notes?|answer\w*|highlight\w*|underlin\w*|marks?|marked|write|wrote|written|cho[so]\w*|picked|mistakes?|right|wrong|correct\w*)\b",
        RegexOptions.IgnoreCase
    )]
    private static partial Regex AboutMyWork();

    [GeneratedRegex(@"\b(right|wrong|correct\w*|mistakes?|check|mark)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Judging();

    [GeneratedRegex(@"\bthe\b[\w'’ ]{0,20}?\b(answers?|solutions?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AboutTheAnswer();

    [GeneratedRegex(@"^\s*(\d{1,2}\.\d{1,2})\b", RegexOptions.Multiline)]
    private static partial Regex Step();

    [GeneratedRegex(@"\b(why|how|explain)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Reasons();

    string Rules => $"""
        You are a study helper for the document "{title}". Answer from the pages supplied and the attached page image first. End every sentence or bullet that uses a page with that page exactly as it is headed, like [p. 123]. Every answer from the pages has at least one. Name pages in no other way.
        If the pages do not answer the question, say so in one short sentence without a heading, then answer from general knowledge under the heading "From general knowledge:", without page numbers. Never invent page numbers or quotes.
        Be direct and practical. Use short bullets when listing. Do not think aloud. Values read off a chart are estimates: say "about".
        """;
    const string MyWork =
        "\nThe reader's own annotations are listed with their pages. Say the reader wrote, chose or marked something only if it is in that list. That list is exact: trust it over the image. Point out mistakes kindly. Without the book's own answers, say that you are judging by yourself.";

    static string FromTheKey(string page) =>
        $"\n[p. {page}] holds the book's own answers. Give the answers the reader asks for word for word as they are printed there under the same exercise number, as a short list without an introduction. End with [p. {page}] and name no other page. If they are not there, say so first and then answer by yourself.";

    /// <summary>Tells each step through say, the pages used through pages, and the answer piece by piece through write.</summary>
    public async Task Answer(
        string question,
        int current,
        Selection? selected,
        Turn? before,
        Action<string> say,
        Action<List<int>> pages,
        Action<string> write,
        CancellationToken stop
    )
    {
        var helper = Choice.ForQuestions;
        say($"Connecting to {helper.Name}…");
        if (await helper.Connect(stop) is { } problem)
            throw new InvalidOperationException(problem);
        await Choice.First(async () =>
        {
            say("Finding the right pages…");
            var mine = AboutMyWork().IsMatch(question);
            var picked = selected is not null ? [selected.Page] : Named(question, current);
            if (picked.Count == 0)
                picked = await Matching(helper, question, mine, before, stop);
            if (picked.Count == 0)
                picked = [current];
            var checks = mine && Judging().IsMatch(question) && !Reasons().IsMatch(question);
            var step =
                NamedThing().Match(question) is { Success: true } m ? m.Groups[2].Value
                : selected?.Part is { } part ? StepAt((await doc.Look(picked[0])).Text, part)
                : null;
            var key = checks || (!mine && AboutTheAnswer().IsMatch(question)) ? insight.KeyTo(picked[0], step) : null;
            if (key is { } k)
                picked = [picked[0], k.Page, .. picked.Skip(1).Where(n => n != k.Page).Take(MaxPages - 2)];
            pages(picked);
            say(
                key is null ? "Reading…"
                : checks ? "Comparing your answers with the book's…"
                : "Looking in the answer key…"
            );
            var (text, used) = await Context(picked, mine, key, helper.Room);
            if (checks && key is { } from)
            {
                var all = await Checker.Compare(helper, question, Printed(picked[0], 0), Annotations(picked[0]), Key(from), stop);
                if (all.Count > 0)
                {
                    write(Checker.Tell(all, doc.Labels[picked[0]], doc.Labels[from.Page]));
                    return;
                }
            }
            var image = await picture(picked[0], selected?.Part);
            var ask = new StringBuilder(text).Append(
                $"\n\nThe attached image is {(selected?.Part is null ? "" : "a close-up of the part the reader marked on ")}[{used[0]}]."
            );
            var rules = Rules + (mine ? MyWork : "") + (key is { } at && !checks ? FromTheKey(doc.Labels[at.Page]) : "");
            if (selected is not null)
            {
                rules +=
                    "\nThe reader selected something and asks about exactly that. Do not repeat the selection: start with the answer, in at most 120 words unless they ask for more. You may explain words from general knowledge without a heading.";
                if (selected.Words != "")
                    ask.Append($"\n\nThe reader selected these words:\n\"\"\"\n{Cut(selected.Words, MaxSelected)}\n\"\"\"");
            }
            if (string.IsNullOrWhiteSpace(question))
                question = "Explain this in simple words.";
            var messages = new List<Message> { new("system", rules) };
            if (before is not null)
            {
                messages.Add(new("user", Cut(before.Question, MaxEarlier)));
                messages.Add(new("assistant", Cut(before.Answer, MaxEarlier)));
            }
            messages.Add(new("user", ask.Append($"\n\nQuestion: {question}").ToString(), image));
            await foreach (var piece in helper.Stream(messages, AnswerTokens, stop))
                if (piece != "")
                    write(piece);
        });
    }

    /// <summary>The numbered exercise that a part of a page is in, such as 3.13: the first one inside it, or else the last one before it.</summary>
    public static string? StepAt(PageText page, Area part)
    {
        var inside = Enumerable.Range(0, page.Length).Where(i => page.HasPlace(i) && page.BoxOf(i) is var b && part.Holds(b.MiddleX, b.MiddleY)).ToList();
        if (inside.Count == 0)
            return null;
        var steps = Step().Matches(page.Text).Select(m => m.Groups[1]).ToList();
        return (steps.Find(s => s.Index >= inside[0] && s.Index <= inside[^1]) ?? steps.FindLast(s => s.Index < inside[0]))?.Value;
    }

    public List<int> Named(string question, int current)
    {
        var found = new List<int>();
        foreach (Match m in NamedPage().Matches(question))
            if (insight.PageNamed(m.Groups[1].Value) is { } p)
                found.Add(p);
        foreach (Match m in NamedThing().Matches(question))
            if (insight.ThingNamed(m.Groups[1].Value, m.Groups[2].Value) is { } p)
                found.Add(p);
            else
                found.AddRange(insight.StepsNamed(m.Groups[2].Value, question.Remove(m.Index, m.Length), MaxPages - 1));
        foreach (Match m in NamedChapter().Matches(question))
            if (insight.ChapterStart(int.Parse(m.Groups[1].Value)) is { } p)
                found.AddRange(Enumerable.Range(p, MaxPages).Where(n => n < doc.Count));
        if (ThisPage().IsMatch(question) && (found.Count == 0 || found.Contains(current)))
            found.Insert(0, current);
        return [.. found.Distinct().Take(MaxPages - 1)];
    }

    async Task<List<int>> Matching(Helper helper, string question, bool mine, Turn? before, CancellationToken stop)
    {
        // NOTE: a book often uses other words than the question, so a model adds some. They count half. One that can take in many
        // pages finds its way without them.
        var more =
            helper.Room > 1
                ? before?.Question ?? ""
                : await helper.Ask(
                    [
                        new(
                            "user",
                            $"List up to 8 single words to look up in the index of \"{title}\" to answer this question, in the language of the document. Include synonyms it may use. Words only, separated by spaces.\n{(before is null ? "" : $"The question before it: {before.Question}\n")}Question: {question}"
                        ),
                    ],
                    WordTokens,
                    stop
                );
        var most = helper.Room > 1 ? MaxPagesWithRoom : MaxPages;
        var best = insight
            .Pages.Best([.. Ranking.Terms(question).Select(w => (w, 2.0)), .. Ranking.Terms(more).Take(8).Select(w => (w, 1.0))], mine ? MaxMarkedPages : most)
            .Select(p => p.Page);
        return [.. (mine ? best.OrderByDescending(n => doc.Marks[n] is { Count: > 0 }) : best).Take(most)];
    }

    async Task<(string Text, List<string> Used)> Context(List<int> picked, bool mine, (int Page, int At)? key, int room)
    {
        var all = new StringBuilder();
        var used = new List<string>();
        for (var rank = 0; rank < picked.Count && (rank == 0 || all.Length < MaxContext * room - 300); rank++)
        {
            var n = picked[rank];
            var name = $"p. {doc.Labels[n]}";
            used.Add(name);
            var b = new StringBuilder($"### [{name}]");
            if (insight.ChapterOf(n) is { } c)
                b.Append($" {c.Title}");
            b.AppendLine();
            Data.Study? study;
            lock (insight.Studies)
                study = insight.Studies.GetValueOrDefault(n);
            if (study is not null)
            {
                b.AppendLine($"What the page does: {study.Summary}");
                foreach (var v in study.Visuals)
                    b.AppendLine(Cut($"Picture on the page, {v.Kind}: {v.Description} {v.ReadableValues}", 500));
            }
            await doc.Look(n);
            if (mine && Annotations(n) is { Length: > 0 } marks)
                b.AppendLine($"The reader's annotations on this page: {marks}");
            var isKey = key?.Page == n;
            if (isKey)
                b.Append("The book's own answers. ");
            var text = Printed(n, isKey ? key!.Value.At : 0, room);
            b.AppendLine(text == "" ? "Text: none, this page is a picture." : "Text: " + Cut(text, (rank == 0 ? FirstPageLetters : OtherPageLetters) * room));
            all.AppendLine(Cut(b.ToString(), Math.Max(400, MaxContext * room - all.Length)));
        }
        return (all.ToString(), used);
    }

    /// <summary>The words printed on a page that was looked at, from a place in them.</summary>
    string Printed(int n, int from, int room = 1) => Cut((doc.Text[n] ?? "")[from..].ReplaceLineEndings("\n").Trim(), FirstPageLetters * room);

    /// <summary>The answer key from a place on, which often runs on to the next page.</summary>
    string Key((int Page, int At) from) =>
        Cut($"{Printed(from.Page, from.At)}\n{(from.Page + 1 < doc.Count ? Printed(from.Page + 1, 0) : "")}", FirstPageLetters);

    string Annotations(int n) => Cut(string.Join("; ", AsRead(doc.Marks[n] ?? []).Select(Describe).Where(d => d != "")), MostAnnotationLetters);

    /// <summary>Annotations row by row, each row from left to right.</summary>
    public static List<Mark> AsRead(IEnumerable<Mark> marks)
    {
        var rows = new List<List<Mark>>();
        foreach (var m in marks.OrderBy(m => m.Bounds.MiddleY))
            if (rows.Count > 0 && m.Bounds.MiddleY - rows[^1][0].Bounds.MiddleY < SameRow)
                rows[^1].Add(m);
            else
                rows.Add([m]);
        return [.. rows.SelectMany(r => r.OrderBy(m => m.Bounds.X0))];
    }

    /// <summary>An annotation in words, such as: ticked "garage width". Empty when it says nothing.</summary>
    public static string Describe(Mark m) =>
        m.Kind switch
        {
            MarkKind.Text => $"wrote \"{m.Text}\"{(m.Words == "" ? "" : $" beside \"{m.Words}\"")}",
            MarkKind.Ink => m.Words == "" ? "" : $"{m.Deed} \"{m.Words}\"",
            MarkKind.Box or MarkKind.Other => m.Text == "" ? "" : $"noted \"{m.Text}\"",
            _ =>
                $"{m.Kind switch { MarkKind.Highlight => "highlighted", MarkKind.Underline => "underlined", _ => "crossed out" }} \"{m.Words}\"{(m.Text == "" ? "" : $" and noted \"{m.Text}\"")}",
        };

    static string Cut(string s, int length) => s.Length <= length ? s : s[..Math.Max(0, length)];
}
