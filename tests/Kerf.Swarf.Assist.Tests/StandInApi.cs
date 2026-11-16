using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;

namespace Kerf.Swarf.Tests;

/// <summary>
/// A stand-in for the Messages API: answers each request with the next canned response, and keeps the requests, so the
/// whole path through the Anthropic SDK is exercised without the network or a key.
/// </summary>
internal sealed class StandInApi : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Queue<(int Status, string Body)> _responses = new();
    private readonly CancellationTokenSource _stop = new();

    public StandInApi()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Url = $"http://127.0.0.1:{port}";
        _listener.Prefixes.Add(Url + "/");
        _listener.Start();
        _ = Task.Run(Serve);
    }

    public string Url { get; }

    public List<JsonObject> Requests { get; } = [];

    public void Reply(string body, int status = 200) => _responses.Enqueue((status, body));

    /// <summary>When set, each reply waits for it to be released: to see what the panel shows while Claude works.</summary>
    public SemaphoreSlim? Held { get; set; }

    private async Task Serve()
    {
        while (!_stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            using var reader = new StreamReader(context.Request.InputStream);
            lock (Requests)
            {
                Requests.Add(JsonNode.Parse(reader.ReadToEnd())!.AsObject());
            }

            if (Held is { } held)
            {
                await held.WaitAsync(_stop.Token);
            }

            var (status, body) = _responses.Count > 0 ? _responses.Dequeue() : (500, """{"type":"error","error":{"type":"api_error","message":"no more canned responses"}}""");
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes(body);
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Close();
    }

    /// <summary>A response from Claude, as the API sends it.</summary>
    public static string Message(string stop, string content, int input = 1000, int output = 100, int cacheRead = 0, int searches = 0) =>
        "{\"id\":\"msg_1\",\"type\":\"message\",\"role\":\"assistant\",\"model\":\"claude-opus-5-5\",\"content\":[" + content + "]," +
        "\"stop_reason\":\"" + stop + "\",\"stop_sequence\":null,\"usage\":{\"input_tokens\":" + input + ",\"output_tokens\":" + output +
        ",\"cache_read_input_tokens\":" + cacheRead + ",\"cache_creation_input_tokens\":0" +
        (searches > 0 ? ",\"server_tool_use\":{\"web_search_requests\":" + searches + ",\"web_fetch_requests\":0}" : "") + "}}";
}
