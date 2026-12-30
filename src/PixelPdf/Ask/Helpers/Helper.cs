using System.Text;
using System.Text.Json.Nodes;
using PixelPdf.Ask.Tools;
using PixelPdf.Data;

namespace PixelPdf.Ask.Helpers;

/// <summary>One part of a talk. Role is "system", "user" or "assistant", and the picture is a PNG.</summary>
public sealed record Message(string Role, string Text, byte[]? Picture = null);

/// <summary>How a helper gets at the web: not at all, with the app's own tools, or with a search that it brings itself.</summary>
public enum WebAccess
{
    None,
    WithTools,
    ByItself,
}

/// <summary>An AI that can answer. The reader chooses one in the settings.</summary>
public abstract class Helper
{
    /// <summary>What the settings file calls it.</summary>
    public abstract string Id { get; }
    public abstract string Name { get; }

    /// <summary>Where a question and its pages go, for the reader to know before choosing.</summary>
    public abstract string Privacy { get; }

    /// <summary>Whether nothing leaves the reader's own computers. Only such a helper studies pages without being asked.</summary>
    public abstract bool IsLocal { get; }

    public virtual WebAccess Web => WebAccess.WithTools;

    /// <summary>A few words for when it cannot be reached.</summary>
    public abstract string Away { get; }

    /// <summary>What it answers with when the reader chose no model.</summary>
    public virtual string UsualModel => "";

    /// <summary>The models to choose from, or none when only the reader can know their names.</summary>
    public virtual Task<List<string>> Models(CancellationToken stop) => Task.FromResult(new List<string>());

    /// <summary>How many times more text than a small local model it can take in.</summary>
    public virtual int Room => 1;

    public string Model
    {
        get => Store.Settings.Models.GetValueOrDefault(Id) is { Length: > 0 } chosen ? chosen : UsualModel;
        set => Store.Settings.Models[Id] = value.Trim();
    }

    /// <summary>Gets it ready. Returns what is wrong when that fails, or null.</summary>
    public abstract Task<string?> Connect(CancellationToken stop);

    /// <summary>The answer in pieces, as they come. Web is given when the web may be searched for it.</summary>
    public abstract IAsyncEnumerable<string> Stream(IReadOnlyList<Message> talk, int tokens, CancellationToken stop, WebTools? web = null);

    /// <summary>The whole answer at once, as JSON when a shape is given.</summary>
    public virtual async Task<string> Ask(IReadOnlyList<Message> talk, int tokens, CancellationToken stop, JsonObject? shape = null)
    {
        if (shape is not null)
            talk =
            [
                .. talk.SkipLast(1),
                talk[^1] with
                {
                    Text = $"{talk[^1].Text}\n\nAnswer with JSON that fits this schema, and with nothing else:\n{shape.ToJsonString()}",
                },
            ];
        var answer = new StringBuilder();
        await foreach (var piece in Stream(talk, tokens, stop))
            answer.Append(piece);
        return shape is null ? answer.ToString() : JsonIn(answer.ToString());
    }

    /// <summary>The JSON in an answer that may have words or a code fence around it.</summary>
    public static string JsonIn(string answer) =>
        answer.IndexOf('{') is var from and >= 0 && answer.LastIndexOf('}') is var to && to > from ? answer[from..(to + 1)] : answer;

    /// <summary>Lets go of what was set up with the earlier settings.</summary>
    public virtual void Reset() { }
}
