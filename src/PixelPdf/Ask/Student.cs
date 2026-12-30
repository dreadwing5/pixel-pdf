using System.Text.Json;
using System.Text.Json.Nodes;
using PixelPdf.Ask.Helpers;
using PixelPdf.Data;
using PixelPdf.Pdf;
using static PixelPdf.Ask.Helpers.Schema;

namespace PixelPdf.Ask;

/// <summary>Has a local model look at every page once and write down what it shows, so pictures and tips can be found. It carries on where it stopped.</summary>
public sealed class Student(Document doc, string title, Insight insight, Func<int, Area?, Task<byte[]>> picture)
{
    const int MaxText = 4500,
        AnswerTokens = 2600,
        MostFailuresInARow = 4,
        MinTipWords = 4;
    const double MinTipFound = 0.8;
    static readonly TimeSpan Retry = TimeSpan.FromMinutes(2);

    public int Done
    {
        get
        {
            lock (insight.Studies)
                return insight.Studies.Count;
        }
    }

    string Prompt => $"""
        This is one page of the document "{title}". Study its layout and pictures, then fill in the JSON.
        title: main heading on the page, or "". summary: 2-3 sentences on what this page teaches, tells or tests.
        tips: every tip, warning, key point, rule or advice that stands apart from the main text under its own printed label, word for word. kind: that label. An empty list if there is none; ordinary sentences are not tips.
        visuals: every chart, graph, map, plan, diagram, data table, drawing or photo: what it shows, the main trend or layout, and what it is there for. readable_values: labels and numbers you can actually read. Do not list text boxes here.
        topics: 3-8 search keywords.
        Do not guess. Leave out what is not on the page. Keep deliberate mistakes in exercises as printed.
        Words found on the page, to copy spelling from:

        """;

    static JsonObject Format() =>
        Shape(
            ("title", Text()),
            ("summary", Text()),
            ("tips", List(Shape(("kind", Text()), ("text", Text())))),
            ("visuals", List(Shape(("kind", Text()), ("description", Text()), ("readable_values", Text())))),
            ("topics", List(Text()))
        );

    /// <summary>Tells through waiting whether the model cannot be reached. Returns the problem that ended the work early, or nothing.</summary>
    public async Task<string> Run(Action<bool> waiting, CancellationToken stop)
    {
        var failures = 0;
        for (var n = 0; n < doc.Count; n++)
        {
            lock (insight.Studies)
                if (insight.Studies.ContainsKey(n))
                    continue;
            while (await Choice.ForStudy.Connect(stop) is not null)
            {
                waiting(true);
                await Task.Delay(Retry, stop);
            }
            await Choice.WaitForQuestions(stop);
            waiting(false);
            try
            {
                await Look(n, stop);
                failures = 0;
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or HttpRequestException)
            {
                // NOTE: many failures in a row mean the model itself is in trouble (a missing model, a full GPU), not the pages.
                if (++failures >= MostFailuresInARow)
                    return e.Message;
            }
        }
        return "";
    }

    async Task Look(int n, CancellationToken stop)
    {
        var words = (await doc.Look(n, Rank.Background)).Text.Text.Trim();
        var question = Prompt + words[..Math.Min(words.Length, MaxText)];
        var reply = await Choice.ForStudy.Ask([new("user", question, await picture(n, null))], AnswerTokens, stop, Format());
        var study = JsonSerializer.Deserialize(reply, Shapes.Default.Study) ?? throw new JsonException("The model's answer was empty.");
        study = study with { Tips = [.. study.Tips.Where(t => IsPrinted(t, words))] };
        Store.Write(Store.StudyOf(doc.Key, n), study, Shapes.Default.Study);
        insight.Studied(n, study);
    }

    /// <summary>A tip is kept only if its label and most of its words are on the page. For a scan there is nothing to check it against.</summary>
    static bool IsPrinted(Tip tip, string page)
    {
        if (page == "")
            return true;
        var printed = Ranking.Terms(page).ToHashSet();
        var words = Ranking.Terms(tip.Text);
        return words.Count >= MinTipWords && words.Count(printed.Contains) >= words.Count * MinTipFound && Ranking.Terms(tip.Kind).All(printed.Contains);
    }
}
