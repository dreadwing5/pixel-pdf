using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PixelPdf.Data;

namespace PixelPdf.Ask.Helpers;

/// <summary>A model in Ollama on the reader's other computer, through a private SSH tunnel that is opened when needed.</summary>
public sealed class LaptopOllama : Helper
{
    // NOTE: 5632 tokens is the largest context that keeps the 9B model wholly on the 8 GB GPU; more is about three times slower.
    const int ContextTokens = 5632,
        ConnectSeconds = 12;

    readonly HttpClient http = new() { BaseAddress = new Uri($"http://127.0.0.1:{Store.Settings.LocalPort}"), Timeout = TimeSpan.FromMinutes(5) };
    readonly SemaphoreSlim connecting = new(1, 1);
    readonly List<Process> tunnels = [];

    public override string Id => "laptop";
    public override string Name => "Ollama on the laptop";
    public override string Privacy => "Stays between this PC and your laptop.";
    public override bool IsLocal => true;
    public override string Away => "Laptop off";
    public override string UsualModel => "qwen3.5:9b";

    async Task<bool> Answers(CancellationToken stop)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var r = await http.GetAsync("/api/version", limit.Token);
            return r.IsSuccessStatusCode;
        }
        catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException && !stop.IsCancellationRequested)
        {
            return false;
        }
    }

    public override async Task<string?> Connect(CancellationToken stop) =>
        await Reach(stop) ? null : $"The laptop \"{Store.Settings.Laptop}\" does not answer. Turn it on, or choose another helper in the settings.";

    /// <summary>Opens the tunnel, and starts Ollama on the laptop if the tunnel alone finds nobody.</summary>
    async Task<bool> Reach(CancellationToken stop)
    {
        await connecting.WaitAsync(stop);
        try
        {
            if (await Answers(stop))
                return true;
            CloseTunnels();
            var laptop = Store.Settings.Laptop;
            string[][] commands =
            [
                [
                    "-N",
                    "-o",
                    "BatchMode=yes",
                    "-o",
                    "ConnectTimeout=8",
                    "-o",
                    "ServerAliveInterval=15",
                    "-o",
                    "ExitOnForwardFailure=yes",
                    "-L",
                    $"{Store.Settings.LocalPort}:127.0.0.1:11434",
                    "--",
                    laptop,
                ],
                [
                    "-o",
                    "BatchMode=yes",
                    "-o",
                    "ConnectTimeout=8",
                    "-o",
                    "ServerAliveInterval=15",
                    "--",
                    laptop,
                    "\"%LOCALAPPDATA%\\Programs\\Ollama\\ollama.exe\" serve",
                ],
            ];
            foreach (var command in commands)
            {
                var ssh = Process.Start(
                    new ProcessStartInfo("ssh", command)
                    {
                        RedirectStandardInput = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    }
                );
                if (ssh is null)
                    return false;
                ssh.OutputDataReceived += (_, _) => { };
                ssh.ErrorDataReceived += (_, _) => { };
                ssh.BeginOutputReadLine();
                ssh.BeginErrorReadLine();
                tunnels.Add(ssh);
                for (var i = 0; i < ConnectSeconds * 2; i++)
                {
                    await Task.Delay(500, stop);
                    if (await Answers(stop))
                        return true;
                    if (ssh.HasExited)
                        break;
                }
                if (tunnels[0].HasExited)
                    break;
            }
            CloseTunnels();
            return false;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
        finally
        {
            connecting.Release();
        }
    }

    public override async Task<List<string>> Models(CancellationToken stop)
    {
        if (!await Reach(stop))
            return [];
        using var json = JsonDocument.Parse(await http.GetStringAsync("/api/tags", stop));
        return [.. json.RootElement.GetProperty("models").EnumerateArray().Select(m => m.GetProperty("name").GetString() ?? "")];
    }

    static JsonObject Says(Message m)
    {
        var said = new JsonObject { ["role"] = m.Role, ["content"] = m.Text };
        if (m.Picture is not null)
            said["images"] = new JsonArray(JsonValue.Create(Convert.ToBase64String(m.Picture)));
        return said;
    }

    StringContent Body(IReadOnlyList<Message> talk, bool stream, int tokens, double temperature, JsonNode? shape)
    {
        var body = new JsonObject
        {
            ["model"] = Model,
            ["messages"] = new JsonArray([.. talk.Select(Says)]),
            ["stream"] = stream,
            ["think"] = false,
            ["keep_alive"] = "10m",
            ["options"] = new JsonObject
            {
                ["temperature"] = temperature,
                ["num_ctx"] = ContextTokens,
                ["num_predict"] = tokens,
            },
        };
        if (shape is not null)
            body["format"] = shape;
        return new(body.ToJsonString(), Encoding.UTF8, "application/json");
    }

    static string Reply(string line)
    {
        using var json = JsonDocument.Parse(line);
        if (json.RootElement.TryGetProperty("error", out var error))
            throw new InvalidOperationException(error.GetString());
        return json.RootElement.GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    public override async Task<string> Ask(IReadOnlyList<Message> talk, int tokens, CancellationToken stop, JsonObject? shape = null)
    {
        using var body = Body(talk, false, tokens, 0, shape);
        using var r = await http.PostAsync("/api/chat", body, stop);
        return Reply(await r.Content.ReadAsStringAsync(stop));
    }

    public override async IAsyncEnumerable<string> Stream(IReadOnlyList<Message> talk, int tokens, [EnumeratorCancellation] CancellationToken stop)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat") { Content = Body(talk, true, tokens, 0.1, null) };
        using var r = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop);
        using var reader = new StreamReader(await r.Content.ReadAsStreamAsync(stop));
        while (await reader.ReadLineAsync(stop) is { } line)
            if (line != "")
                yield return Reply(line);
    }

    public override void Reset() => CloseTunnels();

    void CloseTunnels()
    {
        foreach (var t in tunnels)
        {
            if (!t.HasExited)
                t.Kill();
            t.Dispose();
        }
        tunnels.Clear();
    }
}
