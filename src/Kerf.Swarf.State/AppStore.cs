using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>
/// Holds the current <see cref="AppState"/> (C15) and runs commands against it, on the UI thread. When the sheet
/// changes it starts evaluating the new sheet (C12), cancelling the run before, and posts each row's result back to the
/// UI thread as it arrives, so rows still being worked out show as such and never show an older result.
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
        // Whatever the command, the selected row stays in sight: a row selected inside a collapsed block, or moved
        // into one, expands what holds it (C8, folding).
        var after = Commands.Reveal(command(before));
        if (ReferenceEquals(before, after))
        {
            return;
        }

        if (!ReferenceEquals(before.Sheet, after.Sheet))
        {
            after = Commands.WithResults(after, after.Sheet, new Dictionary<RowId, Value>(), evaluating: true);
            State = after;
            Evaluate(after.Sheet, after.Editing, after.PreviewWith, null);
        }
        else if (before.Editing != after.Editing || before.PreviewWith != after.PreviewWith)
        {
            // The same sheet, previewed another way: the sheet's results stay while the previews are worked out again.
            after = Commands.WithResults(after, after.Sheet, after.Results, evaluating: true);
            State = after;
            Evaluate(after.Sheet, after.Editing, after.PreviewWith, after.Results);
        }

        State = after;
        Changed?.Invoke(before, after);
    }

    private void Evaluate(Sheet sheet, string? editing, RowId? previewWith, IReadOnlyDictionary<RowId, Value>? start)
    {
        _run?.Cancel();
        var run = new CancellationTokenSource();
        _run = run;
        if (_idle.Task.IsCompleted)
        {
            _idle = new TaskCompletionSource();
        }

        var idle = _idle;
        var results = start is null ? new Dictionary<RowId, Value>() : new Dictionary<RowId, Value>(start);
        var gate = new object();
        void Publish(bool finished)
        {
            Dictionary<RowId, Value> copy;
            lock (gate)
            {
                copy = new Dictionary<RowId, Value>(results);
            }

            _post(() =>
            {
                if (!run.IsCancellationRequested)
                {
                    Dispatch(s => Commands.WithResults(s, sheet, copy, evaluating: !finished));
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
                void OnResult(RowResult r)
                {
                    lock (gate)
                    {
                        results[r.Row] = r.Value;
                    }

                    Publish(finished: false);
                }

                // The sheet first, noting each call's inputs; then a preview of each function's body (C8), so its rows
                // show results while it is edited: with the chosen call's inputs, or the first call's, or the defaults.
                // Row ids are unique across the sheet, so the results merge.
                var calls = new System.Collections.Concurrent.ConcurrentDictionary<RowId, CallInputs>();
                var sheetResults = await _evaluator.Evaluate(sheet, run.Token, OnResult, c => calls[c.Row] = c).ConfigureAwait(false);
                var previews = sheet.Functions.Select(f =>
                {
                    var call = Tree.PreviewCall(sheet, f.Id, f.Id == editing ? previewWith : null);
                    var given = call is { } c && calls.TryGetValue(c, out var inputs) ? inputs.Inputs : null;
                    return _evaluator.Preview(sheet, f, given, run.Token, OnResult);
                });
                var all = sheetResults.Concat((await Task.WhenAll(previews).ConfigureAwait(false)).SelectMany(d => d));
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
                // Loud: the evaluator itself failed, so every row says so rather than showing nothing.
                lock (gate)
                {
                    foreach (var row in sheet.AllRows().Concat(sheet.Functions.SelectMany(f => new Sheet(f.Body).AllRows())))
                    {
                        results.TryAdd(row.Id, new ErrorValue("swarf.evaluator-failed", $"Swarf couldn't work this out: {e.Message}"));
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
