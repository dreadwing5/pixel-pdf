using System.Text.Json;
using System.Text.Json.Nodes;

namespace PixelPdf.Ask.Helpers;

public sealed class ClaudeCode() : CommandLine("claude", "Claude Code", "claude", "Anthropic")
{
    const string Search = "WebSearch";

    public override Task<List<string>> Models(CancellationToken stop) =>
        Task.FromResult(new List<string> { "claude-opus-5-6", "claude-sonnet-5-6", "claude-haiku-5-5", "claude-fable-5-2" });

    protected override IEnumerable<string> Arguments(IReadOnlyList<Message> talk, string folder, bool web) =>
        [
            "-p",
            "--input-format",
            "stream-json",
            "--output-format",
            "stream-json",
            "--verbose",
            "--include-partial-messages",
            "--tools",
            web ? Search : "",
            .. web ? ["--allowed-tools", Search] : Array.Empty<string>(),
            "--safe-mode",
            "--strict-mcp-config",
            "--no-session-persistence",
            .. talk[0].Role == "system" ? ["--system-prompt", talk[0].Text] : Array.Empty<string>(),
            .. Model == "" ? Array.Empty<string>() : ["--model", Model],
        ];

    protected override string Input(IReadOnlyList<Message> talk)
    {
        var parts = new JsonArray();
        if (talk[^1].Picture is { } picture)
        {
            var source = new JsonObject
            {
                ["type"] = "base64",
                ["media_type"] = "image/png",
                ["data"] = Convert.ToBase64String(picture),
            };
            parts.Add((JsonNode)new JsonObject { ["type"] = "image", ["source"] = source });
        }
        parts.Add((JsonNode)new JsonObject { ["type"] = "text", ["text"] = AsText(talk.Where(m => m.Role != "system")) });
        var message = new JsonObject { ["role"] = "user", ["content"] = parts };
        return new JsonObject { ["type"] = "user", ["message"] = message }.ToJsonString() + "\n";
    }

    protected override string PieceIn(JsonElement line) =>
        Text(line, "type") switch
        {
            "stream_event" when Text(line, "event", "delta", "type") == "text_delta" => Text(line, "event", "delta", "text"),
            "result" when line.TryGetProperty("is_error", out var failed) && failed.ValueKind == JsonValueKind.True => throw Problem(Text(line, "result")),
            _ => "",
        };

    protected override string? SearchIn(JsonElement line)
    {
        if (
            Text(line, "type") != "assistant"
            || !line.GetProperty("message").TryGetProperty("content", out var parts)
            || parts.ValueKind != JsonValueKind.Array
        )
            return null;
        return parts
            .EnumerateArray()
            .Where(p => Text(p, "type") == "tool_use" && Text(p, "name") == Search)
            .Select(p => Text(p, "input", "query"))
            .FirstOrDefault();
    }
}
