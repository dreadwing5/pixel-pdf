using System.Runtime.CompilerServices;
using System.Threading.Channels;
using PixelPdf.Pdf;

namespace PixelPdf.Scans;

/// <summary>Recognises the words on many scanned pages, a few at once, while the PC stays free for the reader.</summary>
static class ScanReader
{
    // NOTE: measured on the IELTS guide, three at once with two threads each was faster than two with four, and took less memory than four.
    const int ThreadsEach = 2,
        MostAtOnce = 3;
    const double LongestSide = 1600;

    /// <summary>Gives each page as soon as it is recognised. The first pages come first, because the contents list is there.</summary>
    public static async IAsyncEnumerable<(int Page, List<Piece> Pieces)> Read(
        Document doc,
        IReadOnlyList<int> pages,
        [EnumeratorCancellation] CancellationToken stop
    )
    {
        var done = Channel.CreateUnbounded<(int, List<Piece>)>();
        var next = -1;
        async Task Work()
        {
            using var recogniser = new Recogniser(ThreadsEach);
            while (Interlocked.Increment(ref next) is var i && i < pages.Count)
            {
                stop.ThrowIfCancellationRequested();
                done.Writer.TryWrite((pages[i], await Recognise(doc, pages[i], recogniser, stop)));
            }
        }
        var atOnce = Math.Clamp(Environment.ProcessorCount / (2 * ThreadsEach), 1, MostAtOnce);
        _ = Task.WhenAll(Enumerable.Range(0, Math.Min(atOnce, pages.Count)).Select(_ => Task.Run(Work, stop)))
            .ContinueWith(all => done.Writer.Complete(all.Exception?.InnerException), TaskScheduler.Default);
        await foreach (var page in done.Reader.ReadAllAsync(stop))
            yield return page;
    }

    static async Task<List<Piece>> Recognise(Document doc, int n, Recogniser recogniser, CancellationToken stop)
    {
        var scale = LongestSide / Math.Max(doc.Sizes[n].W, doc.Sizes[n].H);
        var (width, height) = ((int)Math.Ceiling(doc.Sizes[n].W * scale), (int)Math.Ceiling(doc.Sizes[n].H * scale));
        var pixels = await doc.Draw(Rank.Background, n, width, height, 0, false, (0, 0, width, height), stop);
        return recogniser.Read(pixels, width, height, scale);
    }
}
