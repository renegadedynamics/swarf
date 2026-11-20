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

        var edited = !ReferenceEquals(before.Graph, after.Graph);
        if (edited)
        {
            // A graph that turns up holding a selector whose debt was paid since (a node pasted from before the fill, a
            // drag begun before it and dropped after) is given what was paid, here, before it is anything's graph: a
            // paid debt is never owed again, to be paid by a later and different graph.
            var filled = Selectors.Filled(after.Graph, Paid);
            if (!ReferenceEquals(filled, after.Graph))
            {
                after = after with { Graph = filled, Saved = ReferenceEquals(after.Saved, after.Graph) ? filled : after.Saved };
            }
        }

        // The count of edits is the store's to keep: a command that builds a state anew (a file opened) doesn't reset it.
        after = after with { Edits = edited ? before.Edits + 1 : before.Edits };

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

        if (edited)
        {
            after = Commands.WithResults(after, after.Graph, new Dictionary<NodeId, Value>(), evaluating: true, new Dictionary<SelectorPlace, Value>());
            State = after;
            Owe(after.Graph);
            Evaluate(after.Graph, after.Editing, after.PreviewWith, null, null);
        }
        else if (before.Editing != after.Editing || before.PreviewWith != after.PreviewWith)
        {
            // The same graph, previewed another way: the graph's results stay while the previews are worked out again.
            after = Commands.WithResults(after, after.Graph, after.Results, evaluating: true);
            State = after;
            Evaluate(after.Graph, after.Editing, after.PreviewWith, after.Results, after.Selections);
        }

        State = after;
        Changed?.Invoke(before, after);
        if (edited)
        {
            // Once the edit is made and said: start on what its graph is owed, if nothing earlier is being settled.
            Pump();
        }
    }

    // ----- What selectors are owed, and paying it (D6 of docs/format-4.md; the rules are Selectors')
    //
    // The invariant, which the tests of the store hold it to:
    //
    //   A selector that remembers nothing is paid what it selects by the EARLIEST graph, in the order the store was
    //   given them, in which it gives a good selection: from that graph's own evaluation, whatever has been
    //   dispatched since. So an edit made before the results arrive can never get in ahead and have a changed
    //   selection remembered as the right one.
    //
    // How: every graph that becomes the shown one while holding an unpaid debt is queued (_owing), oldest first, and
    // each is evaluated whole, in turn, by an evaluation no later edit cancels (the evaluator shares its work with
    // the run that shows results, so this costs what the edit changed and no more). When the head of the queue has
    // settled, what it pays goes into the ledger (_paid), and the ledger is applied to every graph the state holds:
    // the shown one, the saved one, each undo and redo step. A graph the head couldn't pay (the shape failed there)
    // passes its debt to the next in the queue. One evaluation at a time, so a long drag over a selector that can't
    // be paid queues graphs and never piles up work.
    //
    // Paying is a fill, not an edit: no undo step, the document no more changed than it was (AppState.Dirty), the
    // count of edits untouched (AppState.Edits), and what the last edit said left exactly as it was.

    // What each debt was paid. Weak, so a selector long gone takes its entry with it.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Owed, Core.Selection.Expectation> _paid = new();

    // The graphs owed an evaluation, oldest first; and the one for the graph now shown, if it owes.
    private readonly List<Owing> _owing = [];
    private Owing? _current;

    private sealed class Owing(Graph graph)
    {
        public Graph Graph { get; } = graph;
        public bool Running { get; set; }
        public Selectors.Evaluation? Evaluation { get; set; }
        public bool Done { get; set; }
    }

    private Core.Selection.Expectation? Paid(Owed owed) => _paid.TryGetValue(owed, out var expect) ? expect : null;

    /// <summary>
    /// A graph with what this store has paid given to the selectors in it that are still owed it: for a graph made
    /// from an older state (a drag's preview, begun before a fill arrived) that is about to be compared with the one
    /// shown. <see cref="Dispatch"/> does the same to every graph it is given.
    /// </summary>
    public Graph Filled(Graph graph) => Selectors.Filled(graph, Paid);

    // A graph that has just become the shown one: queued if any selector in it is owed and unpaid. (What the store
    // has paid was given to it on its way in, so what it still owes is unpaid.)
    private void Owe(Graph graph)
    {
        _current = null;
        if (Selectors.Owes(graph))
        {
            _current = new Owing(graph);
            _owing.Add(_current);
        }
    }

    // Settles the queue as far as it can be: the head paid from its evaluation once that is in, or its evaluation
    // started; then whatever was paid applied to the state.
    private void Pump()
    {
        var paid = false;
        var waited = _current is { Done: false };
        while (_owing.Count > 0)
        {
            var head = _owing[0];
            if (head.Evaluation is { } evaluation)
            {
                foreach (var (owed, expect) in Selectors.Payments(head.Graph, evaluation.Selections.GetValueOrDefault))
                {
                    // A debt an earlier graph paid stays as that graph paid it.
                    paid |= _paid.TryAdd(owed, expect);
                }
            }
            else if (Selectors.Owes(head.Graph, owed => Paid(owed) is not null))
            {
                if (!head.Running)
                {
                    head.Running = true;
                    Settle(head);
                }

                break;
            }

            head.Done = true;
            _owing.RemoveAt(0);
        }

        if (paid)
        {
            Fill();
        }
        else if (waited && _current is { Done: true } && _shown is { } shown && ReferenceEquals(shown.Graph, State.Graph))
        {
            // The shown graph has settled and couldn't pay what it owes: its results, held back while the answer was
            // on its way, are shown as they are, warning that nothing is remembered.
            Dispatch(s => Commands.WithResults(s, shown.Graph, shown.Results, evaluating: false, shown.Selections));
        }

        Idled();
    }

    // Evaluates a queued graph whole, off the UI thread, and comes back with what it gave. Never cancelled by an edit:
    // that is the point of it.
    private void Settle(Owing owing)
    {
        _ = Task.Run(async () =>
        {
            Selectors.Evaluation evaluation;
            try
            {
                evaluation = await Selectors.Evaluated(owing.Graph, _evaluator).ConfigureAwait(false);
            }
            catch (Exception)
            {
                // The evaluator itself failed: nothing is paid, the debt passes on, and the run that shows results says
                // what went wrong on every node.
                evaluation = new Selectors.Evaluation(new Dictionary<NodeId, Value>(), new Dictionary<SelectorPlace, Value>());
            }

            _post(() =>
            {
                owing.Evaluation = evaluation;
                Pump();
            });
        });
    }

    // What was paid, given to every graph the state holds. Where the shown graph is one of them it is worked out
    // again, which costs next to nothing (a selection is cached by its shape and its rule, and neither changed) and
    // brings back the nodes that were held back, now with nothing to warn of.
    private void Fill()
    {
        var before = State;
        var after = Selectors.Filled(before, Paid);
        if (ReferenceEquals(before, after))
        {
            return;
        }

        if (ReferenceEquals(before.Graph, after.Graph))
        {
            State = after; // only the history, or the saved graph
            Changed?.Invoke(before, after);
            return;
        }

        if (ReferenceEquals(_good, before.Graph))
        {
            _good = after.Graph; // a selector given what it selects saves as surely as it did without
        }

        after = Commands.WithResults(after, after.Graph, Withheld(after.Results), evaluating: true);
        State = after;
        Evaluate(after.Graph, after.Editing, after.PreviewWith, after.Results, after.Selections);
        Changed?.Invoke(before, after);
    }

    // No warning while the answer is on its way: while the shown graph waits to be paid, a node whose result warns
    // that a selector remembers nothing is shown as being worked out, like any stale result. Once the graph has
    // settled, what still remembers nothing says so.
    private bool Waiting => _current is { Done: false };

    private static IReadOnlyDictionary<NodeId, Value> Withheld(IReadOnlyDictionary<NodeId, Value> results) =>
        results.Any(r => NotRemembered(r.Value))
            ? results.Where(r => !NotRemembered(r.Value)).ToDictionary(r => r.Key, r => r.Value)
            : results;

    private static bool NotRemembered(Value value) => value.Warnings.Any(w => w.Code == BuiltIn.NotRemembered);

    // The last results a finished run gave for the shown graph, whole: what is shown once nothing is held back.
    private (Graph Graph, IReadOnlyDictionary<NodeId, Value> Results, IReadOnlyDictionary<SelectorPlace, Value> Selections)? _shown;

    // Idle: the run that shows results has finished, and nothing is owed an evaluation.
    private bool _finished = true;

    private void Idled()
    {
        if (_finished && _owing.Count == 0)
        {
            _idle.TrySetResult();
        }
    }

    // The last graph an edit was checked to leave saveable, so the next edit's check needn't check the graph before it.
    private Graph? _good;

    // Whether a state is an edit of the one before: its graph changed and the graph before is its last undo step.
    private static bool Edited(AppState before, AppState after) =>
        !ReferenceEquals(before.Graph, after.Graph) && after.History.Undo.Count > 0 && ReferenceEquals(after.History.Undo[^1].Graph, before.Graph);

    private void Evaluate(Graph graph, string? editing, NodeId? previewWith, IReadOnlyDictionary<NodeId, Value>? start,
                          IReadOnlyDictionary<SelectorPlace, Value>? startSelections)
    {
        _run?.Cancel();
        var run = new CancellationTokenSource();
        _run = run;
        _finished = false;
        _shown = null;
        if (_idle.Task.IsCompleted)
        {
            _idle = new TaskCompletionSource();
        }

        var results = start is null ? new Dictionary<NodeId, Value>() : new Dictionary<NodeId, Value>(start);
        var selections = startSelections is null ? new Dictionary<SelectorPlace, Value>() : new Dictionary<SelectorPlace, Value>(startSelections);
        var gate = new object();
        void Publish(bool finished)
        {
            Dictionary<NodeId, Value> copy;
            Dictionary<SelectorPlace, Value> selected;
            lock (gate)
            {
                copy = new Dictionary<NodeId, Value>(results);
                selected = new Dictionary<SelectorPlace, Value>(selections);
            }

            _post(() =>
            {
                if (run.IsCancellationRequested)
                {
                    return;
                }

                if (finished)
                {
                    (_finished, _shown) = (true, (graph, copy, selected));
                }

                // While the shown graph waits to be paid, or owes anything and is still being worked out, it hasn't
                // settled: what would warn that nothing is remembered is held back.
                var waiting = Waiting || (!finished && _current is not null);
                Dispatch(s => Commands.WithResults(s, graph, waiting ? Withheld(copy) : copy, evaluating: !finished || waiting, selected));
                if (finished)
                {
                    Idled();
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

                void OnSelection(SelectorResult r)
                {
                    lock (gate)
                    {
                        selections[r.Place] = r.Value;
                    }
                }

                // The graph first, noting each call's inputs; then a preview of each function's body (C8), so its nodes
                // show results while it is edited: with the chosen call's inputs, or the first call's, or the defaults.
                // Node ids are unique across the graph, so the results merge.
                var calls = new System.Collections.Concurrent.ConcurrentDictionary<NodeId, CallInputs>();
                var graphResults = await _evaluator.Evaluate(graph, run.Token, OnResult, c => calls[c.Node] = c, OnSelection).ConfigureAwait(false);
                var previews = graph.Functions.Select(f =>
                {
                    var call = Tree.PreviewCall(graph, f.Id, f.Id == editing ? previewWith : null);
                    var given = call is { } c && calls.TryGetValue(c, out var inputs) ? inputs.Inputs : null;
                    return _evaluator.Preview(graph, f, given, run.Token, OnResult, OnSelection);
                }).ToList();
                var all = graphResults.Concat((await Task.WhenAll(previews).ConfigureAwait(false)).SelectMany(d => d));
                lock (gate)
                {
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
