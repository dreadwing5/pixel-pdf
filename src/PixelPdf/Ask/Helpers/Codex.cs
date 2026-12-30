using System.Text.Json;

namespace PixelPdf.Ask.Helpers;

public sealed class Codex() : CommandLine("codex", "Codex", "codex", "OpenAI")
{
    // NOTE: the reader's own settings for Codex are for programming. They may name a model that is gone, or tools that a book must not reach.
    protected override IEnumerable<string> Arguments(IReadOnlyList<Message> talk, string folder, bool web) =>
        [
            "exec",
            .. talk[^1].Picture is null ? Array.Empty<string>() : ["--image", PictureFile],
            "--sandbox",
            "read-only",
            "--skip-git-repo-check",
            "--ephemeral",
            "--web-search",
            web ? "live" : "disabled",
            "--ignore-user-config",
            "--disable",
            "shell_tool",
            "--effort",
            "low",
            .. Model == "" ? Array.Empty<string>() : ["--model", Model],
            "--json",
            "-",
        ];

    protected override string Input(IReadOnlyList<Message> talk) => AsText(talk);

    protected override string PieceIn(JsonElement line) =>
        Text(line, "type") switch
        {
            "item.completed" when Text(line, "item", "type") == "agent_message" && Text(line, "item", "phase") != "commentary" => Text(line, "item", "text"),
            "turn.failed" => throw Problem(Text(line, "error", "message")),
            _ => "",
        };

    protected override string? SearchIn(JsonElement line) => Text(line, "item", "type") == "web_search" ? Text(line, "item", "query") : null;
}
