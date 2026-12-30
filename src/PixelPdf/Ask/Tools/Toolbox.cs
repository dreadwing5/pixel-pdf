using System.Text.Json;
using System.Text.Json.Nodes;
using PixelPdf.Ask.Helpers;

namespace PixelPdf.Ask.Tools;

/// <summary>Something that an AI may do while it answers. It gives one line of words and gets text back.</summary>
public sealed record Tool(string Name, string About, string Takes, string TakesAbout, Func<string, CancellationToken, Task<string>> Use);

/// <summary>An AI's wish to use a tool. Given is JSON, as the AI wrote it.</summary>
public sealed record Call(string Id, string Name, string Given);

/// <summary>The tools for one answer. They only look things up: none of them can change or start anything.</summary>
public sealed class Toolbox(IReadOnlyList<Tool> tools)
{
    /// <summary>How often tools are used for one answer. A small model may go on looking for ever.</summary>
    public const int MostRounds = 3;

    /// <summary>The tools as Ollama and the OpenAI-style servers want to hear about them.</summary>
    public JsonArray Described() =>
        new([
            .. tools.Select(t =>
                (JsonNode)
                    new JsonObject
                    {
                        ["type"] = "function",
                        ["function"] = new JsonObject
                        {
                            ["name"] = t.Name,
                            ["description"] = t.About,
                            ["parameters"] = Schema.Shape((t.Takes, new JsonObject { ["type"] = "string", ["description"] = t.TakesAbout })),
                        },
                    }
            ),
        ]);

    /// <summary>Uses a tool. A problem is told to the AI as the result, so that it can go on without.</summary>
    public async Task<string> Use(Call call, CancellationToken stop)
    {
        if (tools.FirstOrDefault(t => t.Name == call.Name) is not { } tool)
            return $"There is no tool called {call.Name}.";
        try
        {
            using var given = JsonDocument.Parse(call.Given);
            var words =
                given.RootElement.ValueKind == JsonValueKind.Object
                && given.RootElement.TryGetProperty(tool.Takes, out var value)
                && value.ValueKind == JsonValueKind.String
                    ? value.GetString()!.Trim()
                    : "";
            return words == "" ? $"{tool.Takes} is missing." : await tool.Use(words, stop);
        }
        catch (Exception e)
            when (e is HttpRequestException or IOException or JsonException or KeyNotFoundException or UriFormatException
                || e is OperationCanceledException && !stop.IsCancellationRequested
            )
        {
            return "That did not work. Answer without it, and say that it could not be looked up.";
        }
    }
}
