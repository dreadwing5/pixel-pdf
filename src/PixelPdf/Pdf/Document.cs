using System.Runtime.InteropServices;
using static PixelPdf.Pdf.Native;

namespace PixelPdf.Pdf;

public sealed class PasswordNeeded : Exception;

public sealed record Chapter(string Title, int Page, double Y, List<Chapter> Inside);

public sealed record Jump(Area[] Places, int? Page, double Y, string? Address);

/// <summary>What a page holds. InPicture means that its words are only a picture, and were not recognised yet.</summary>
public sealed record PageInfo(PageText Text, List<Jump> Jumps, bool InPicture);

public enum Field
{
    None,
    Button,
    Tick,
    Typing,
}

/// <summary>An open PDF. Every method that touches the file runs on the engine's thread and returns a task.</summary>
public sealed class Document
{
    const int RenderNotes = 1,
        Bgra = 4,
        KeptPages = 6,
        KeptInfos = 60;
    const uint White = 0xFFFFFFFF,
        FieldColour = 0xB4D2FF;
    const int PushButton = 1,
        CheckBox = 2,
        RadioButton = 3;
    const int PasswordError = 4;

    readonly nint handle,
        form;
    readonly LinkedList<(int Page, nint Handle)> open = new();
    readonly Dictionary<int, PageInfo> infos = [];
    readonly Queue<int> infoOrder = new();
    readonly Dictionary<int, PageText> recognised = [];
    (long Size, DateTime Changed) onDisk;
    int formFocus = -1;
    bool closed;

    public string Path { get; }
    public string? Password { get; }
    public int Count { get; }
    public (double W, double H)[] Sizes { get; }
    public string Title { get; private set; } = "";
    public List<Chapter> Chapters { get; } = [];

    /// <summary>The text of each page, or null while it has not been read.</summary>
    public string?[] Text { get; }
    public List<Mark>?[] Marks { get; }
    public string[] Labels { get; private set; }

    /// <summary>A key that stays the same while annotations come and go, so progress survives saving, renaming and moving.</summary>
    public string Key { get; private set; } = "";
    public bool HasForm => form != 0;

    Document(string path, string? password)
    {
        Path = path;
        Password = password;
        handle = FPDF_LoadDocument(path, password);
        if (handle == 0)
            throw FPDF_GetLastError() == PasswordError ? new PasswordNeeded()
            : File.Exists(path) ? new InvalidDataException("This file is not a PDF, or it is damaged.")
            : new FileNotFoundException("The file is not there any more.");
        Count = FPDF_GetPageCount(handle);
        Text = new string?[Count];
        Marks = new List<Mark>?[Count];
        Labels = new string[Count];
        Sizes = new (double, double)[Count];
        Remember();
        for (var i = 0; i < Count; i++)
            Sizes[i] = FPDF_GetPageSizeByIndexF(handle, i, out var s) != 0 && s is { Width: > 0, Height: > 0 } ? (s.Width, s.Height) : (612, 792);
        if (FPDF_GetFormType(handle) != 0)
            form = Forms.Start(handle, FieldColour);
    }

    public static Task<Document> Open(string path, string? password = null) => Engine.Run(Rank.Now, () =>
        {
            var d = new Document(path, password);
            d.Describe();
            return d;
        });

    unsafe void Describe()
    {
        Title = Native.Text((b, n) => FPDF_GetMetaText(handle, "Title", b, n)).Trim();
        for (var i = 0; i < Count; i++)
        {
            var page = i;
            Labels[i] = Native.Text((b, n) => FPDF_GetPageLabel(handle, page, b, n));
        }
        // NOTE: some tools label every page alike, or label only a few. Such labels cannot name a page.
        HasLabels = Labels.All(l => l != "") && Labels.Distinct().Count() > Count * 0.9 && Labels.Select((l, i) => l == $"{i + 1}").Contains(false);
        if (!HasLabels)
            Labels = [.. Enumerable.Range(1, Count).Select(n => $"{n}")];
        var seen = new HashSet<nint>();
        Chapters.AddRange(Below(0, 0));
        Key = Fingerprint.Of(Count, Sizes, [.. Enumerable.Range(0, Math.Min(Count, Fingerprint.Pages)).Select(i => Info(i).Text.Text)]);

        List<Chapter> Below(nint parent, int depth)
        {
            var all = new List<Chapter>();
            for (var b = FPDFBookmark_GetFirstChild(handle, parent); b != 0 && depth < 12 && seen.Add(b); b = FPDFBookmark_GetNextSibling(handle, b))
            {
                var target = FPDFBookmark_GetDest(handle, b);
                if (target == 0 && FPDFBookmark_GetAction(b) is var action and not 0)
                    target = FPDFAction_GetDest(handle, action);
                var mark = b;
                var title = string.Join(
                    ' ',
                    Native.Text((p, n) => FPDFBookmark_GetTitle(mark, p, n)).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                );
                var inside = Below(b, depth + 1);
                var page = target == 0 ? -1 : FPDFDest_GetDestPageIndex(handle, target);
                if (title != "" && page >= 0 && page < Count)
                    all.Add(new(title, page, Down(target, page), inside));
                else
                    all.AddRange(inside);
            }
            return all;
        }
    }

    public bool HasLabels { get; private set; }

    public void NamePages(string[] labels) => Labels = labels;

    double Down(nint target, int page) =>
        FPDFDest_GetLocationInPage(target, out _, out var hasY, out _, out _, out var y, out _) != 0 && hasY != 0
            ? Math.Clamp(Sizes[page].H - y, 0, Sizes[page].H)
            : 0;

    nint Page(int n)
    {
        for (var at = open.First; at is not null; at = at.Next)
            if (at.Value.Page == n)
            {
                open.Remove(at);
                open.AddFirst(at);
                return at.Value.Handle;
            }
        var page = FPDF_LoadPage(handle, n);
        if (page == 0)
            throw new InvalidDataException($"Page {n + 1} is damaged.");
        if (form != 0)
            FORM_OnAfterLoadPage(page, form);
        open.AddFirst((n, page));
        for (var at = open.Last; open.Count > KeptPages && at is not null; )
        {
            var before = at.Previous;
            if (at.Value.Page != formFocus && at != open.First)
            {
                Close(at.Value.Handle);
                open.Remove(at);
            }
            at = before;
        }
        return page;
    }

    void Close(nint page)
    {
        if (form != 0)
            FORM_OnBeforeClosePage(page, form);
        FPDF_ClosePage(page);
    }

    static PageMap Map(nint page)
    {
        FPDF_GetPageBoundingBox(page, out var b);
        return new(b.Left, Math.Min(b.Bottom, b.Top), b.Right, Math.Max(b.Bottom, b.Top), FPDFPage_GetRotation(page));
    }

    /// <summary>Draws part of a page that is width by height pixels in full. The result is BGRA, row by row.</summary>
    /// <summary>Draws part of a page. Without is an annotation that is left out, because it is in the reader's hand.</summary>
    public Task<byte[]> Draw(
        Rank rank,
        int n,
        int width,
        int height,
        int turn,
        bool marks,
        (int X, int Y, int W, int H) part,
        CancellationToken stop,
        string? without = null
    ) => Engine.Run(rank, () => Paint(n, width, height, turn, marks, part, without), stop);

    /// <summary>
    /// Draws a whole page small. Printed letters are thinner than a dot at that size, so it is drawn larger first, and each dot is
    /// the average of the ones it stands for.
    /// </summary>
    public async Task<byte[]> DrawSmall(Rank rank, int n, int width, int height, bool marks, CancellationToken stop)
    {
        const int Finer = 3;
        var row = width * Finer;
        var large = await Draw(rank, n, row, height * Finer, 0, marks, (0, 0, row, height * Finer), stop);
        return await Task.Run(
            () =>
            {
                var small = new byte[width * height * 4];
                for (var at = 0; at < small.Length; at++)
                {
                    var from = (at / 4 / width * row + at / 4 % width) * Finer * 4 + at % 4;
                    var sum = 0;
                    for (var y = 0; y < Finer; y++)
                    for (var x = 0; x < Finer; x++)
                        sum += large[from + (y * row + x) * 4];
                    small[at] = (byte)(sum / (Finer * Finer));
                }
                return small;
            },
            stop
        );
    }

    unsafe byte[] Paint(int n, int width, int height, int turn, bool marks, (int X, int Y, int W, int H) part, string? without)
    {
        if (closed)
            throw new OperationCanceledException();
        var page = Page(n);
        var pixels = GC.AllocateUninitializedArray<byte>(part.W * part.H * 4);
        var held = without is null ? 0 : Find(page, without);
        var hidden = held != 0 && MarkFile.IsHidden(held);
        if (held != 0)
            MarkFile.Hide(held, true);
        fixed (byte* at = pixels)
        {
            var bitmap = FPDFBitmap_CreateEx(part.W, part.H, Bgra, at, part.W * 4);
            FPDFBitmap_FillRect(bitmap, 0, 0, part.W, part.H, White);
            FPDF_RenderPageBitmap(bitmap, page, -part.X, -part.Y, width, height, turn, marks ? RenderNotes : 0);
            if (form != 0)
                FPDF_FFLDraw(form, bitmap, page, -part.X, -part.Y, width, height, turn, marks ? RenderNotes : 0);
            FPDFBitmap_Destroy(bitmap);
        }
        if (held != 0)
        {
            MarkFile.Hide(held, hidden);
            FPDFPage_CloseAnnot(held);
        }
        return pixels;
    }

    public PageInfo? Known(int n)
    {
        lock (infos)
            return infos.GetValueOrDefault(n);
    }

    public Task<PageInfo> Look(int n, Rank rank = Rank.Visible) => Known(n) is { } known ? Task.FromResult(known) : Engine.Run(rank, () => Info(n));

    PageInfo Info(int n)
    {
        if (Known(n) is { } known)
            return known;
        if (closed)
            throw new OperationCanceledException();
        var page = Page(n);
        var map = Map(page);
        var text = recognised.GetValueOrDefault(n) ?? PageText.Read(page, map);
        Text[n] = text.Text;
        if (Marks[n] is null)
        {
            var all = new List<Mark>();
            for (var i = 0; i < FPDFPage_GetAnnotCount(page); i++)
            {
                var a = FPDFPage_GetAnnot(page, i);
                if (a == 0)
                    continue;
                if (MarkFile.Read(a, n, map) is { } m)
                    all.Add(Deeds.Name(m, text));
                FPDFPage_CloseAnnot(a);
            }
            Marks[n] = all;
        }
        var info = new PageInfo(
            text,
            Jumps(page, n, map),
            !recognised.ContainsKey(n) && Pictures.HoldTheText(page, text.Text, new(0, 0, Sizes[n].W, Sizes[n].H), map)
        );
        lock (infos)
        {
            if (infos.TryAdd(n, info))
                infoOrder.Enqueue(n);
            while (infos.Count > KeptInfos)
                infos.Remove(infoOrder.Dequeue());
        }
        return info;
    }

    /// <summary>
    /// Puts the words recognised in the picture of a page in place of its own text, unless the file has more of them.
    /// They are not written into the PDF.
    /// </summary>
    public Task<PageInfo> Recognised(int n, PageText text) => Engine.Run(Rank.Background, () =>
        {
            var own = Info(n).Text;
            recognised[n] = text = text.Length > own.Length ? text : own;
            lock (infos)
                infos.Remove(n);
            Marks[n] = [.. (Marks[n] ?? []).Select(m => Deeds.Name(m, text))];
            return Info(n);
        });

    /// <summary>Goes back to the text in the file, so that pictures of text are recognised again.</summary>
    public Task ForgetRecognised() => Engine.Run(Rank.Background, () =>
        {
            foreach (var n in recognised.Keys)
                lock (infos)
                    infos.Remove(n);
            recognised.Clear();
        });

    unsafe List<Jump> Jumps(nint page, int n, PageMap map)
    {
        var all = new List<Jump>();
        var position = 0;
        while (FPDFLink_Enumerate(page, ref position, out var link) != 0)
        {
            if (FPDFLink_GetAnnotRect(link, out var rect) == 0)
                continue;
            var target = FPDFLink_GetDest(handle, link);
            var action = FPDFLink_GetAction(link);
            if (target == 0 && action != 0)
                target = FPDFAction_GetDest(handle, action);
            var to = target == 0 ? -1 : FPDFDest_GetDestPageIndex(handle, target);
            if (to >= 0 && to < Count)
                all.Add(new([map.ToSeen(rect)], to, Down(target, to), null));
            else if (action != 0)
            {
                var bytes = new byte[FPDFAction_GetURIPath(handle, action, null, 0)];
                if (bytes.Length > 1)
                {
                    fixed (byte* p = bytes)
                        FPDFAction_GetURIPath(handle, action, p, (uint)bytes.Length);
                    all.Add(new([map.ToSeen(rect)], null, 0, System.Text.Encoding.UTF8.GetString(bytes).TrimEnd('\0')));
                }
            }
        }
        return all;
    }

    /// <summary>Takes one annotation away and puts another in its place. Either may be null.</summary>
    public Task Change(Mark? before, Mark? after) => Engine.Run(Rank.Now, () =>
        {
            foreach (var m in new[] { before, after })
                if (m is not null)
                {
                    touched.Add(m.Page);
                    erased.Add(m.Id);
                }
            // NOTE: the window reads these lists meanwhile, so each change puts a new list in place.
            List<Mark> Others(int n, string id) => [.. (Marks[n] ?? []).Where(m => m.Id != id)];
            if (before is not null)
            {
                Info(before.Page);
                if (Find(Page(before.Page), before.Id) is var a and not 0)
                {
                    MarkFile.Hide(a, true);
                    FPDFPage_CloseAnnot(a);
                }
                Marks[before.Page] = Others(before.Page, before.Id);
            }
            if (after is not null)
            {
                Info(after.Page);
                var page = Page(after.Page);
                Remove(page, after.Id, onlyChanged: before is not null, out var shown);
                if (!shown)
                    MarkFile.Add(page, after, Map(page));
                Marks[after.Page] = [.. Others(after.Page, after.Id), Deeds.Name(after, Info(after.Page).Text)];
            }
        });

    static nint Find(nint page, string id)
    {
        for (var i = 0; i < FPDFPage_GetAnnotCount(page); i++)
        {
            var a = FPDFPage_GetAnnot(page, i);
            if (Annotated(a, "NM") == id)
                return a;
            FPDFPage_CloseAnnot(a);
        }
        return 0;
    }

    /// <summary>Clears the way for an annotation. An erased one that comes back unchanged is shown again as it was, whatever program drew it.</summary>
    static void Remove(nint page, string id, bool onlyChanged, out bool shown)
    {
        shown = false;
        for (var i = FPDFPage_GetAnnotCount(page) - 1; i >= 0; i--)
        {
            var a = FPDFPage_GetAnnot(page, i);
            if (a == 0)
                continue;
            var same = Annotated(a, "NM") == id;
            if (same && !onlyChanged && MarkFile.IsHidden(a))
            {
                MarkFile.Hide(a, false);
                shown = true;
            }
            FPDFPage_CloseAnnot(a);
            if (same && !shown)
                FPDFPage_RemoveAnnot(page, i);
            if (shown)
                return;
        }
    }

    (double X, double Y) InPdf(int n, double x, double y) => Map(Page(n)).ToPdf(x, y);

    public Task<Field> FieldAt(int n, double x, double y) => Engine.Run(Rank.Now, () =>
        {
            var (px, py) = InPdf(n, x, y);
            return FPDFPage_HasFormFieldAtPoint(form, Page(n), px, py) switch
            {
                <= 0 => Field.None,
                PushButton => Field.Button,
                CheckBox or RadioButton => Field.Tick,
                _ => Field.Typing,
            };
        });

    public Task Press(int n, double x, double y) => Engine.Run(Rank.Now, () =>
        {
            var page = Page(n);
            var (px, py) = InPdf(n, x, y);
            formFocus = n;
            FORM_OnMouseMove(form, page, 0, px, py);
            FORM_OnLButtonDown(form, page, 0, px, py);
            FORM_OnLButtonUp(form, page, 0, px, py);
        });

    /// <summary>Picks from the list that a drop-down field opened beside itself. False when there is none at this place.</summary>
    public Task<bool> PickFromList(int n, double x, double y) => Engine.Run(Rank.Now, () =>
        {
            var page = Page(n);
            var (px, py) = InPdf(n, x, y);
            if (formFocus != n || FPDFPage_HasFormFieldAtPoint(form, page, px, py) > 0)
                return false;
            FORM_OnMouseMove(form, page, 0, px, py);
            var picked = FORM_OnLButtonDown(form, page, 0, px, py) != 0;
            FORM_OnLButtonUp(form, page, 0, px, py);
            return picked;
        });

    public Task TypeLetter(int letter) => Engine.Run(Rank.Now, () =>
        {
            if (formFocus >= 0)
                FORM_OnChar(form, Page(formFocus), letter, 0);
        });

    public Task PressKey(int key, int modifier) => Engine.Run(Rank.Now, () =>
        {
            if (formFocus >= 0)
                FORM_OnKeyDown(form, Page(formFocus), key, modifier);
        });

    public Task LeaveField() => Engine.Run(Rank.Now, () =>
        {
            if (form != 0)
                FORM_ForceToKillFocus(form);
            formFocus = -1;
        });

    void Remember()
    {
        var f = new FileInfo(Path);
        onDisk = (f.Length, f.LastWriteTimeUtc);
    }

    /// <summary>Whether another program wrote to the file since it was opened or last saved here.</summary>
    public bool ChangedElsewhere()
    {
        var f = new FileInfo(Path);
        return !f.Exists || (f.Length, f.LastWriteTimeUtc) != onDisk;
    }

    /// <summary>Writes a whole new file, checks that it opens with all its pages, and only then puts it in place.</summary>
    public Task Save(string target) => Engine.Run(Rank.Now, () =>
        {
            if (form != 0)
                FORM_ForceToKillFocus(form);
            for (var n = 0; n < Count; n++)
            {
                // NOTE: erased annotations are only hidden until now, so that undo brings them back exactly.
                if (Marks[n] is null || !touched.Contains(n))
                    continue;
                var page = Page(n);
                for (var i = FPDFPage_GetAnnotCount(page) - 1; i >= 0; i--)
                {
                    var a = FPDFPage_GetAnnot(page, i);
                    if (a == 0)
                        continue;
                    var gone = MarkFile.IsHidden(a) && erased.Contains(Annotated(a, "NM"));
                    FPDFPage_CloseAnnot(a);
                    if (gone)
                        FPDFPage_RemoveAnnot(page, i);
                }
            }
            var real = File.Exists(target) ? File.ResolveLinkTarget(target, true)?.FullName ?? target : target;
            var fresh = $"{real}.{Environment.ProcessId}.new";
            try
            {
                Writer.Save(handle, fresh);
                var check = FPDF_LoadDocument(fresh, Password);
                var pages = check == 0 ? 0 : FPDF_GetPageCount(check);
                if (check != 0)
                    FPDF_CloseDocument(check);
                if (pages != Count)
                    throw new IOException("The saved copy did not come out whole, so your file was left as it was.");
                if (File.Exists(real))
                    File.SetUnixFileMode(fresh, File.GetUnixFileMode(real));
                File.Move(fresh, real, true);
            }
            finally
            {
                File.Delete(fresh);
            }
            if (Path == target)
                Remember();
        });

    readonly HashSet<int> touched = [];
    readonly HashSet<string> erased = [];

    public Task Close() => Engine.Run(Rank.Now, () =>
        {
            closed = true;
            if (form != 0)
                FORM_ForceToKillFocus(form);
            foreach (var p in open)
                Close(p.Handle);
            open.Clear();
            if (form != 0)
                FPDFDOC_ExitFormFillEnvironment(form);
            FPDF_CloseDocument(handle);
        });
}

/// <summary>Streams a document to a file.</summary>
static unsafe class Writer
{
    static FileStream? target;
    static Exception? problem;

    public static void Save(nint document, string path)
    {
        using var file = target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
        problem = null;
        var write = new FileWrite { Version = 1, Write = &Write };
        var done = FPDF_SaveAsCopy(document, &write, 0) != 0;
        target = null;
        if (problem is not null)
            throw problem;
        if (!done)
            throw new IOException("The PDF could not be written.");
        file.Flush(true);
    }

    [UnmanagedCallersOnly]
    static int Write(FileWrite* self, void* data, uint size)
    {
        try
        {
            target!.Write(new ReadOnlySpan<byte>(data, checked((int)size)));
            return 1;
        }
        catch (Exception e)
        {
            problem = e;
            return 0;
        }
    }
}

/// <summary>PDFium's form filling, with the few callbacks it insists on.</summary>
static unsafe class Forms
{
    // NOTE: FPDF_FORMFILLINFO is a version number followed by function pointers. Unset ones are null, which PDFium allows for the optional ones only.
    const int Slots = 40;

    public static nint Start(nint document, uint colour)
    {
        var info = (nint*)NativeMemory.AllocZeroed((nuint)(Slots * sizeof(nint)));
        *(int*)info = 1;
        info[2] = (nint)(delegate* unmanaged<void*, nint, double, double, double, double, void>)&Rect;
        info[3] = info[2];
        info[4] = (nint)(delegate* unmanaged<void*, int, void>)&Cursor;
        info[5] = (nint)(delegate* unmanaged<void*, int, nint, int>)&SetTimer;
        info[6] = (nint)(delegate* unmanaged<void*, int, void>)&Cursor;
        info[7] = (nint)(delegate* unmanaged<void*, SystemTime>)&Now;
        info[8] = (nint)(delegate* unmanaged<void*, void>)&Changed;
        info[9] = (nint)(delegate* unmanaged<void*, nint, int, nint>)&PageAt;
        info[10] = (nint)(delegate* unmanaged<void*, nint, nint>)&Current;
        info[11] = (nint)(delegate* unmanaged<void*, nint, int>)&Turn;
        info[12] = (nint)(delegate* unmanaged<void*, nint, void>)&Named;
        info[13] = (nint)(delegate* unmanaged<void*, void*, uint, int, void>)&Focus;
        var form = FPDFDOC_InitFormFillEnvironment(document, info);
        if (form != 0)
        {
            FPDF_SetFormFieldHighlightColor(form, 0, colour);
            FPDF_SetFormFieldHighlightAlpha(form, 60);
        }
        return form;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SystemTime
    {
        public ushort Year,
            Month,
            DayOfWeek,
            Day,
            Hour,
            Minute,
            Second,
            Milliseconds;
    }

    [UnmanagedCallersOnly]
    static void Rect(void* self, nint page, double a, double b, double c, double d) { }

    [UnmanagedCallersOnly]
    static void Cursor(void* self, int kind) { }

    [UnmanagedCallersOnly]
    static int SetTimer(void* self, int every, nint call) => 1;

    [UnmanagedCallersOnly]
    static SystemTime Now(void* self)
    {
        var t = DateTime.Now;
        return new()
        {
            Year = (ushort)t.Year,
            Month = (ushort)t.Month,
            DayOfWeek = (ushort)t.DayOfWeek,
            Day = (ushort)t.Day,
            Hour = (ushort)t.Hour,
            Minute = (ushort)t.Minute,
            Second = (ushort)t.Second,
        };
    }

    [UnmanagedCallersOnly]
    static void Changed(void* self) { }

    [UnmanagedCallersOnly]
    static nint PageAt(void* self, nint document, int index) => 0;

    [UnmanagedCallersOnly]
    static nint Current(void* self, nint document) => 0;

    [UnmanagedCallersOnly]
    static int Turn(void* self, nint page) => 0;

    [UnmanagedCallersOnly]
    static void Named(void* self, nint action) { }

    [UnmanagedCallersOnly]
    static void Focus(void* self, void* text, uint length, int focused) { }
}
