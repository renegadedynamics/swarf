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

    /// <summary>Runs a command against the state.</summary>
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
    /// <param name="library">The tables a size chosen copies its row from (D18): Swarf's with the maker's own rows, as
    /// the app has them (<see cref="MakersRows"/>); Swarf's alone if null.</param>
    public FileWorkspace(Graph graph, string? fileName = null, Registry? registry = null, Evaluator? evaluator = null, TableLibrary? library = null)
    {
        _store = new AppStore(_posted.Enqueue, registry, evaluator);
        _store.Dispatch(s => Commands.Opened(graph, fileName ?? "Untitled.swarf", library: library ?? s.Library) with { FileName = fileName });
    }

    /// <summary>
    /// A file's graph, with the maker's own rows read from the desktop app's preferences, as the app would copy them: so
    /// the same edit writes the same figures whichever way it comes (D18). What couldn't be read is given, to be said.
    /// </summary>
    public static (FileWorkspace Workspace, string? Problem) ForFile(Graph graph, string? fileName)
    {
        var (library, problem) = MakersRows.ForThisUserRead();
        return (new FileWorkspace(graph, fileName, library: library), problem);
    }

    public Registry Registry => _store.Registry;

    public AppState State => _store.State;

    public void Apply(Func<AppState, AppState> command) => _store.Dispatch(command);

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
