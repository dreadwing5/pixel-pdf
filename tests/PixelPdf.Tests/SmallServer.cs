using System.Net;
using System.Net.Sockets;
using System.Text;
using PixelPdf.Data;

namespace PixelPdf.Tests;

/// <summary>Stands in for a local model. It is the server in the settings, so tests with it run one after the other.</summary>
sealed class SmallServer : IDisposable
{
    public const string Alone = "One local model";

    readonly HttpListener server = new();

    public int Port { get; }

    /// <summary>What was asked, without the questions for the list of models.</summary>
    public List<string> Asked { get; } = [];

    public SmallServer(Func<string, (int Status, string Reply)> answer)
    {
        using var free = new TcpListener(IPAddress.Loopback, 0);
        free.Start();
        Port = ((IPEndPoint)free.LocalEndpoint).Port;
        free.Stop();
        server.Prefixes.Add($"http://127.0.0.1:{Port}/");
        server.Start();
        Store.Settings.Server = $"http://127.0.0.1:{Port}/v1/";
        _ = Serve(answer);
    }

    async Task Serve(Func<string, (int Status, string Reply)> answer)
    {
        try
        {
            while (true)
            {
                var call = await server.GetContextAsync();
                var body = await new StreamReader(call.Request.InputStream).ReadToEndAsync();
                var (status, reply) = (200, """{"data":[{"id":"small-model"}]}""");
                if (call.Request.HttpMethod == "POST")
                {
                    Asked.Add(body);
                    (status, reply) = answer(body);
                }
                call.Response.StatusCode = status;
                call.Response.Close(Encoding.UTF8.GetBytes(reply), true);
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException) { }
    }

    public void Dispose() => server.Close();
}
