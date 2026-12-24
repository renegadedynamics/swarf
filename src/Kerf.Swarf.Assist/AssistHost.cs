using System.IO.Pipes;
using ModelContextProtocol.Server;

namespace Kerf.Swarf.Assist;

/// <summary>
/// The desktop app's door for assistants (C21): an MCP server on a local pipe that only this user can open, working on
/// the graph open in Swarf. <c>swarf mcp</c>, which Claude Desktop and Claude Code start, passes their messages
/// through it. Nothing listens beyond this machine.
/// </summary>
public sealed class AssistHost : IAsyncDisposable
{
    private readonly string _pipe;
    private readonly Func<IWorkspace?> _live;
    private readonly string? _dataFolder;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<NamedPipeServerStream> _connected = [];
    private readonly Lock _gate = new();
    private Task? _listening;
    private int _closed;

    /// <param name="live">The open graph.</param>
    /// <param name="pipe">The pipe's name; <see cref="PipeName"/> unless a test gives another.</param>
    /// <param name="dataFolder">Swarf's data folder, for a tool given a file rather than the open graph (its preferences
    /// hold the maker's own rows); null for none.</param>
    public AssistHost(Func<IWorkspace?> live, string? pipe = null, string? dataFolder = null)
    {
        _live = live;
        _dataFolder = dataFolder;
        _pipe = pipe ?? PipeName;
    }

    /// <summary>The pipe Swarf listens on: one name per user (SWARF_ASSIST_PIPE overrides it, for tests).</summary>
    public static string PipeName => Environment.GetEnvironmentVariable("SWARF_ASSIST_PIPE") is { Length: > 0 } name ? name : $"swarf-assist-{Environment.UserName}";

    /// <summary>How many assistants are connected; raised on the listening thread when it changes.</summary>
    public int Connected
    {
        get
        {
            lock (_gate)
            {
                return _connected.Count;
            }
        }
    }

    public event Action<int>? ConnectedChanged;

    public void Start() => _listening ??= Task.Run(Listen);

    /// <summary>Disconnects every assistant (the maker's button). They may connect again.</summary>
    public void DisconnectAll()
    {
        lock (_gate)
        {
            foreach (var pipe in _connected)
            {
                pipe.Dispose();
            }
        }
    }

    private async Task Listen()
    {
        while (!_stop.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                pipe = new NamedPipeServerStream(_pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                                                 PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                // The name is taken, by another Swarf most likely: that one serves assistants.
                return;
            }

            // Not awaited: one assistant's connection, for as long as it lasts. Its going away is caught; anything else
            // ends that connection, which the assistant sees and the panel shows, and is written to the log when collected.
            _ = Serve(pipe);
        }
    }

    private async Task Serve(NamedPipeServerStream pipe)
    {
        lock (_gate)
        {
            _connected.Add(pipe);
        }

        ConnectedChanged?.Invoke(Connected);
        try
        {
            await using var server = McpServer.Create(new StreamServerTransport(pipe, pipe, "swarf"), McpTools.Options(_live, _dataFolder));
            await server.RunAsync(_stop.Token).ConfigureAwait(false);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or ObjectDisposedException)
        {
            // The assistant went away, or the maker disconnected it.
        }
        finally
        {
            lock (_gate)
            {
                _connected.Remove(pipe);
            }

            await pipe.DisposeAsync().ConfigureAwait(false);
            ConnectedChanged?.Invoke(Connected);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        await _stop.CancelAsync().ConfigureAwait(false);
        DisconnectAll();
        if (_listening is not null)
        {
            await _listening.ConfigureAwait(false);
        }

        _stop.Dispose();
    }
}
