using System.Text.Json;

namespace PixelPdf.Ask.Helpers;

public sealed class Antigravity() : CommandLine("agy", "Antigravity", "agy", "Google")
{
    // NOTE: whether its web search can be allowed alone is not known, because it has not been seen answering yet.
    public override WebAccess Web => WebAccess.None;

    protected override IEnumerable<string> Arguments(IReadOnlyList<Message> talk, string folder, bool web) =>
        [
            "--print",
            talk[^1].Picture is null
                ? AsText(talk)
                : $"{AsText(talk)}\n\nThe attached image is the file {Path.Combine(folder, PictureFile)}. Look at nothing else.",
            "--add-dir",
            folder,
            "--sandbox",
            "--disable-slash-commands",
            "--output-format",
            "stream-json",
            .. Model == "" ? Array.Empty<string>() : ["--model", Model],
        ];

    protected override string Input(IReadOnlyList<Message> talk) => "";

    protected override string PieceIn(JsonElement line) =>
        Text(line, "event") != "result" ? ""
        : Text(line, "result", "error") is { Length: > 0 } problem
            ? throw Problem(problem.StartsWith("authentication") ? "not signed in. Run \"agy\" in a terminal once to sign in." : problem)
        : Text(line, "result", "response");
}
