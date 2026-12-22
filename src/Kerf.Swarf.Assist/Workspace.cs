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

    /// <summary>Where the maker's own table rows are kept (<see cref="MakersRows"/>): the app's preferences, or those in
    /// the data folder the command line was given; null where there are none to keep them in, and the tools say so. No
    /// default: a workspace that wraps another passes its on.</summary>
    IPreferences? Makers { get; }

    /// <summary>The document's folder, where it has one on a disk: what a file imported by path is kept relative to (D19).
    /// None for the graph open in the app, whose files a new import keeps in the document or by its full path.</summary>
    string? Folder => null;

    /// <summary>Whether each call works its file out afresh, so that asking again tries again what Kerf ran out of time for
    /// (C12): so for a file, not for the graph open in the app, whose store remembers the last try.</summary>
    bool Afresh => false;

    /// <summary>What the store says of something it did without being asked (<see cref="AppStore.Noticed"/>: sketches given
    /// the snapshot they owed), for a tool call during which it happened to say in its reply (<see cref="AssistantTools.Noting"/>).
    /// None where the workspace has no store of its own.</summary>
    event Action<string>? Noticed
    {
        add { }
        remove { }
    }
}

/// <summary>
/// A graph in memory, evaluated by the app's own store (C12, C15), so results and functions' previews are exactly as
/// the app shows them. The store's posted work runs when <see cref="Settle"/> pumps it, as a UI thread would.
/// </summary>
/// <remarks>
/// Nobody watches this store but the tool that made it (the command line, or <c>swarf mcp</c> on a file): there is no
/// banner and no maker. So every fault in Swarf's own code that its store raises, opening the graph, in a command, or in
/// the work <see cref="Settle"/> pumps, is kept here and thrown to the tool (<see cref="SwarfFaultException"/>), from the
/// constructor, <see cref="Apply"/> and <see cref="Settle"/>; and once one has been, the workspace's state can't be
/// trusted, so every later call throws it again and <see cref="GraphFiles.SaveIfEdited"/> refuses to save it. A tool's
/// reply is then the fault, and the maker's file is never written over with what a fault left.
/// </remarks>
public sealed class FileWorkspace : IWorkspace
{
    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly AppStore _store;
    private readonly List<SwarfFault> _faults = [];

    /// <param name="graph">The graph.</param>
    /// <param name="fileName">Its file's name, if it has one.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="evaluator">An evaluator to share, so results already worked out elsewhere (by another workspace on the
    /// same graph) are served from its cache rather than worked out again; a new one if null.</param>
    /// <param name="library">The tables a size chosen copies its row from (D18): Swarf's with the maker's own rows, as
    /// the app has them (<see cref="MakersRows"/>); Swarf's alone if null.</param>
    public FileWorkspace(Graph graph, string? fileName = null, Registry? registry = null, Evaluator? evaluator = null, TableLibrary? library = null)
        : this(graph, fileName, registry, evaluator, AppStore.StrictByDefault, library: library)
    {
    }

    /// <param name="graph">The graph.</param>
    /// <param name="fileName">Its file's name, if it has one.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="evaluator">An evaluator to share.</param>
    /// <param name="strict">Whether the store throws a fault's own exception on (the tests' stores, by default) or catches
    /// it and raises it, as on the command line: the tests of that net make one that isn't, without changing the rest.</param>
    /// <param name="open">The command that opens the graph, for those tests to make throw; Swarf's own otherwise.</param>
    /// <param name="library">The tables a size chosen copies its row from; Swarf's alone if null.</param>
    internal FileWorkspace(Graph graph, string? fileName, Registry? registry, Evaluator? evaluator, bool strict, Func<AppState, AppState>? open = null,
                           TableLibrary? library = null)
    {
        _store = new AppStore(_posted.Enqueue, registry, evaluator) { Strict = strict };
        _store.Faulted += _faults.Add;
        _store.Dispatch(open ?? (s => Commands.Opened(graph, fileName ?? "Untitled.swarf", library: library ?? s.Library) with { FileName = fileName }));
        // A graph that couldn't be opened is never left as an empty one for a tool to add to and save over the file.
        ThrowIfFaulted();
    }

    /// <summary>
    /// A file's graph, with the maker's own rows read from the desktop app's preferences in Swarf's data folder, as the
    /// app would copy them: so the same edit writes the same figures whichever way it comes (D18). What couldn't be read
    /// is given, to be said. Without a data folder, Swarf's rows alone, and none can be kept.
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="fileName">Its file's name.</param>
    /// <param name="dataFolder">Swarf's data folder (<see cref="DataFolder"/>), as the head was given it.</param>
    public static (FileWorkspace Workspace, string? Problem) ForFile(Graph graph, string? fileName, string? dataFolder)
    {
        if (dataFolder is null)
        {
            return (new FileWorkspace(graph, fileName), null);
        }

        var (library, preferences, problem) = MakersRows.ReadIn(dataFolder);
        return (new FileWorkspace(graph, fileName, library: library) { Makers = preferences }, problem);
    }

    public IPreferences? Makers { get; private init; }

    /// <summary>The file's folder (<see cref="IWorkspace.Folder"/>), set by <see cref="GraphFiles.Work(string, Func{FileWorkspace, Task{string}}, string?, CancellationToken)"/>.</summary>
    public string? Folder { get; set; }

    public bool Afresh => true;

    public Registry Registry => _store.Registry;

    public AppState State => _store.State;

    public event Action<string>? Noticed
    {
        add => _store.Noticed += value;
        remove => _store.Noticed -= value;
    }

    /// <summary>The faults in Swarf's own code this workspace's store has raised: none, unless the workspace is broken.</summary>
    public IReadOnlyList<SwarfFault> Faults => _faults;

    /// <summary>The store, for the tests of the net, which reach into its work.</summary>
    internal AppStore Store => _store;

    public void Apply(Func<AppState, AppState> command)
    {
        ThrowIfFaulted();
        _store.Dispatch(command);
        ThrowIfFaulted();
    }

    public async Task Settle(CancellationToken cancellationToken = default)
    {
        ThrowIfFaulted();
        while (!_store.Idle.IsCompleted || !_posted.IsEmpty)
        {
            while (_posted.TryDequeue(out var action))
            {
                action();
            }

            // Results arriving, a fill or giving up that met a fault: the tool must not reply with what is left.
            ThrowIfFaulted();
            if (!_store.Idle.IsCompleted)
            {
                await Task.WhenAny(_store.Idle, Task.Delay(5, cancellationToken)).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private void ThrowIfFaulted()
    {
        if (_faults.Count > 0)
        {
            throw new SwarfFaultException(_faults[0]);
        }
    }

    /// <summary>A node's result, once settled.</summary>
    public Value? ResultOf(NodeId id) => State.ResultOf(id);
}
