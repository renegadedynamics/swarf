using System.Diagnostics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Evaluation;

/// <summary>A row's result as it arrives (C12): the value, whether it came from the cache, and how long it took.</summary>
public sealed record RowResult(RowId Row, Value Value, bool FromCache, TimeSpan Time);

/// <summary>The inputs a call of one of the sheet's functions was given (C8), for previewing the function with them. A
/// call in a loop gives its last pass's.</summary>
public sealed record CallInputs(RowId Row, string Function, IReadOnlyDictionary<string, Value> Inputs);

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
                                                                   Action<RowResult>? onResult = null, Action<CallInputs>? onCall = null)
    {
        var run = new Run(this, sheet, cancellationToken, onResult) { OnCall = onCall };
        await run.Block(new Scope { Rows = sheet.Rows }).ConfigureAwait(false);
        return new Dictionary<RowId, Value>(run.Results);
    }

    /// <summary>
    /// A preview of a function's body with its inputs' defaults, so its rows show results while it is edited (C8). An
    /// input with no default has no value to preview with: the rows using it say so.
    /// </summary>
    public Task<IReadOnlyDictionary<RowId, Value>> Preview(Sheet sheet, Function function, CancellationToken cancellationToken = default,
                                                            Action<RowResult>? onResult = null) =>
        Preview(sheet, function, null, cancellationToken, onResult);

    /// <summary>
    /// A preview of a function's body with given inputs (a call's, from <see cref="CallInputs"/>), and the defaults for
    /// any not given.
    /// </summary>
    public async Task<IReadOnlyDictionary<RowId, Value>> Preview(Sheet sheet, Function function, IReadOnlyDictionary<string, Value>? given,
                                                                  CancellationToken cancellationToken = default, Action<RowResult>? onResult = null)
    {
        var inputs = function.Inputs.ToDictionary(i => i.Name, i => given?.GetValueOrDefault(i.Name) ?? i.Default ?? new ErrorValue("swarf.no-preview",
            $"The input \"{i.Name}\" has no default to preview with; give it one, or preview with a call."), StringComparer.Ordinal);
        var run = new Run(this, sheet, cancellationToken, onResult);
        await run.Block(new Scope { Rows = function.Body, Inputs = inputs }).ConfigureAwait(false);
        return new Dictionary<RowId, Value>(run.Results);
    }

    /// <summary>
    /// The rows of one block being evaluated (C7, C8): their tasks, what the first row's "row above" is (the row above
    /// the block's owner, or a loop's running result), where the block sits in the block around it (for what is visible,
    /// C7), and what it binds: a loop's variable, or a function's inputs.
    /// </summary>
    private sealed class Scope
    {
        public required ISchematiqList<Row> Rows { get; init; }
        public Task<Value>[] Tasks { get; set; } = [];
        public Scope? Parent { get; init; }
        public int ParentIndex { get; init; }
        public Task<Value>? Seed { get; init; }
        public RowId? Loop { get; init; }
        public int Pass { get; init; }
        public IReadOnlyDictionary<string, Value>? Inputs { get; init; }

        /// <summary>Whether its rows' results are the sheet's (not a function's body).</summary>
        public bool Reported { get; init; } = true;

        public int Depth { get; init; }
    }

    /// <summary>One evaluation of one sheet.</summary>
    private sealed class Run(Evaluator evaluator, Sheet sheet, CancellationToken token, Action<RowResult>? onResult)
    {
        private const int MaxDepth = 32;

        // Every row's latest result: for a row in a loop's block, the last pass's (C8).
        public System.Collections.Concurrent.ConcurrentDictionary<RowId, Value> Results { get; } = new();

        /// <summary>Told each call's inputs, for calls whose results are the sheet's (not ones inside a function).</summary>
        public Action<CallInputs>? OnCall { get; init; }

        /// <summary>Evaluates a block's rows, each as a task, and gives the block's result: its last row's, or what it
        /// started from if it has no rows (an empty branch passes the row above through).</summary>
        public async Task<Value> Block(Scope scope)
        {
            scope.Tasks = new Task<Value>[scope.Rows.Count];
            for (var i = 0; i < scope.Rows.Count; i++)
            {
                scope.Tasks[i] = Row(scope, i);
            }

            await Task.WhenAll(scope.Tasks).ConfigureAwait(false);
            if (scope.Rows.Count > 0)
            {
                return await scope.Tasks[^1].ConfigureAwait(false);
            }

            return scope.Seed is { } seed
                ? await seed.ConfigureAwait(false)
                : new ErrorValue("swarf.empty-block", "An empty block with nothing above it has no result.");
        }

        private async Task<Value> Row(Scope scope, int index)
        {
            var row = scope.Rows[index];
            var clock = Stopwatch.StartNew();
            (Value Value, bool FromCache) result;
            if (row.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
            {
                result = (await FunctionCall(row, scope, index).ConfigureAwait(false), false);
            }
            else if (evaluator._registry.Find(row.Operation) is { } flow && Flow.HasBlocks(flow))
            {
                result = (await RunFlow(row, flow, scope, index).ConfigureAwait(false), false);
            }
            else
            {
                result = await Operation(row.Operation, row.Version, row.Arguments, scope, index).ConfigureAwait(false);
            }

            if (scope.Reported)
            {
                Results[row.Id] = result.Value;
                onResult?.Invoke(new RowResult(row.Id, result.Value, result.FromCache, clock.Elapsed));
            }

            return result.Value;
        }

        /// <summary>Gives every row in some blocks the same result: the rows of a branch not taken, or of a loop that
        /// didn't run.</summary>
        private void Mark(IEnumerable<Block> blocks, Value value)
        {
            foreach (var row in blocks.SelectMany(b => b.Rows))
            {
                Results[row.Id] = value;
                onResult?.Invoke(new RowResult(row.Id, value, false, TimeSpan.Zero));
                Mark(row.Blocks, value);
            }
        }

        private Task<Value>? Seed(Scope scope, int index) => index > 0 ? scope.Tasks[index - 1] : scope.Seed;

        // ----- Control flow (C8)

        private async Task<Value> RunFlow(Row row, Operation operation, Scope scope, int index)
        {
            var (values, failure) = await Arguments(operation, row.Arguments, scope, index).ConfigureAwait(false);
            if (failure is not null)
            {
                Mark(row.Blocks, ErrorValue.NotRun($"{operation.DisplayName}'s own input"));
                return failure;
            }

            if (scope.Depth >= MaxDepth)
            {
                return new ErrorValue("swarf.too-deep", $"Blocks nest more than {MaxDepth} deep.");
            }

            var seed = Seed(scope, index);
            var loops = operation.Id is Flow.For or Flow.While or Flow.Until;
            Scope Inner(Block? block, Task<Value>? start, int pass = 0) => new()
            {
                Rows = block?.Rows ?? SchematiqList.Empty<Row>(), Parent = scope, ParentIndex = index, Seed = start,
                Loop = loops ? row.Id : null, Pass = pass, Reported = scope.Reported, Depth = scope.Depth + 1,
            };

            switch (operation.Id)
            {
                case Flow.Object:
                {
                    // An object: its block's named rows are its properties (C8); a failed one fails the object, saying which.
                    var block = Inner(row.Block("properties"), seed);
                    await Block(block).ConfigureAwait(false);
                    var properties = SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal);
                    for (var i = 0; i < block.Rows.Count; i++)
                    {
                        if (block.Rows[i].Name is not { } name)
                        {
                            continue;
                        }

                        var value = await block.Tasks[i].ConfigureAwait(false);
                        if (value is ErrorValue e)
                        {
                            return new ErrorValue(e.Code, $"The property \"{name}\" failed: {e.Message}");
                        }

                        properties = properties.SetItem(name, value);
                    }

                    return new ObjectValue(properties);
                }

                case Flow.ConstrainedSketch:
                {
                    // Its dimension rows first, a value each by name; then the drawing solved with them (C20).
                    var block = Inner(row.Block("dimensions"), seed);
                    await Block(block).ConfigureAwait(false);
                    var dimensions = new Dictionary<string, Value>(StringComparer.Ordinal);
                    for (var i = 0; i < block.Rows.Count; i++)
                    {
                        if (block.Rows[i].Name is not { } name)
                        {
                            continue;
                        }

                        var value = await block.Tasks[i].ConfigureAwait(false);
                        if (value is ErrorValue e)
                        {
                            return new ErrorValue(e.Code, $"The dimension \"{name}\" failed: {e.Message}");
                        }

                        dimensions[name] = value;
                    }

                    var drawing = ((TextValue)values[0]).Text;
                    return Sketching.ConstrainedSketches.Evaluate(drawing, dimensions);
                }

                case Flow.List:
                {
                    // A list: every row of its block is an item, in order (C8); a failed one fails the list, saying which.
                    var block = Inner(row.Block("items"), seed);
                    await Block(block).ConfigureAwait(false);
                    var items = new List<Value>();
                    for (var i = 0; i < block.Rows.Count; i++)
                    {
                        var value = await block.Tasks[i].ConfigureAwait(false);
                        if (value is ErrorValue e)
                        {
                            return new ErrorValue(e.Code, $"Item {i} failed: {e.Message}");
                        }

                        items.Add(value);
                    }

                    return new ListValue(items.ToSchematiqList());
                }

                case Flow.If:
                {
                    var taken = ((BooleanValue)values[0]).Boolean ? "then" : "else";
                    Mark(row.Blocks.Where(b => b.Name != taken), Flow.NotTaken);
                    return await Block(Inner(row.Block(taken), seed)).ConfigureAwait(false);
                }

                case Flow.Switch:
                {
                    var key = Flow.CaseKey(values[0]);
                    var block = row.Block(Flow.CasePrefix + key) ?? row.Block(Flow.Default);
                    if (block is null)
                    {
                        Mark(row.Blocks, Flow.NotTaken);
                        return new ErrorValue("swarf.no-case", $"No case matches {values[0].Summary}, and there is no default.");
                    }

                    Mark(row.Blocks.Where(b => b != block), Flow.NotTaken);
                    return await Block(Inner(block, seed)).ConfigureAwait(false);
                }

                case Flow.For:
                {
                    var count = ((NumberValue)values[0]).Number;
                    if (count < 0 || count != Math.Floor(count))
                    {
                        Mark(row.Blocks, ErrorValue.NotRun("the count"));
                        return new ErrorValue("swarf.bad-count", $"A loop's count must be a whole number, 0 or more; it is {NumberValue.Format(count)}.");
                    }

                    if (count == 0)
                    {
                        Mark(row.Blocks, new ErrorValue("swarf.no-passes", "Not run: the loop runs no passes."));
                    }

                    var current = seed;
                    for (var pass = 0; pass < count; pass++)
                    {
                        var result = await Block(Inner(row.Block("body"), current, pass)).ConfigureAwait(false);
                        if (result is ErrorValue e)
                        {
                            return Failed(e, pass);
                        }

                        current = Task.FromResult(result);
                    }

                    return current is null ? new ErrorValue("swarf.empty-block", "The loop runs no passes, and has nothing above it.") : await current.ConfigureAwait(false);
                }

                case Flow.While or Flow.Until:
                {
                    var limit = ((NumberValue)values[0]).Number;
                    var current = seed;
                    var passes = 0;
                    var until = operation.Id == Flow.Until;
                    while (true)
                    {
                        if (!until)
                        {
                            if (await Condition(Inner(row.Block("condition"), current, passes)).ConfigureAwait(false) is { } stop)
                            {
                                if (stop is ErrorValue e)
                                {
                                    return Failed(e, passes, "condition");
                                }

                                if (stop is BooleanValue { Boolean: false })
                                {
                                    break;
                                }
                            }
                        }

                        if (passes >= limit)
                        {
                            return new ErrorValue("swarf.loop-limit",
                                $"The loop reached its limit of {NumberValue.Format(limit)} passes without its condition {(until ? "coming true" : "turning false")}.");
                        }

                        var result = await Block(Inner(row.Block("body"), current, passes)).ConfigureAwait(false);
                        if (result is ErrorValue failed)
                        {
                            return Failed(failed, passes);
                        }

                        current = Task.FromResult(result);
                        passes++;
                        if (until)
                        {
                            var done = await Condition(Inner(row.Block("condition"), current, passes - 1)).ConfigureAwait(false);
                            if (done is ErrorValue e)
                            {
                                return Failed(e, passes - 1, "condition");
                            }

                            if (done is BooleanValue { Boolean: true })
                            {
                                break;
                            }
                        }
                    }

                    if (passes == 0)
                    {
                        Mark(row.Blocks.Where(b => b.Name == "body"), new ErrorValue("swarf.no-passes", "Not run: the loop runs no passes."));
                    }

                    return current is null ? new ErrorValue("swarf.empty-block", "The loop runs no passes, and has nothing above it.") : await current.ConfigureAwait(false);
                }

                default:
                    throw new UnreachableException($"A flow operation Swarf doesn't run: {operation.Id}.");
            }
        }

        // A loop's condition block: its last row's result, which must be true or false.
        private async Task<Value> Condition(Scope scope)
        {
            var value = await Block(scope).ConfigureAwait(false);
            return value is BooleanValue or ErrorValue
                ? value
                : new ErrorValue("swarf.bad-condition", $"A loop's condition must end in true or false, not {value.Summary}.");
        }

        private static ErrorValue Failed(ErrorValue e, int pass, string what = "") =>
            new(e.Code, $"Pass {pass + 1}{(what.Length > 0 ? $"'s {what}" : "")}: {e.Message}");

        // ----- Functions (C8)

        private async Task<Value> FunctionCall(Row row, Scope scope, int index)
        {
            if (sheet.Function(row.Operation) is not { } function)
            {
                return new ErrorValue("swarf.unknown-operation", $"There is no function \"{row.Operation}\".");
            }

            if (scope.Depth >= MaxDepth)
            {
                return new ErrorValue("swarf.too-deep", $"Functions call each other more than {MaxDepth} deep (a function calling itself?).");
            }

            var operation = Functions.AsOperation(function);
            var (values, failure) = await Arguments(operation, row.Arguments, scope, index).ConfigureAwait(false);
            if (failure is not null)
            {
                return failure;
            }

            var inputs = new Dictionary<string, Value>(StringComparer.Ordinal);
            for (var i = 0; i < values.Length; i++)
            {
                inputs[operation.Parameters[i].Name] = values[i];
            }

            if (scope.Reported)
            {
                OnCall?.Invoke(new CallInputs(row.Id, function.Id, inputs));
            }

            // A function's body sees its inputs, not the sheet's rows: what it uses comes in through its inputs.
            var body = new Scope { Rows = function.Body, Inputs = inputs, Reported = false, Depth = scope.Depth + 1 };
            var result = await Block(body).ConfigureAwait(false);
            return result is ErrorValue e && !e.Message.StartsWith($"In {function.Name}:", StringComparison.Ordinal)
                ? new ErrorValue(e.Code, $"In {function.Name}: {e.Message}")
                : result;
        }

        // ----- Operations

        // Evaluates an operation with its arguments, for a row or an inline call within the row at `index`.
        private async Task<(Value Value, bool FromCache)> Operation(string id, int version, IReadOnlyDictionary<string, Argument> arguments, Scope scope, int index)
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

            var (values, failure) = await Arguments(operation, arguments, scope, index).ConfigureAwait(false);
            if (failure is not null)
            {
                return (failure, false);
            }

            var (value, fromCache) = await evaluator.Compute(operation, values, token).ConfigureAwait(false);

            // An inline selector's warnings belong to the row it is written in, or nobody would see them (C14).
            var inline = new List<string>();
            for (var p = 0; p < values.Length; p++)
            {
                if (values[p]?.Warnings.Count > 0 && arguments.TryGetValue(operation.Parameters[p].Name, out var a) && a is Call)
                {
                    inline.AddRange(values[p].Warnings.Select(w => $"{operation.Parameters[p].DisplayName}: {w}"));
                }
            }

            return inline.Count == 0 ? (value, fromCache) : (value with { Warnings = [.. value.Warnings, .. inline] }, fromCache);
        }

        /// <summary>Every argument's value, in the parameters' order, awaited together and checked; or the error that
        /// stops the operation running.</summary>
        private async Task<(Value[] Values, ErrorValue? Failure)> Arguments(Operation operation, IReadOnlyDictionary<string, Argument> arguments, Scope scope, int index)
        {
            foreach (var name in arguments.Keys)
            {
                if (operation.Parameter(name) is null)
                {
                    return ([], new ErrorValue("swarf.unknown-parameter", $"{operation.DisplayName} has no parameter \"{name}\"."));
                }
            }

            var values = new Value[operation.Parameters.Count];
            var pending = new Task<Value>[operation.Parameters.Count];
            var sources = new string[operation.Parameters.Count];
            for (var p = 0; p < operation.Parameters.Count; p++)
            {
                var parameter = operation.Parameters[p];
                if (!operation.Uses(parameter, arguments))
                {
                    // Not needed for this row's choice (a new solid's target): left out, whatever it says.
                    (pending[p], sources[p]) = (Task.FromResult<Value>(null!), "");
                    continue;
                }

                if (!arguments.TryGetValue(parameter.Name, out var argument))
                {
                    if (parameter.Default is null)
                    {
                        return ([], new ErrorValue("swarf.missing-argument", $"{operation.DisplayName} needs {parameter.DisplayName}."));
                    }

                    argument = new Literal(parameter.Default);
                }

                if (parameter.Kind == ValueKind.Choice && argument is not Literal)
                {
                    return ([], new ErrorValue("swarf.choice-not-literal", $"{parameter.DisplayName} must be chosen, not taken from another row."));
                }

                (pending[p], sources[p]) = Resolve(argument, parameter, scope, index);
            }

            for (var p = 0; p < pending.Length; p++)
            {
                values[p] = await pending[p].ConfigureAwait(false);
            }

            for (var p = 0; p < values.Length; p++)
            {
                if (values[p] is null)
                {
                    continue; // not used
                }

                if (values[p] is ErrorValue error && !operation.Parameters[p].AcceptsErrors)
                {
                    // A failed input: an inline call's own error says what failed; another row's says not run (C10).
                    return ([], sources[p] == "" ? error : ErrorValue.NotRun(sources[p]));
                }

                if (operation.Parameters[p].Check(values[p]) is { } problem)
                {
                    return ([], new ErrorValue("swarf.wrong-argument", problem));
                }
            }

            return (values, null);
        }

        // An argument's value, and how to name it if it failed ("" for an inline call, whose own error is shown).
        private (Task<Value> Value, string Source) Resolve(Argument argument, Parameter parameter, Scope scope, int index)
        {
            switch (argument)
            {
                case Literal literal:
                    return (Task.FromResult(literal.Value), parameter.DisplayName);
                case Above when Seed(scope, index) is { } above:
                    return (above, "the row above");
                case Above:
                    return (Fail("swarf.no-row-above", $"{parameter.DisplayName} takes the row above, but this is the first row."), "");
                case RowReference reference:
                    return Reference(reference.Row, parameter, scope, index);
                case LoopVariable variable:
                    for (var s = scope; s is not null; s = s.Parent)
                    {
                        if (s.Loop == variable.Loop)
                        {
                            return (Task.FromResult<Value>(new NumberValue(s.Pass, Dimension.None)), parameter.DisplayName);
                        }
                    }

                    return (Fail("swarf.not-in-loop", $"{parameter.DisplayName} takes a loop's variable, but this row isn't in that loop."), "");
                case Input input:
                    for (var s = scope; s is not null; s = s.Parent)
                    {
                        if (s.Inputs is { } inputs)
                        {
                            return inputs.TryGetValue(input.Name, out var v)
                                ? (Task.FromResult(v), v is ErrorValue ? "" : $"the input \"{input.Name}\"") // a preview's missing default says so itself
                                : (Fail("swarf.no-input", $"{parameter.DisplayName} takes the input \"{input.Name}\", which the function doesn't have."), "");
                        }
                    }

                    return (Fail("swarf.not-in-function", $"{parameter.DisplayName} takes a function's input, but this row isn't in a function."), "");
                case Call call:
                    return (Inline(call, scope, index), "");
                case PathReference path:
                {
                    // The walk says why a step fails; a failed root says it didn't run, as any failed input does.
                    var (root, source) = Resolve(path.Root, parameter, scope, index);
                    return (Walk(root, source, path), "");
                }

                default:
                    throw new UnreachableException($"An argument of an unknown kind: {argument.GetType().Name}.");
            }
        }

        /// <summary>
        /// A reference to a row, visible as C7 says: a row above in the same block, or above the block's owner in an
        /// enclosing block. A row below isn't visible (which also keeps references free of cycles), nor is a row inside
        /// another row's block.
        /// </summary>
        private (Task<Value>, string) Reference(RowId id, Parameter parameter, Scope scope, int index)
        {
            var position = index;
            for (var s = scope; s is not null; position = s.ParentIndex, s = s.Parent)
            {
                // From inside a block, its own owner (a loop, an if) means what the block works on: a loop's running
                // result, or the row above an if (C8); in C# that is the loop's running variable.
                if (s.Parent is { } parent && parent.Rows[s.ParentIndex].Id == id)
                {
                    return s.Seed is { } seed
                        ? (seed, Describe(parent.Rows[s.ParentIndex], s.ParentIndex) + "'s running result")
                        : (Fail("swarf.no-row-above", $"{parameter.DisplayName} refers to the block's owner, which has nothing above it."), "");
                }

                for (var i = 0; i < s.Rows.Count; i++)
                {
                    if (s.Rows[i].Id != id)
                    {
                        continue;
                    }

                    return i < position
                        ? (s.Tasks[i], Describe(s.Rows[i], i))
                        : (Fail("swarf.row-below", $"{parameter.DisplayName} refers to {Describe(s.Rows[i], i)}, which isn't above this row."), "");
                }
            }

            return sheet.Contains(id)
                ? (Fail("swarf.not-visible", $"{parameter.DisplayName} refers to a row inside another row's block, which can't be seen from here."), "")
                : (Fail("swarf.missing-row", $"{parameter.DisplayName} refers to a row that isn't in the sheet."), "");
        }

        /// <summary>Steps into an object or list (C8): a missing property or an index past the end is an error saying
        /// what there is.</summary>
        private static async Task<Value> Walk(Task<Value> root, string source, PathReference path)
        {
            var value = await root.ConfigureAwait(false);
            if (value is ErrorValue failed)
            {
                return source == "" ? failed : ErrorValue.NotRun(source);
            }

            var at = "";
            foreach (var step in path.Steps)
            {
                if (value is ErrorValue)
                {
                    return value;
                }

                switch (step, value)
                {
                    case (PropertyStep p, ObjectValue o):
                        if (!o.Properties.TryGetValue(p.Name, out var next))
                        {
                            var has = o.Properties.Count == 0 ? "none" : string.Join(", ", o.Properties.Keys.Order(StringComparer.Ordinal));
                            return new ErrorValue("swarf.no-property", $"There is no property \"{p.Name}\"{(at.Length > 0 ? $" in {at}" : "")}; it has {has}.");
                        }

                        value = next;
                        break;
                    case (IndexStep i, ListValue l):
                        if (i.Position < 0 || i.Position >= l.Items.Count)
                        {
                            return new ErrorValue("swarf.no-item", $"There is no item {i.Position}{(at.Length > 0 ? $" in {at}" : "")}: the list has {l.Items.Count}, numbered from 0.");
                        }

                        value = l.Items[i.Position];
                        break;
                    default:
                        return new ErrorValue("swarf.bad-path", $"Can't take {step} of {value.Summary}{(at.Length > 0 ? $" ({at})" : "")}: only objects have properties and lists items.");
                }

                at += step;
            }

            return value;
        }

        private async Task<Value> Inline(Call call, Scope scope, int index) =>
            (await Operation(call.Operation, call.Version, call.Arguments, scope, index).ConfigureAwait(false)).Value;

        private static string Describe(Row row, int index) => row.Name is { } name ? $"\"{name}\"" : $"row {index + 1}";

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
            var inputs = new Inputs(operation.Parameters.Select((p, i) => (p.Name, Value: values[i])).Where(x => x.Value is not null)
                                                   .ToDictionary(x => x.Name, x => x.Value));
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
