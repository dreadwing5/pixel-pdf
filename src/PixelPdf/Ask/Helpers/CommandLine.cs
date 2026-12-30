using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using PixelPdf.Ask.Tools;

namespace PixelPdf.Ask.Helpers;

/// <summary>
/// An AI that the reader has as a command on this PC and is signed in to. It is started anew for each question, in an empty
/// folder, in its sandbox or without any tool but its web search, because the words of a book are not to be trusted with them.
/// </summary>
public abstract class CommandLine(string id, string name, string command, string company) : Helper
{
    protected const string PictureFile = "page.png";

    public override string Id => id;
    public override string Name => name;
    public override string Privacy =>
        $"Your question goes to {company} with the pages it is about, your annotations on them and a picture of one, on your own plan.";
    public override bool IsLocal => false;
    public override WebAccess Web => WebAccess.ByItself;
    public override string Away => $"No {name}";
    public override int Room => 4;

    /// <summary>What to start it with. The picture, if there is one, lies in the folder it is started in.</summary>
    protected abstract IEnumerable<string> Arguments(IReadOnlyList<Message> talk, string folder, bool web);

    /// <summary>What it reads from its standard input.</summary>
    protected abstract string Input(IReadOnlyList<Message> talk);

    /// <summary>The words of the answer in one line of what it writes. Throws when the line tells of a problem.</summary>
    protected abstract string PieceIn(JsonElement line);

    /// <summary>The words it searches the web for, when the line tells of that. They may be empty.</summary>
    protected virtual string? SearchIn(JsonElement line) => null;

    public override Task<string?> Connect(CancellationToken stop) =>
        Task.FromResult(Find(command) is null ? $"{Name} is not installed on this PC: there is no \"{command}\" command." : null);

    /// <summary>The place of a command. An app started from the desktop does not always get the terminal's list of places.</summary>
    static string? Find(string command)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(':')
            .Concat([$"{home}/.local/bin", $"{home}/.npm-global/bin", $"{home}/.bun/bin", "/usr/local/bin"])
            .Select(place => Path.Combine(place, command))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>A talk as one text, for commands that take nothing else.</summary>
    protected static string AsText(IEnumerable<Message> talk) =>
        string.Join("\n\n", talk.Select(m => m.Role == "assistant" ? $"Your answer was: {m.Text}" : m.Text));

    public override async IAsyncEnumerable<string> Stream(
        IReadOnlyList<Message> talk,
        int tokens,
        [EnumeratorCancellation] CancellationToken stop,
        WebTools? web = null
    )
    {
        var program = Find(command) ?? throw new InvalidOperationException($"{Name} is not installed on this PC.");
        var folder = Directory.CreateTempSubdirectory("pixel-pdf-").FullName;
        Process? running = null;
        try
        {
            if (talk[^1].Picture is { } picture)
                await File.WriteAllBytesAsync(Path.Combine(folder, PictureFile), picture, stop);
            var start = new ProcessStartInfo(program, Arguments(talk, folder, web is not null))
            {
                WorkingDirectory = folder,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
            };
            start.Environment["PATH"] = $"{Path.GetDirectoryName(program)}:{Environment.GetEnvironmentVariable("PATH")}";
            running = Process.Start(start) ?? throw new InvalidOperationException($"{Name} does not start.");
            var complaints = running.StandardError.ReadToEndAsync(stop);
            await running.StandardInput.WriteAsync(Input(talk).AsMemory(), stop);
            running.StandardInput.Close();
            var answered = false;
            while (await running.StandardOutput.ReadLineAsync(stop) is { } line)
            {
                if (!line.StartsWith('{'))
                    continue;
                using var json = JsonDocument.Parse(line);
                if (SearchIn(json.RootElement) is { } words)
                    web?.Tell(words);
                if (PieceIn(json.RootElement) is not { Length: > 0 } piece)
                    continue;
                answered = true;
                yield return piece;
            }
            if (!answered)
                throw new InvalidOperationException($"{Name} gave no answer. {(await complaints).Trim().Split('\n')[^1]}".Trim());
        }
        finally
        {
            if (running is { HasExited: false })
                running.Kill(true);
            running?.Dispose();
            Directory.Delete(folder, true);
        }
    }

    protected static string Text(JsonElement of, params string[] path)
    {
        foreach (var name in path)
            if (of.ValueKind != JsonValueKind.Object || !of.TryGetProperty(name, out of))
                return "";
        return of.ValueKind == JsonValueKind.String ? of.GetString()! : "";
    }

    protected Exception Problem(string words) => new InvalidOperationException($"{Name}: {words}");
}
