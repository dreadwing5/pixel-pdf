using System.Text.Json.Nodes;

namespace PixelPdf.Ask.Helpers;

/// <summary>Describes the JSON that a helper must answer in.</summary>
public static class Schema
{
    public static JsonObject Text() => new() { ["type"] = "string" };

    public static JsonObject Truth() => new() { ["type"] = "boolean" };

    public static JsonObject List(JsonNode of) => new() { ["type"] = "array", ["items"] = of };

    public static JsonObject Shape(params (string Name, JsonNode Type)[] parts)
    {
        var all = new JsonObject();
        foreach (var (name, type) in parts)
            all[name] = type;
        return new()
        {
            ["type"] = "object",
            ["properties"] = all,
            ["required"] = new JsonArray([.. parts.Select(p => (JsonNode)p.Name)]),
        };
    }
}
