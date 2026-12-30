using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PixelPdf.Data;

namespace PixelPdf.Ask;

/// <summary>Talks to Qwen in Ollama on the RTX laptop, through a private SSH tunnel that is opened when needed.</summary>
public sealed class Qwen : IDisposable
{
    // NOTE: 5632 tokens is the largest context that keeps the 9B model wholly on the 8 GB GPU; more is about three times slower.
    const int ContextTokens = 5632,
        ConnectSeconds = 12,
        QuestionCheckMs = 300;

    public static Qwen Shared { get; } = new();

    readonly HttpClient http = new() { BaseAddress = new Uri($"http://127.0.0.1:{Store.Settings.LocalPort}"), Timeout = TimeSpan.FromMinutes(5) };
    readonly SemaphoreSlim connecting = new(1, 1);
    readonly List<Process> tunnels = [];
    int questions;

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

    /// <summary>Opens the tunnel, and starts Ollama on the laptop if the tunnel alone finds nobody.</summary>
    public async Task<bool> Connect(CancellationToken stop)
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

    public static JsonObject Says(string role, string text, byte[]? picture = null)
    {
        var m = new JsonObject { ["role"] = role, ["content"] = text };
        if (picture is not null)
            m["images"] = new JsonArray(JsonValue.Create(Convert.ToBase64String(picture)));
        return m;
    }

    static StringContent Body(IEnumerable<JsonObject> messages, bool stream, int tokens, double temperature, JsonNode? format)
    {
        var body = new JsonObject
        {
            ["model"] = Store.Settings.Model,
            ["messages"] = new JsonArray([.. messages]),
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
        if (format is not null)
            body["format"] = format;
        return new(body.ToJsonString(), Encoding.UTF8, "application/json");
    }

    static string Reply(string line)
    {
        using var json = JsonDocument.Parse(line);
        if (json.RootElement.TryGetProperty("error", out var error))
            throw new InvalidOperationException(error.GetString());
        return json.RootElement.GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    public async Task<string> Ask(IEnumerable<JsonObject> messages, int tokens, CancellationToken stop, double temperature = 0, JsonNode? format = null)
    {
        using var body = Body(messages, false, tokens, temperature, format);
        using var r = await http.PostAsync("/api/chat", body, stop);
        return Reply(await r.Content.ReadAsStringAsync(stop));
    }

    public async IAsyncEnumerable<string> Stream(IEnumerable<JsonObject> messages, int tokens, [EnumeratorCancellation] CancellationToken stop)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat") { Content = Body(messages, true, tokens, 0.1, null) };
        using var r = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stop);
        using var reader = new StreamReader(await r.Content.ReadAsStreamAsync(stop));
        while (await reader.ReadLineAsync(stop) is { } line)
            if (line != "")
                yield return Reply(line);
    }

    /// <summary>Lets a question go before the page study, which keeps the GPU busy for hours.</summary>
    public async Task First(Func<Task> question)
    {
        Interlocked.Increment(ref questions);
        try
        {
            await question();
        }
        finally
        {
            Interlocked.Decrement(ref questions);
        }
    }

    public async Task WaitForQuestions(CancellationToken stop)
    {
        while (Volatile.Read(ref questions) > 0)
            await Task.Delay(QuestionCheckMs, stop);
    }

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

    public void Dispose()
    {
        CloseTunnels();
        http.Dispose();
    }
}
