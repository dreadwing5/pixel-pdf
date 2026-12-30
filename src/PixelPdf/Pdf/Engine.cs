namespace PixelPdf.Pdf;

/// <summary>What waits behind what: a lower rank goes first.</summary>
public enum Rank
{
    Now,
    Visible,
    Small,
    Background,
}

/// <summary>Runs all PDFium work on one thread, because PDFium is not thread safe, so the window never waits for a page.</summary>
public static class Engine
{
    static readonly PriorityQueue<Action, (Rank, long)> Waiting = new();
    static long order;

    static Engine() => new Thread(Work) { IsBackground = true, Name = "PDF engine" }.Start();

    static void Work()
    {
        Native.FPDF_InitLibrary();
        while (true)
        {
            Action next;
            lock (Waiting)
            {
                while (Waiting.Count == 0)
                    Monitor.Wait(Waiting);
                next = Waiting.Dequeue();
            }
            next();
        }
    }

    public static Task<T> Run<T>(Rank rank, Func<T> work, CancellationToken stop = default)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Job()
        {
            if (stop.IsCancellationRequested)
            {
                done.SetCanceled(stop);
                return;
            }
            try
            {
                done.SetResult(work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        }
        lock (Waiting)
        {
            Waiting.Enqueue(Job, (rank, order++));
            Monitor.Pulse(Waiting);
        }
        return done.Task;
    }

    public static Task Run(Rank rank, Action work, CancellationToken stop = default) =>
        Run(
            rank,
            () =>
            {
                work();
                return true;
            },
            stop
        );
}
