using System.Collections.Concurrent;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Assist;

/// <summary>
/// Where the assistant tools work: the app's state, a way to change it (one command, one undo step), and the graph's
/// results once worked out. The command line works on a file in memory (<see cref="FileWorkspace"/>); the app, later,
/// on the open graph through its store.
/// </summary>
public interface IWorkspace
{
    Registry Registry { get; }

    AppState State { get; }

    /// <summary>Runs a command against the state. A fault in Swarf's own code while it runs is said by the store and
    /// thrown here as a <see cref="SwarfFaultException"/>, saying what it left changed, so a tool's reply can say so.</summary>
    void Apply(Func<AppState, AppState> command);

    /// <summary>Finishes when every node's result (and each function's preview) has been worked out.</summary>
    Task Settle(CancellationToken cancellationToken = default);
}

/// <summary>
/// A graph in memory, evaluated by the app's own store (C12, C15), so results and functions' previews are exactly as
/// the app shows them. The store's posted work runs when <see cref="Settle"/> pumps it, as a UI thread would.
/// </summary>
public sealed class FileWorkspace : IWorkspace
{
    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly AppStore _store;

    /// <param name="graph">The graph.</param>
    /// <param name="fileName">Its file's name, if it has one.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="evaluator">An evaluator to share, so results already worked out elsewhere (by another workspace on the
    /// same graph) are served from its cache rather than worked out again; a new one if null.</param>
    public FileWorkspace(Graph graph, string? fileName = null, Registry? registry = null, Evaluator? evaluator = null)
    {
        _store = new AppStore(_posted.Enqueue, registry, evaluator);
        _store.Dispatch(_ => Commands.Opened(graph, fileName ?? "Untitled.swarf") with { FileName = fileName });
    }

    public Registry Registry => _store.Registry;

    public AppState State => _store.State;

    public void Apply(Func<AppState, AppState> command)
    {
        if (_store.Dispatch(command) is { } fault)
        {
            throw new SwarfFaultException(fault);
        }
    }

    public async Task Settle(CancellationToken cancellationToken = default)
    {
        while (!_store.Idle.IsCompleted || !_posted.IsEmpty)
        {
            while (_posted.TryDequeue(out var action))
            {
                action();
            }

            if (!_store.Idle.IsCompleted)
            {
                await Task.WhenAny(_store.Idle, Task.Delay(5, cancellationToken)).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>A node's result, once settled.</summary>
    public Value? ResultOf(NodeId id) => State.ResultOf(id);
}
