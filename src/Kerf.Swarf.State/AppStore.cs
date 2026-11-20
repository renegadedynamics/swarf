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
        var gate = new object();
        void Publish(bool finished)
        {
            Dictionary<NodeId, Value> copy;
            lock (gate)
            {
                copy = new Dictionary<NodeId, Value>(results);
            }

            _post(() =>
            {
                if (!run.IsCancellationRequested)
                {
                    Dispatch(s => Commands.WithResults(s, graph, copy, evaluating: !finished));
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
                var previews = graph.Functions.Select(f =>
                {
                    var call = Tree.PreviewCall(graph, f.Id, f.Id == editing ? previewWith : null);
                    var given = call is { } c && calls.TryGetValue(c, out var inputs) ? inputs.Inputs : null;
                    return _evaluator.Preview(graph, f, given, run.Token, OnResult);
                });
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
