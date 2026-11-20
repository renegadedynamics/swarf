using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// Holds the current <see cref="AppState"/> (C15) and runs commands against it, on the UI thread. When the graph
/// changes it starts evaluating the new graph (C12), cancelling the run before, and posts each node's result back to the
/// UI thread as it arrives, so nodes still being worked out show as such and never show an older result.
/// </summary>
public sealed class AppStore
{
    private readonly Action<Action> _post;
    private readonly Evaluator _evaluator;
    private CancellationTokenSource? _run;
    private TaskCompletionSource _idle = Completed();

    /// <param name="post">Runs an action on the UI thread later (the app's dispatcher, in the app).</param>
    public AppStore(Action<Action> post, Registry? registry = null, Evaluator? evaluator = null)
    {
        _post = post;
        Registry = registry ?? Registry.Default;
        _evaluator = evaluator ?? new Evaluator(Registry);
    }

    public Registry Registry { get; }
    public AppState State { get; private set; } = AppState.Empty;

    /// <summary>Raised after every change, with the state before and after.</summary>
    public event Action<AppState, AppState>? Changed;

    /// <summary>Raised, with what to say, when an edit is refused because it would leave a graph whose file would be
    /// refused on opening: nothing changes, and the app says so.</summary>
    public event Action<string>? Refused;

    /// <summary>
    /// Whether a store throws on an edit that would leave a graph that can't be saved, rather than refusing it and
    /// saying so: set by the tests, so that every test that edits through a store is also a test that no edit can do that.
    /// </summary>
    public static bool StrictByDefault { get; set; }

    /// <summary>Whether this store throws on such an edit (<see cref="StrictByDefault"/>), or refuses it and raises
    /// <see cref="Refused"/>, as the app's does.</summary>
    public bool Strict { get; init; } = StrictByDefault;

    /// <summary>Finishes when the latest evaluation has finished (for tests and for saving thumbnails later).</summary>
    public Task Idle => _idle.Task;

    /// <summary>Runs a command. One that returns the same state changes nothing and raises nothing.</summary>
    public void Dispatch(Func<AppState, AppState> command)
    {
        var before = State;
        // Whatever the command, the selected node stays in sight: a node selected inside a collapsed block, or moved
        // into one, expands what holds it (C8, folding).
        var after = Commands.Reveal(command(before));
        if (ReferenceEquals(before, after))
        {
            return;
        }

        // No edit may leave a graph that can't be saved (the review of F3b): checked here, for every edit of the app's
        // and the assistants' alike (a state whose last undo step is the graph before it), before it is made. It is a
        // fault in Swarf if it happens, so it is refused and said, never made and found later when saving fails. A graph
        // put in whole (opened, or built by a test) isn't an edit, and one already refused stays editable: the rule is
        // that an edit never turns a graph that saves into one that doesn't. It costs well under a millisecond on the
        // largest example (EditCheckTests), so even a drag's many edits can afford it.
        if (Edited(before, after))
        {
            if (Core.Files.GraphFile.Fault(after.Graph, Registry) is not { } fault)
            {
                _good = after.Graph;
            }
            else if (ReferenceEquals(_good, before.Graph) || Core.Files.GraphFile.Fault(before.Graph, Registry) is null)
            {
                var said = $"Swarf didn't make that change: it would have left a graph it couldn't save. {fault} This is a fault in Swarf; please report it.";
                if (Strict)
                {
                    throw new InvalidOperationException(said);
                }

                Refused?.Invoke(said);
                return;
            }
        }

        if (!ReferenceEquals(before.Graph, after.Graph))
        {
            after = Commands.WithResults(after, after.Graph, new Dictionary<NodeId, Value>(), evaluating: true);
            State = after;
            Evaluate(after.Graph, after.Editing, after.PreviewWith, null);
        }
        else if (before.Editing != after.Editing || before.PreviewWith != after.PreviewWith)
        {
            // The same graph, previewed another way: the graph's results stay while the previews are worked out again.
            after = Commands.WithResults(after, after.Graph, after.Results, evaluating: true);
            State = after;
            Evaluate(after.Graph, after.Editing, after.PreviewWith, after.Results);
        }

        State = after;
        Changed?.Invoke(before, after);
    }

    /// <summary>
    /// The first good result fills what a selector couldn't work out when it was made (D6 of docs/format-4.md): once an
    /// evaluation's results are all in, every selector that has a rule and holds nothing of what it selected, and whose
    /// shape now has a result, is given what it selects (<see cref="Selectors.Remembered(AppState)"/>). The graph is
    /// amended where it stands: no undo step, and what the last edit said stays. The results stay too while the graph is
    /// worked out again, which costs next to nothing (a selection is cached by its shape and its rule, and neither
    /// changed) and takes the selectors' "not remembered" warnings away. It can't go round: what was filled has
    /// something to remember, and what couldn't be is left exactly as it was, so the next evaluation changes nothing.
    /// </summary>
    private void Remember()
    {
        var before = State;
        var after = Selectors.Remembered(before);
        if (ReferenceEquals(before, after))
        {
            return;
        }

        if (ReferenceEquals(_good, before.Graph))
        {
            _good = after.Graph; // a selector given what it selects saves as surely as it did without
        }

        after = Commands.WithResults(after, after.Graph, after.Results, evaluating: true);
        State = after;
        Evaluate(after.Graph, after.Editing, after.PreviewWith, after.Results);
        Changed?.Invoke(before, after);
    }

    // The last graph an edit was checked to leave saveable, so the next edit's check needn't check the graph before it.
    private Graph? _good;

    // Whether a state is an edit of the one before: its graph changed and the graph before is its last undo step.
    private static bool Edited(AppState before, AppState after) =>
        !ReferenceEquals(before.Graph, after.Graph) && after.History.Undo.Count > 0 && ReferenceEquals(after.History.Undo[^1].Graph, before.Graph);

    private void Evaluate(Graph graph, string? editing, NodeId? previewWith, IReadOnlyDictionary<NodeId, Value>? start)
    {
        _run?.Cancel();
        var run = new CancellationTokenSource();
        _run = run;
        if (_idle.Task.IsCompleted)
        {
            _idle = new TaskCompletionSource();
        }

        var idle = _idle;
        var results = start is null ? new Dictionary<NodeId, Value>() : new Dictionary<NodeId, Value>(start);
        // What each function's body was previewed with, known once the graph's calls have run: published with the last results.
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, Value>>? previewed = null;
        var gate = new object();
        void Publish(bool finished)
        {
            Dictionary<NodeId, Value> copy;
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, Value>>? inputs;
            lock (gate)
            {
                copy = new Dictionary<NodeId, Value>(results);
                inputs = finished ? previewed : null;
            }

            _post(() =>
            {
                if (!run.IsCancellationRequested)
                {
                    Dispatch(s => Commands.WithResults(s, graph, copy, evaluating: !finished, inputs));
                    if (finished && ReferenceEquals(State.Graph, graph))
                    {
                        // Every result is in: selectors that couldn't say what they selected when made can now. If any
                        // does, the graph is amended and worked out again, and that run is the one that goes idle.
                        Remember();
                    }
                }

                if (finished && ReferenceEquals(_run, run))
                {
                    idle.TrySetResult();
                }
            });
        }

        _ = Task.Run(async () =>
        {
            try
            {
                void OnResult(NodeResult r)
                {
                    lock (gate)
                    {
                        results[r.Node] = r.Value;
                    }

                    Publish(finished: false);
                }

                // The graph first, noting each call's inputs; then a preview of each function's body (C8), so its nodes
                // show results while it is edited: with the chosen call's inputs, or the first call's, or the defaults.
                // Node ids are unique across the graph, so the results merge.
                var calls = new System.Collections.Concurrent.ConcurrentDictionary<NodeId, CallInputs>();
                var graphResults = await _evaluator.Evaluate(graph, run.Token, OnResult, c => calls[c.Node] = c).ConfigureAwait(false);
                var with = new Dictionary<string, IReadOnlyDictionary<string, Value>>(StringComparer.Ordinal);
                var previews = graph.Functions.Select(f =>
                {
                    var call = Tree.PreviewCall(graph, f.Id, f.Id == editing ? previewWith : null);
                    var given = call is { } c && calls.TryGetValue(c, out var inputs) ? inputs.Inputs : null;
                    with[f.Id] = Selectors.PreviewInputs(f, given);
                    return _evaluator.Preview(graph, f, given, run.Token, OnResult);
                }).ToList();
                var all = graphResults.Concat((await Task.WhenAll(previews).ConfigureAwait(false)).SelectMany(d => d));
                lock (gate)
                {
                    previewed = with;
                    foreach (var (id, value) in all)
                    {
                        results[id] = value;
                    }
                }

                Publish(finished: true);
            }
            catch (OperationCanceledException) when (run.IsCancellationRequested)
            {
                // A newer edit replaced this run; its own run publishes.
            }
            catch (Exception e)
            {
                // Loud: the evaluator itself failed, so every node says so rather than showing nothing.
                lock (gate)
                {
                    foreach (var node in graph.AllNodes().Concat(graph.Functions.SelectMany(f => new Graph(f.Body).AllNodes())))
                    {
                        results.TryAdd(node.Id, new ErrorValue("swarf.evaluator-failed", "Swarf couldn't work this out.")
                        {
                            Try = "This is a fault in Swarf: please report it, with the file.",
                            Detail = e.Message,
                        });
                    }
                }

                Publish(finished: true);
            }
        });
    }

    private static TaskCompletionSource Completed()
    {
        var t = new TaskCompletionSource();
        t.SetResult();
        return t;
    }
}
