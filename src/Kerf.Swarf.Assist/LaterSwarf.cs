using System.IO.Pipes;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Kerf.Swarf.Assist;

/// <summary>
/// Finds a Swarf that <c>swarf mcp</c> missed when it started (C21): one opened since, or one the machine was too busy
/// to answer from. Each call that needs the open graph looks again, and once Swarf is found is passed to it, as the
/// relay would have; calls that name a file are still done here. Only a call that would otherwise fail waits for the
/// look, and calls waiting at once share one. A call is sent to Swarf once at most: one that might have been carried out is never sent again, but said.
/// </summary>
public sealed class LaterSwarf : IAsyncDisposable
{
    /// <summary>The tools that need no graph at all: every other works on the open one unless given a file.</summary>
    private static readonly HashSet<string> NoGraph = new(StringComparer.Ordinal) { "operations", "new_graph" };

    private const string Again = "To reach the open graph again, reconnect the swarf server in your app (or start a new conversation); or give a .swarf file as `file`.";

    private readonly string _pipe;
    private readonly TimeSpan _look;
    private readonly TimeSpan _answer;
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _closing = new();
    private Task<McpClient?>? _looking;

    /// <param name="pipe">The pipe Swarf listens on (<see cref="AssistHost.PipeName"/>).</param>
    /// <param name="look">How long a call looks for Swarf; null for 2 seconds.</param>
    /// <param name="answer">How long a Swarf that's found has to say hello; null for 20 seconds.</param>
    public LaterSwarf(string pipe, TimeSpan? look = null, TimeSpan? answer = null)
    {
        _pipe = pipe;
        _look = look ?? TimeSpan.FromSeconds(2);
        _answer = answer ?? TimeSpan.FromSeconds(20);
    }

    /// <summary>Has these options' calls look for Swarf when they need the open graph.</summary>
    public McpServerOptions Join(McpServerOptions options)
    {
        options.Filters.Request.CallToolFilters.Add(next => async (request, cancellationToken) =>
            request.Params is { } call && NeedsTheOpenGraph(call)
                ? await Pass(call, cancellationToken).ConfigureAwait(false) ?? await next(request, cancellationToken).ConfigureAwait(false)
                : await next(request, cancellationToken).ConfigureAwait(false));
        return options;
    }

    private static bool NeedsTheOpenGraph(CallToolRequestParams call) =>
        !NoGraph.Contains(call.Name)
        && !(call.Arguments?.TryGetValue("file", out var file) is true && file.ValueKind is not (System.Text.Json.JsonValueKind.Null or System.Text.Json.JsonValueKind.Undefined));

    // The call's answer from Swarf; null where no Swarf is open, for the tool to say so itself.
    private async Task<CallToolResult?> Pass(CallToolRequestParams call, CancellationToken cancellationToken)
    {
        McpClient? swarf;
        try
        {
            swarf = await Find(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested && e is TimeoutException or IOException or McpException or OperationCanceledException)
        {
            // Found, but it never got as far as taking the call: safe to ask again, and said so.
            return Error("Swarf is open but didn't answer, so nothing was done. Call again: each call looks for it afresh.");
        }

        if (swarf is null)
        {
            return null;
        }

        // The maker may have pressed Disconnect, which connecting again unasked would undo; so it's never done.
        if (swarf.Completion.IsCompleted)
        {
            return Error($"Swarf was closed, or the maker disconnected you from it, so nothing was done. {Again}");
        }

        try
        {
            return await swarf.CallToolAsync(new CallToolRequestParams { Name = call.Name, Arguments = call.Arguments }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested && e is not McpProtocolException)
        {
            return Error($"Swarf was closed, or the maker disconnected you from it, before it answered: \"{call.Name}\" may or may not have been carried out, " +
                         $"and wasn't tried again. Look at the graph before repeating it. {Again}");
        }
    }

    // Swarf once found; else the answer of the look under way, which every call waiting shares, or of a new one. A look is no one call's:
    // one that is cancelled leaves it to the rest.
    private Task<McpClient?> Find(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_looking is null || _looking.IsCompleted && !(_looking.IsCompletedSuccessfully && _looking.Result is not null))
            {
                _looking = Task.Run(Look, CancellationToken.None);
            }

            return _looking.WaitAsync(cancellationToken);
        }
    }

    private async Task<McpClient?> Look()
    {
        var pipe = new NamedPipeClientStream(".", _pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            await pipe.ConnectAsync(_look, _closing.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            return null;
        }

        try
        {
            using var slow = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
            slow.CancelAfter(_answer);
            return await McpClient.CreateAsync(new StreamClientTransport(pipe, pipe), new McpClientOptions { InitializationTimeout = _answer },
                                               cancellationToken: slow.Token).ConfigureAwait(false);
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static CallToolResult Error(string message) => new() { IsError = true, Content = [new TextContentBlock { Text = message }] };

    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync().ConfigureAwait(false);
        Task<McpClient?>? looking;
        lock (_gate)
        {
            looking = _looking;
        }

        if (looking is not null)
        {
            await ((Task)looking).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (looking.IsCompletedSuccessfully && await looking.ConfigureAwait(false) is { } swarf)
            {
                await swarf.DisposeAsync().ConfigureAwait(false);
            }
        }

        _closing.Dispose();
    }
}
