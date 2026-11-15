using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.App.State;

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

    /// <param name="post">Runs an action on the UI thread later (Avalonia's dispatcher in the app).</param>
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
        var after = command(before);
        if (ReferenceEquals(before, after))
        {
            return;
        }

        if (!ReferenceEquals(before.Sheet, after.Sheet))
        {
            after = Commands.WithResults(after, after.Sheet, new Dictionary<RowId, Value>(), evaluating: true);
            State = after;
            Evaluate(after.Sheet);
        }

        State = after;
        Changed?.Invoke(before, after);
    }

    private void Evaluate(Sheet sheet)
    {
        _run?.Cancel();
        var run = new CancellationTokenSource();
        _run = run;
        if (_idle.Task.IsCompleted)
        {
            _idle = new TaskCompletionSource();
        }

        var idle = _idle;
        var results = new Dictionary<RowId, Value>();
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

                // The sheet, and a preview of each function's body with its inputs' defaults (C8), so a function's rows
                // show results while it is edited. Row ids are unique across the sheet, so the results merge.
                var runs = sheet.Functions.Select(f => _evaluator.Preview(sheet, f, run.Token, OnResult)).Prepend(_evaluator.Evaluate(sheet, run.Token, OnResult));
                var all = (await Task.WhenAll(runs).ConfigureAwait(false)).SelectMany(d => d);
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
