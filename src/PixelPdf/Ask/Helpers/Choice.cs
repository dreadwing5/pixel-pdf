using PixelPdf.Data;

namespace PixelPdf.Ask.Helpers;

/// <summary>The helpers there are, and which one does what.</summary>
public static class Choice
{
    const int QuestionCheckMs = 300;

    static readonly LaptopOllama Laptop = new();
    static int questions;

    public static IReadOnlyList<Helper> All { get; } = [Laptop, new LocalServer(), new ClaudeCode(), new Codex(), new Antigravity()];

    /// <summary>Answers the reader's questions.</summary>
    public static Helper ForQuestions => All.FirstOrDefault(h => h.Id == Store.Settings.Helper) ?? Laptop;

    /// <summary>Studies the pages in the background. That is a whole book, so it never goes to a company's computers.</summary>
    public static Helper ForStudy => ForQuestions is { IsLocal: true } own ? own : Laptop;

    /// <summary>Lets a question go before the page study, which keeps a graphics card busy for hours.</summary>
    public static async Task First(Func<Task> question)
    {
        Interlocked.Increment(ref questions);
        try
        {
            await question();
        }
        finally
        {
            Interlocked.Decrement(ref questions);
        }
    }

    public static async Task WaitForQuestions(CancellationToken stop)
    {
        while (Volatile.Read(ref questions) > 0)
            await Task.Delay(QuestionCheckMs, stop);
    }

    public static void Reset()
    {
        foreach (var helper in All)
            helper.Reset();
    }
}
