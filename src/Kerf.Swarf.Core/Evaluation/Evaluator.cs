using System.Diagnostics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Evaluation;

/// <summary>A row's result as it arrives (C12): the value, whether it came from the cache, and how long it took.</summary>
public sealed record RowResult(RowId Row, Value Value, bool FromCache, TimeSpan Time);

/// <summary>
/// Where the evaluator runs an operation (C6): on the thread pool by default; one thread in a single-threaded browser
/// build. The evaluator doesn't change with it.
/// </summary>
public delegate Task<Value> Scheduler(Func<Value> work, CancellationToken cancellationToken);

/// <summary>
/// Evaluates sheets (C12). Pure and cached by inputs: the key is the operation, its version and its argument values
/// (shapes by identity, the rest by value). Rows on independent paths run at once, as tasks, off the caller's thread.
/// Every row runs inside Kerf's <see cref="Cancellation.Use"/>, so cancelling stops Kerf's work within milliseconds.
/// A computation in progress is shared by every run that needs it and cancelled only when none still does, so a new
/// run for an edit, with the old one cancelled, carries on with what the edit didn't change.
/// </summary>
public sealed class Evaluator
{
    private readonly Registry _registry;
    private readonly Scheduler _schedule;
    private readonly object _lock = new();
    private readonly Dictionary<CacheKey, Value> _cache = [];
    private readonly Dictionary<CacheKey, Computation> _running = [];
    private long _computations;

    public Evaluator(Registry? registry = null, Scheduler? scheduler = null)
    {
        _registry = registry ?? Registry.Default;
        _schedule = scheduler ?? ((work, token) => Task.Run(work, token));
    }

    /// <summary>A scheduler that runs everything on the caller's thread, for a runtime with one thread (C12).</summary>
    public static Scheduler OneThread { get; } = (work, token) =>
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(work());
    };

    /// <summary>How many operations have been computed (not served from the cache) since this evaluator was made.</summary>
    public long Computations => Interlocked.Read(ref _computations);

    public int CachedResults
    {
        get
        {
            lock (_lock)
            {
                return _cache.Count;
            }
        }
    }

    /// <summary>Forgets every cached result.</summary>
    public void ClearCache()
    {
        lock (_lock)
        {
            _cache.Clear();
        }
    }

    /// <summary>
    /// Evaluates every row, giving each result to <paramref name="onResult"/> as it arrives, and returns them all. A
    /// cancelled run throws <see cref="OperationCanceledException"/>; computations other runs still need carry on.
    /// </summary>
    public async Task<IReadOnlyDictionary<RowId, Value>> Evaluate(Sheet sheet, CancellationToken cancellationToken = default,
                                                                   Action<RowResult>? onResult = null)
    {
        var run = new Run(this, sheet, cancellationToken, onResult);
        var tasks = new Task<Value>[sheet.Rows.Count];
        for (var i = 0; i < sheet.Rows.Count; i++)
        {
            tasks[i] = run.Row(i, tasks);
        }

        var values = await Task.WhenAll(tasks).ConfigureAwait(false);
        var results = new Dictionary<RowId, Value>(values.Length);
        for (var i = 0; i < values.Length; i++)
        {
            results[sheet.Rows[i].Id] = values[i];
        }

        return results;
    }

    /// <summary>One evaluation of one sheet.</summary>
    private sealed class Run(Evaluator evaluator, Sheet sheet, CancellationToken token, Action<RowResult>? onResult)
    {
        public async Task<Value> Row(int index, Task<Value>[] rows)
        {
            var row = sheet.Rows[index];
            var clock = Stopwatch.StartNew();
            var (value, fromCache) = await Operation(row.Operation, row.Version, row.Arguments, index, rows).ConfigureAwait(false);
            onResult?.Invoke(new RowResult(row.Id, value, fromCache, clock.Elapsed));
            return value;
        }

        // Evaluates an operation with its arguments, for a row or an inline call within row `index`.
        private async Task<(Value Value, bool FromCache)> Operation(string id, int version,
            IReadOnlyDictionary<string, Argument> arguments, int index, Task<Value>[] rows)
        {
            token.ThrowIfCancellationRequested();
            var operation = evaluator._registry.Find(id);
            if (operation is null)
            {
                return (new ErrorValue("swarf.unknown-operation", $"There is no operation \"{id}\"."), false);
            }

            if (version != operation.Version)
            {
                return (new ErrorValue("swarf.wrong-version",
                    $"{operation.DisplayName} is at version {operation.Version}, but this row is at version {version}; the file's loader should have migrated it."), false);
            }

            foreach (var name in arguments.Keys)
            {
                if (operation.Parameter(name) is null)
                {
                    return (new ErrorValue("swarf.unknown-parameter", $"{operation.DisplayName} has no parameter \"{name}\"."), false);
                }
            }

            // Every argument's value, in the parameters' order, awaited together.
            var values = new Value[operation.Parameters.Count];
            var pending = new Task<Value>[operation.Parameters.Count];
            var sources = new string[operation.Parameters.Count];
            for (var p = 0; p < operation.Parameters.Count; p++)
            {
                var parameter = operation.Parameters[p];
                if (!arguments.TryGetValue(parameter.Name, out var argument))
                {
                    if (parameter.Default is null)
                    {
                        return (new ErrorValue("swarf.missing-argument", $"{operation.DisplayName} needs {parameter.DisplayName}."), false);
                    }

                    argument = new Literal(parameter.Default);
                }

                if (parameter.Kind == ValueKind.Choice && argument is not Literal)
                {
                    return (new ErrorValue("swarf.choice-not-literal", $"{parameter.DisplayName} must be chosen, not taken from another row."), false);
                }

                (pending[p], sources[p]) = Resolve(argument, parameter, index, rows);
            }

            for (var p = 0; p < pending.Length; p++)
            {
                values[p] = await pending[p].ConfigureAwait(false);
            }

            for (var p = 0; p < values.Length; p++)
            {
                if (values[p] is ErrorValue error)
                {
                    // A failed input: an inline call's own error says what failed; another row's says not run (C10).
                    return (sources[p] == "" ? error : ErrorValue.NotRun(sources[p]), false);
                }

                if (operation.Parameters[p].Check(values[p]) is { } problem)
                {
                    return (new ErrorValue("swarf.wrong-argument", problem), false);
                }
            }

            var (value, fromCache) = await evaluator.Compute(operation, values, token).ConfigureAwait(false);

            // An inline selector's warnings belong to the row it is written in, or nobody would see them (C14).
            var inline = new List<string>();
            for (var p = 0; p < values.Length; p++)
            {
                if (sources[p] == "" && values[p].Warnings.Count > 0 && arguments.TryGetValue(operation.Parameters[p].Name, out var a) && a is Call)
                {
                    inline.AddRange(values[p].Warnings.Select(w => $"{operation.Parameters[p].DisplayName}: {w}"));
                }
            }

            return inline.Count == 0 ? (value, fromCache) : (value with { Warnings = [.. value.Warnings, .. inline] }, fromCache);
        }

        // An argument's value, and how to name it if it failed ("" for an inline call, whose own error is shown).
        private (Task<Value> Value, string Source) Resolve(Argument argument, Parameter parameter, int index, Task<Value>[] rows)
        {
            switch (argument)
            {
                case Literal literal:
                    return (Task.FromResult(literal.Value), parameter.DisplayName);
                case Above when index == 0:
                    return (Fail("swarf.no-row-above", $"{parameter.DisplayName} takes the row above, but this is the first row."), "");
                case Above:
                    return (rows[index - 1], "the row above");
                case RowReference reference:
                    var target = sheet.IndexOf(reference.Row);
                    if (target < 0)
                    {
                        return (Fail("swarf.missing-row", $"{parameter.DisplayName} refers to a row that isn't in the sheet."), "");
                    }

                    if (target >= index)
                    {
                        // Names are visible after their row (C7), which also keeps the references free of cycles.
                        return (Fail("swarf.row-below", $"{parameter.DisplayName} refers to {Describe(target)}, which isn't above this row."), "");
                    }

                    return (rows[target], Describe(target));
                case Call call:
                    return (Inline(call, index, rows), "");
                default:
                    throw new UnreachableException($"An argument of an unknown kind: {argument.GetType().Name}.");
            }
        }

        private async Task<Value> Inline(Call call, int index, Task<Value>[] rows) =>
            (await Operation(call.Operation, call.Version, call.Arguments, index, rows).ConfigureAwait(false)).Value;

        private string Describe(int row) => sheet.Rows[row].Name is { } name ? $"\"{name}\"" : $"row {row + 1}";

        private static Task<Value> Fail(string code, string message) => Task.FromResult<Value>(new ErrorValue(code, message));
    }

    // Serves a result from the cache, joins a computation in progress, or starts one.
    private async Task<(Value Value, bool FromCache)> Compute(Operation operation, Value[] values, CancellationToken token)
    {
        var key = new CacheKey(operation.Id, operation.Version, values);
        Computation computation;
        lock (_lock)
        {
            if (_cache.TryGetValue(key, out var cached))
            {
                return (cached, true);
            }

            // A cancelled computation has already left _running (Release), so whatever is here still runs.
            if (_running.TryGetValue(key, out var running))
            {
                computation = running;
                computation.Interest++;
            }
            else
            {
                computation = new Computation();
                _running[key] = computation;
                computation.Task = Start(operation, values, key, computation);
            }
        }

        // This run stops wanting the result once it has it, or the moment it is cancelled (WaitAsync throws then); the
        // computation stops when nobody wants it. (A token registration would be disposed by this finally before its
        // callback ran, so it would never release.)
        try
        {
            return (await computation.Task.WaitAsync(token).ConfigureAwait(false), false);
        }
        finally
        {
            Release(key, computation);
        }
    }

    // One run stops wanting a computation. The last one out cancels it and takes it out of _running at once, under the
    // lock, so a run that starts a moment later begins a new computation rather than joining a cancelled one.
    private void Release(CacheKey key, Computation computation)
    {
        bool cancel;
        lock (_lock)
        {
            cancel = --computation.Interest == 0 && !computation.Task.IsCompleted;
            if (cancel)
            {
                Forget(key, computation);
            }
        }

        if (cancel)
        {
            computation.Cancel(); // outside the lock: cancellation runs callbacks
        }
    }

    // Takes a computation out of _running, unless a newer one for the same key has replaced it. Call under the lock.
    private void Forget(CacheKey key, Computation computation)
    {
        if (_running.TryGetValue(key, out var current) && ReferenceEquals(current, computation))
        {
            _running.Remove(key);
        }
    }

    private async Task<Value> Start(Operation operation, Value[] values, CacheKey key, Computation computation)
    {
        try
        {
            var inputs = new Inputs(operation.Parameters.Select((p, i) => (p.Name, Value: values[i])).ToDictionary(x => x.Name, x => x.Value));
            var value = await _schedule(() =>
            {
                Interlocked.Increment(ref _computations);
                using (Cancellation.Use(computation.Token))
                {
                    return Safely(operation, inputs);
                }
            }, computation.Token).ConfigureAwait(false);
            lock (_lock)
            {
                Forget(key, computation);
                _cache[key] = value;
            }

            return value;
        }
        catch
        {
            lock (_lock)
            {
                Forget(key, computation);
            }

            throw;
        }
    }

    // An operation's result, with any failure as an error value rather than an exception (C10). Cancellation passes.
    private static Value Safely(Operation operation, Inputs inputs)
    {
        try
        {
            return operation.Evaluate(inputs);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (ModelingException e)
        {
            return ErrorValue.From(e.Error);
        }
        catch (Exception e)
        {
            return new ErrorValue("swarf.operation-failed", $"{operation.DisplayName} failed: {e.Message}");
        }
    }

    /// <summary>A computation in progress, how many runs want it (read and written under the evaluator's lock), and
    /// its own cancellation.</summary>
    private sealed class Computation
    {
        private readonly CancellationTokenSource _cancellation = new();

        public Task<Value> Task { get; set; } = null!;

        public CancellationToken Token => _cancellation.Token;

        public int Interest { get; set; } = 1;

        public void Cancel() => _cancellation.Cancel();
    }

    /// <summary>The cache's key (C12): the operation, its version, and its argument values in the parameters' order.</summary>
    private sealed class CacheKey(string operation, int version, Value[] values) : IEquatable<CacheKey>
    {
        private readonly int _hash = Hash(operation, version, values);

        public bool Equals(CacheKey? other) =>
            other is not null && _hash == other._hash && operation == other.Operation && version == other.Version &&
            values.AsSpan().SequenceEqual(other.Values);

        public override bool Equals(object? obj) => Equals(obj as CacheKey);
        public override int GetHashCode() => _hash;

        private string Operation => operation;
        private int Version => version;
        private Value[] Values => values;

        private static int Hash(string operation, int version, Value[] values)
        {
            var hash = new HashCode();
            hash.Add(operation);
            hash.Add(version);
            foreach (var v in values)
            {
                hash.Add(v);
            }

            return hash.ToHashCode();
        }
    }
}
