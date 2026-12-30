using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PixelPdf.Data;

namespace PixelPdf.Ask.Helpers;

/// <summary>Any model behind the interface that LM Studio, llama.cpp, vLLM and Ollama share: /v1/chat/completions.</summary>
public sealed class LocalServer : Helper
{
    const int ConnectSeconds = 5,
        RoomToThink = 4;

    readonly HttpClient http = new() { Timeout = TimeSpan.FromMinutes(5) };
    List<string> all = [];
    bool blind;

    public override string Id => "server";
    public override string Name => "Local model";
    public override string Privacy =>
        IsLocal
            ? "Stays on this PC or in your own network. Works with LM Studio, llama.cpp, vLLM and Ollama."
            : "This address is not in your own network. Your question, the pages it is about and a picture of one go there.";
    public override bool IsLocal => IsNear(Store.Settings.Server);
    public override string Away => "Model off";
    public override string UsualModel => all.FirstOrDefault() ?? "";

    static string Address(string path) => $"{Store.Settings.Server.TrimEnd('/')}/{path}";

    /// <summary>Whether an address is this PC or one in the reader's own network.</summary>
    public static bool IsNear(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
            return true;
        if (!IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip))
            return !uri.Host.Contains('.') || uri.Host.EndsWith(".local") || uri.Host.EndsWith(".lan");
        var b = ip.GetAddressBytes();
        return IPAddress.IsLoopback(ip)
            || ip.IsIPv6LinkLocal
            || ip.IsIPv6UniqueLocal
            || ip.AddressFamily == AddressFamily.InterNetwork && (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and < 32);
    }

    public override void Reset() => (all, blind) = ([], false);

    public override async Task<string?> Connect(CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(ConnectSeconds));
        try
        {
            using var json = JsonDocument.Parse(await http.GetStringAsync(Address("models"), limit.Token));
            all = [.. json.RootElement.GetProperty("data").EnumerateArray().Select(m => m.GetProperty("id").GetString() ?? "")];
            return Model == "" ? "The server has no model loaded." : null;
        }
        catch (Exception e)
            when (e is HttpRequestException or UriFormatException or InvalidOperationException or JsonException or KeyNotFoundException
                || e is OperationCanceledException && !stop.IsCancellationRequested
            )
        {
            return $"No model answers at {Store.Settings.Server}. Start its server, or change the address in the settings.";
        }
    }

    public override async Task<List<string>> Models(CancellationToken stop) => await Connect(stop) is null ? all : [];

    static JsonObject Says(Message m)
    {
        if (m.Picture is null)
            return new() { ["role"] = m.Role, ["content"] = m.Text };
        var picture = new JsonObject { ["url"] = $"data:image/png;base64,{Convert.ToBase64String(m.Picture)}" };
        return new()
        {
            ["role"] = m.Role,
            ["content"] = new JsonArray(
                new JsonObject { ["type"] = "text", ["text"] = m.Text },
                new JsonObject { ["type"] = "image_url", ["image_url"] = picture }
            ),
        };
    }

    async Task<HttpResponseMessage> Send(IReadOnlyList<Message> talk, int tokens, bool stream, JsonObject? shape, CancellationToken stop)
    {
        while (true)
        {
            var body = new JsonObject
            {
                ["model"] = Model,
                ["messages"] = new JsonArray([.. talk.Select(m => Says(blind ? m with { Picture = null } : m))]),
                ["stream"] = stream,
                ["temperature"] = 0.1,
                ["max_tokens"] = tokens * RoomToThink,
            };
            if (shape is not null)
                body["response_format"] = new JsonObject
                {
                    ["type"] = "json_schema",
                    ["json_schema"] = new JsonObject
                    {
                        ["name"] = "answer",
                        ["strict"] = true,
                        ["schema"] = shape.DeepClone(),
                    },
                };
            var request = new HttpRequestMessage(HttpMethod.Post, Address("chat/completions"))
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            var reply = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop);
            if (reply.IsSuccessStatusCode)
                return reply;
            var problem = await reply.Content.ReadAsStringAsync(stop);
            reply.Dispose();
            // NOTE: many local models cannot see. The words of the page are enough for most questions, so those go on without the picture.
            if (blind || talk.All(m => m.Picture is null))
                throw new InvalidOperationException(ProblemIn(problem));
            blind = true;
        }
    }

    static string ProblemIn(string reply)
    {
        try
        {
            using var json = JsonDocument.Parse(reply);
            var error = json.RootElement.GetProperty("error");
            return (error.ValueKind == JsonValueKind.String ? error : error.GetProperty("message")).GetString() ?? reply;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return reply == "" ? "The local model gave no answer." : reply;
        }
    }

    public override async IAsyncEnumerable<string> Stream(IReadOnlyList<Message> talk, int tokens, [EnumeratorCancellation] CancellationToken stop)
    {
        const string Data = "data:",
            End = "[DONE]";
        using var reply = await Send(talk, tokens, true, null, stop);
        using var reader = new StreamReader(await reply.Content.ReadAsStreamAsync(stop));
        while (await reader.ReadLineAsync(stop) is { } line)
            if (line.StartsWith(Data) && line[Data.Length..].Trim() is var json && json != End && PieceIn(json) is { Length: > 0 } piece)
                yield return piece;
    }

    static string PieceIn(string line)
    {
        using var json = JsonDocument.Parse(line);
        if (json.RootElement.TryGetProperty("error", out _))
            throw new InvalidOperationException(ProblemIn(line));
        return
            json.RootElement.TryGetProperty("choices", out var choices)
            && choices.GetArrayLength() > 0
            && choices[0].TryGetProperty("delta", out var delta)
            && delta.TryGetProperty("content", out var words)
            ? words.GetString() ?? ""
            : "";
    }

    public override async Task<string> Ask(IReadOnlyList<Message> talk, int tokens, CancellationToken stop, JsonObject? shape = null)
    {
        using var reply = await Send(talk, tokens, false, shape, stop);
        using var json = JsonDocument.Parse(await reply.Content.ReadAsStringAsync(stop));
        var answer = json.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
        return shape is null ? answer : JsonIn(answer);
    }
}
