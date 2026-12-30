using System.Text.Json;
using System.Text.RegularExpressions;
using PixelPdf.Ask.Helpers;
using PixelPdf.Pdf;
using SkiaSharp;
using static PixelPdf.Ask.Helpers.Schema;

namespace PixelPdf.Ask;

/// <summary>
/// Has the chosen helper read what the reader wrote with the pen. It gets the strokes alone, without the page, because a model
/// that sees the page guesses the answer instead of reading the letter.
/// </summary>
public static partial class Handwriting
{
    const double Across = 5,
        Down = 3,
        Smallest = 6,
        LineHeight = 9,
        LineWidth = 25;
    const int MostGroups = 24,
        TokensEach = 60,
        Zoom = 5,
        Edge = 60,
        Pen = 9,
        SheetWidth = 1200,
        NumberSize = 34;
    const string Task =
        "This picture shows pen strokes that a reader made in a book. They are either writing (a letter, a word or a number) or a sign (a tick, a cross, an arrow, a line, a circle). Say which. If it is writing, copy it exactly and keep capitals. If you cannot read it, the kind is \"unclear\".";
    const string Sheet =
        "This picture shows several groups of pen strokes that a reader made in a book, each in its own box with a printed grey number at the top left. Each group is either writing (a letter, a word or a number) or a sign (a tick, a cross, an arrow, a line, a circle). Say for each number which it is: the kind is \"writing\" or \"sign\". If it is writing, copy the strokes exactly and keep capitals. If you cannot read it, the kind is \"unclear\". Do not copy the grey numbers and do not guess from the other boxes.";

    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} .,:/%£$€'’-]{0,40}$")]
    private static partial Regex Writing();

    /// <summary>The annotations of a page, with those that are handwriting put together and turned into words. Say is told how far it is.</summary>
    public static async Task<List<Mark>> Read(Helper helper, IReadOnlyList<Mark> marks, PageText text, Action<string> say, CancellationToken stop)
    {
        var groups = Groups(marks).Take(MostGroups).ToList();
        if (groups.Count == 0)
            return [.. marks];
        var words = helper.Room > 1 ? await Together(helper, groups, say, stop) : await OneByOne(helper, groups, say, stop);
        var all = marks.ToList();
        foreach (var (group, written) in groups.Zip(words))
        {
            if (written is null)
                continue;
            var bounds = Around(group);
            all.RemoveAll(group.Contains);
            all.Add(group[0] with { Kind = MarkKind.Text, Bounds = bounds, Text = written, Words = Deeds.Beside(bounds, text) });
        }
        return all;
    }

    static Area Around(List<Mark> group) => Area.Around(group.Select(m => m.Bounds));

    /// <summary>Strokes that lie together and may be writing. Lines, ticks and circles around printed words are not.</summary>
    public static List<List<Mark>> Groups(IEnumerable<Mark> marks)
    {
        var groups = new List<List<Mark>>();
        var strokes = marks.Where(m =>
            m.Kind == MarkKind.Ink
            && m.Strokes.Length > 0
            && m.Deed is not ("underlined" or "ticked")
            && !(m.Bounds.Height < LineHeight && m.Bounds.Width > LineWidth)
        );
        foreach (var m in strokes)
        {
            var near = groups.Where(g => g.Any(o => IsNear(o.Bounds, m.Bounds))).ToList();
            groups.RemoveAll(near.Contains);
            groups.Add([.. near.SelectMany(g => g), m]);
        }
        return [.. groups.Where(g => Around(g) is var a && (a.Width > Smallest || a.Height > Smallest))];
    }

    static bool IsNear(Area a, Area b) => a.X0 - Across < b.X1 && b.X0 - Across < a.X1 && a.Y0 - Down < b.Y1 && b.Y0 - Down < a.Y1;

    /// <summary>One question for each group. A small model mixes them up when it sees several.</summary>
    static async Task<List<string?>> OneByOne(Helper helper, List<List<Mark>> groups, Action<string> say, CancellationToken stop)
    {
        var all = new List<string?>();
        foreach (var group in groups)
        {
            say($"Reading your handwriting, {all.Count + 1} of {groups.Count}…");
            var shape = Shape(("kind", Text()), ("text", Text()));
            var reply = await helper.Ask([new("user", Task, Draw([group], false))], TokensEach, stop, shape);
            all.Add(In(reply, json => Words(json)));
        }
        return all;
    }

    /// <summary>One question for all groups, for helpers that take seconds to start.</summary>
    static async Task<List<string?>> Together(Helper helper, List<List<Mark>> groups, Action<string> say, CancellationToken stop)
    {
        say("Reading your handwriting…");
        var shape = Shape(("groups", List(Shape(("number", Text()), ("kind", Text()), ("text", Text())))));
        var reply = await helper.Ask([new("user", Sheet, Draw(groups, true))], TokensEach * groups.Count, stop, shape);
        var read = In(reply, json =>
            json.GetProperty("groups").EnumerateArray().GroupBy(g => g.GetProperty("number").ToString().Trim()).ToDictionary(g => g.Key, g => Words(g.First()))
        );
        return [.. groups.Select((_, i) => read?.GetValueOrDefault($"{i + 1}"))];
    }

    static T? In<T>(string reply, Func<JsonElement, T> find)
        where T : class?
    {
        try
        {
            using var json = JsonDocument.Parse(reply);
            return find(json.RootElement);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    static string? Words(JsonElement read)
    {
        var words = (read.GetProperty("text").GetString() ?? "").Trim(' ', '√', '✓', '.');
        return (read.GetProperty("kind").GetString() ?? "").StartsWith("writing", StringComparison.OrdinalIgnoreCase) && Writing().IsMatch(words)
            ? words
            : null;
    }

    /// <summary>The strokes in black on white, each group in a box of its own, row by row.</summary>
    static byte[] Draw(List<List<Mark>> groups, bool numbered)
    {
        var places = new List<SKRectI>();
        var (x, y, row) = (0, 0, 0);
        foreach (var area in groups.Select(Around))
        {
            var (wide, high) = ((int)(area.Width * Zoom) + 2 * Edge, (int)(area.Height * Zoom) + 2 * Edge);
            if (x > 0 && x + wide > SheetWidth)
                (x, y, row) = (0, y + row, 0);
            places.Add(SKRectI.Create(x, y, wide, high));
            (x, row) = (x + wide, Math.Max(row, high));
        }
        using var picture = new SKBitmap(places.Max(p => p.Right) + 1, places.Max(p => p.Bottom) + 1);
        using var canvas = new SKCanvas(picture);
        canvas.Clear(SKColors.White);
        using var pen = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Pen,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            IsAntialias = true,
        };
        using var grey = new SKPaint { Color = SKColors.Gray, IsAntialias = true };
        using var frame = new SKPaint { Color = SKColors.LightGray, Style = SKPaintStyle.Stroke };
        using var font = new SKFont { Size = NumberSize };
        for (var n = 0; n < groups.Count; n++)
        {
            var (place, area) = (places[n], Around(groups[n]));
            if (numbered)
            {
                canvas.DrawRect(place, frame);
                canvas.DrawText($"{n + 1}", place.Left + 6, place.Top + NumberSize, font, grey);
            }
            foreach (var stroke in groups[n].SelectMany(m => m.Strokes))
            {
                using var line = new SKPath();
                for (var i = 0; i + 1 < stroke.Length; i += 2)
                {
                    var at = new SKPoint((float)(stroke[i] - area.X0) * Zoom + place.Left + Edge, (float)(stroke[i + 1] - area.Y0) * Zoom + place.Top + Edge);
                    if (i == 0)
                        line.MoveTo(at);
                    else
                        line.LineTo(at);
                }
                canvas.DrawPath(line, pen);
            }
        }
        using var image = SKImage.FromBitmap(picture);
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
}
