using System.Diagnostics;
using Kerf.Modeling;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Evaluation;

/// <summary>A node's result as it arrives (C12): the value, whether it came from the cache, and how long it took.</summary>
public sealed record NodeResult(NodeId Node, Value Value, bool FromCache, TimeSpan Time);

/// <summary>The inputs a call of one of the graph's functions was given (C8), for previewing the function with them: each
/// call reached at any depth, each pass of a loop round it apart, by its way (C14).</summary>
public sealed record CallInputs(NodeId Node, string Function, IReadOnlyDictionary<string, Value> Inputs)
{
    /// <summary>The call's way (<see cref="Graphs.Ways"/>): which instance it is, every pass and call round it.</summary>
    public string Way { get; init; } = Node.Value;
}

/// <summary>
/// What a selector gave where it is written (C14; D6 of docs/format-4.md): its selection, with whatever it warns of,
/// or the error it is. For a selector in a loop's body it is told for each pass in turn, so the last told is the last
/// pass's, as a node's result is, and its selection says which pass it is of (<see cref="Selection.Expectation.Pass"/>).
/// This is the one account of what a selector selects: what it is owed is paid from it, "Remember this selection"
/// stores it, and the app shows it, so none of them works a selector out a second time and gets another answer (a
/// loop's first pass, say).
/// </summary>
public sealed record SelectorResult(SelectorPlace Place, Value Value)
{
    /// <summary>Whether it is what the maker sees where the selector is written: the graph's own (a loop's last pass told
    /// last), or the previewed instance of a function's body; not a call worked out inside another run (C14).</summary>
    public bool Shown { get; init; } = true;
}

/// <summary>
/// The snapshot a sketch that owes one gives where it is evaluated (D11, C20 of docs/format-4.md and docs/conventions.md;
/// <see cref="Sketching.Snapshot"/>): the sketch with every geometry where its solve put it and every model edge's place
/// where the model puts it, written whole. Told, as a selector's selection is (<see cref="SelectorResult"/>), for sketches
/// whose results are the graph's, each pass of a loop in turn, so the last told is the last pass's: the one account of what
/// a sketch is owed, which the graph it is owed by pays from, never worked out a second time.
/// </summary>
public sealed record SnapshotResult(NodeId Sketch, Node Snapshot);

/// <summary>
/// Where the evaluator runs an operation (C6): on the thread pool by default; one thread in a single-threaded browser
/// build. The evaluator doesn't change with it.
/// </summary>
public delegate Task<Value> Scheduler(Func<Value> work, CancellationToken cancellationToken);

/// <summary>
/// Evaluates graphs (C12). Pure and cached by inputs: the key is the operation, its version and its argument values
/// (shapes by identity, the rest by value). Nodes on independent paths run at once, as tasks, off the caller's thread.
/// Every node runs inside Kerf's <see cref="Cancellation.Use"/>, so cancelling stops Kerf's work within milliseconds.
/// A computation in progress is shared by every run that needs it and cancelled only when none still does, and one run
/// can take another's place (<see cref="Handover"/>), so a new run for an edit carries on with what the edit didn't
/// change. The same work is never done twice at once: what was told to stop and hasn't yet is waited for.
/// </summary>
public sealed class Evaluator
{
    /// <summary>The error of an input whose source was deleted, and that nothing could be handed in its place (D2 of
    /// docs/format-4.md; <see cref="Missing"/>).</summary>
    public const string MissingInputCode = "swarf.missing-input";

    private readonly Registry _registry;
    private readonly Scheduler _schedule;
    private readonly object _lock = new();
    // Each cached result, and the last run that used it, so results no recent run has used can go (Trim).
    private readonly Dictionary<CacheKey, (Value Value, long Used)> _cache = [];
    private readonly Dictionary<CacheKey, Computation> _running = [];
    // Each place whose last try ran out of time (ErrorValue.RanOutOfTime), with what it asked for. Such a refusal isn't the
    // inputs' result (C12), only the last try's: it is served while its place asks for the same thing, so an edit elsewhere
    // doesn't spend the whole limit again, and forgotten as soon as the place asks for anything else or its node is gone, or
    // the maker asks for another try (ForgetRanOut).
    private readonly Dictionary<SelectorPlace, CacheKey> _ranOut = [];
    // How many runs are taking another's place (Handover): while any is, work nobody wants is let be.
    private int _handovers;
    // How many times another try was asked for (ForgetRanOut): a try begun before the last isn't an answer to it.
    private long _tries;
    private long _computations;
    private long _hits; // read and written under the lock
    private long _runs;

    public Evaluator(Registry? registry = null, Scheduler? scheduler = null)
    {
        _registry = registry ?? Registry.Default;
        _schedule = scheduler ?? ((work, token) => Task.Run(work, token));
        OneThreaded = ReferenceEquals(scheduler, OneThread);
    }

    /// <summary>Whether everything is worked out on the caller's thread (<see cref="OneThread"/>, the browser's
    /// single-threaded build): there, a caller that must stay responsive works out no more than it needs.</summary>
    public bool OneThreaded { get; }

    /// <summary>A scheduler that runs everything on the caller's thread, for a runtime with one thread (C12).</summary>
    public static Scheduler OneThread { get; } = (work, token) =>
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(work());
    };

    /// <summary>How many blocks (groups, lists, loops, ifs, switches, sketches) the evaluator works out inside each other,
    /// a function's body counting its call as one: deeper is an error where it is met, and an edit is refused that
    /// would make it (<see cref="Files.GraphFile.Fault"/>).</summary>
    public const int MaxBlocks = 32;

    /// <summary>The error of blocks nested more deeply than <see cref="MaxBlocks"/>, or functions calling each other so.</summary>
    public const string TooDeep = "swarf.too-deep";

    /// <summary>How many operations have been computed (not served from the cache) since this evaluator was made: a
    /// sketch's solve and a selector's selection count as one each.</summary>
    public long Computations => Interlocked.Read(ref _computations);

    /// <summary>
    /// Whether results are cached (C12): always, but for tests, which compare against an evaluator that caches nothing at
    /// all, so every operation, selection and solve is worked out every time it is asked for, within a run too.
    /// </summary>
    public bool Caches { get; init; } = true;

    /// <summary>For tests: a fault to throw in a sketch's solve, for the sketch it is asked of (null for none), so as to
    /// see a fault in Swarf's own code there reach the fault boundary, never cached.</summary>
    internal Func<Node, Exception?>? SolveFault { get; init; }

    /// <summary>How many results have been served from the cache since this evaluator was made.</summary>
    public long CacheHits
    {
        get
        {
            lock (_lock)
            {
                return _hits;
            }
        }
    }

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

    /// <summary>
    /// How many finished runs a cached result is kept for after its last use (C12): enough that undoing and redoing
    /// recent edits is served from the cache, while a long session's memory doesn't only grow. A run is one evaluation of
    /// the graph, or one preview of a function. Results a run in progress is using are never dropped.
    /// </summary>
    public int KeptForRuns { get; init; } = 25;

    /// <summary>Forgets every cached result.</summary>
    public void ClearCache()
    {
        lock (_lock)
        {
            _cache.Clear();
            _ranOut.Clear();
        }
    }

    /// <summary>Forgets every refusal that came of running out of time (<see cref="ErrorValue.RanOutOfTime"/>), so the next
    /// evaluation tries each again; every other result is kept. A try still going is joined, not begun beside itself, and
    /// if it runs out too it is tried once more, as it began before this was asked.</summary>
    public void ForgetRanOut()
    {
        lock (_lock)
        {
            _tries++;
            foreach (var key in _cache.Where(e => e.Value.Value is ErrorValue { RanOutOfTime: true }).Select(e => e.Key).ToList())
            {
                _cache.Remove(key);
            }

            _ranOut.Clear();
        }
    }

    // A node deleted from the graph asks for nothing, so a refusal only it was keeping goes, as when a place asks for
    // something else.
    private void ForgetGone(Graph graph)
    {
        lock (_lock)
        {
            if (_ranOut.Count == 0)
            {
                return;
            }

            var nodes = graph.EveryNode().Select(n => n.Id).ToHashSet();
            foreach (var place in _ranOut.Keys.Where(p => !nodes.Contains(p.Node)).ToList())
            {
                LetGo(place);
            }
        }
    }

    // A place's last try is over: what it was refused is forgotten, unless another place (a copy) was refused the same and
    // still asks for it. Call under the lock.
    private void LetGo(SelectorPlace place)
    {
        if (_ranOut.Remove(place, out var tried) && !_ranOut.ContainsValue(tried))
        {
            _cache.Remove(tried);
        }
    }

    /// <summary>
    /// Said before a run is cancelled for another to take its place, and disposed once the new one has asked for all it can
    /// without waiting: when <see cref="Evaluate"/> has returned its task, as everything cached is walked through before it
    /// does. Work the old run wanted is let be meanwhile, so the new one joins it where it wants the same, and is cancelled
    /// at the end if it doesn't. Anything the old run was working on had all its inputs, so they are cached, and a new run
    /// that wants it gets to it in that walk; only one that must first work out a value again, and gets an equal one (a
    /// count rounded from the length being dragged), gets there late, and begins again once the old work has stopped.
    /// </summary>
    public IDisposable Handover()
    {
        lock (_lock)
        {
            _handovers++;
        }

        return new Handing(this);
    }

    private sealed class Handing(Evaluator evaluator) : IDisposable
    {
        private int _over;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _over, 1) == 1)
            {
                return;
            }

            List<Computation> unwanted = [];
            lock (evaluator._lock)
            {
                if (--evaluator._handovers == 0)
                {
                    unwanted.AddRange(evaluator._running.Values.Where(c => c.Unwanted));
                    unwanted.ForEach(c => c.Stopped = true);
                }
            }

            unwanted.ForEach(c => c.Cancel()); // outside the lock: cancellation runs callbacks
        }
    }

    /// <summary>
    /// Evaluates every node, giving each result to <paramref name="onResult"/> as it arrives, and returns them all. A
    /// cancelled run throws <see cref="OperationCanceledException"/>; computations other runs still need carry on.
    /// </summary>
    public async Task<IReadOnlyDictionary<NodeId, Value>> Evaluate(Graph graph, CancellationToken cancellationToken = default,
                                                                   Action<NodeResult>? onResult = null, Action<CallInputs>? onCall = null,
                                                                   Action<SelectorResult>? onSelection = null, Action<SnapshotResult>? onSnapshot = null,
                                                                   Action<string>? onShown = null, string? showing = null, Action<NodeId, int>? onPasses = null,
                                                                   Action<string, int>? onEnded = null)
    {
        var run = new Run(this, graph, cancellationToken, onResult)
        {
            OnCall = onCall, OnSelection = onSelection, OnSnapshot = onSnapshot, OnShown = onShown, Showing = showing, OnPasses = onPasses, OnEnded = onEnded,
        };
        ForgetGone(graph);
        run = await WithOverlaps(run, () => new Scope { Nodes = graph.Nodes }, onResult, told => new Run(this, graph, cancellationToken, told) { OnCall = onCall, Showing = showing }).ConfigureAwait(false);
        Trim(run.Number);
        var results = new Dictionary<NodeId, Value>(run.Results);
        PartsAgain(graph, results, onResult, run);
        return results;
    }

    /// <summary>
    /// A run in two parts (C33): first everything but which parts of an assembly overlap, so that the assembly is there as soon as its parts are placed, saying
    /// that they are still being looked for (<see cref="AssemblyValue.Checking"/>); then those, where any aren't known already. The second goes through the
    /// graph again with the first's results in the cache, as what is found travels: to an assembly round that one, out of a loop or a call. What it changes is told,
    /// the graph's own nodes as each is known and those in blocks at the end, and nothing else is told twice. It is the second's results that count, and
    /// nobody has them until it is done.
    /// </summary>
    private async Task<Run> WithOverlaps(Run first, Func<Scope> scope, Action<NodeResult>? onResult, Func<Action<NodeResult>, Run> again)
    {
        await first.Block(scope()).ConfigureAwait(false);
        if (!first.LeftOverlaps)
        {
            return first;
        }

        var whole = scope();
        var own = whole.Nodes.Select(n => n.Id).ToHashSet();
        bool Changed(NodeId node, Value value) => !first.Results.TryGetValue(node, out var before) || !before.Equals(value) || !before.Warnings.SequenceEqual(value.Warnings);
        var second = again(r =>
        {
            if (own.Contains(r.Node) && Changed(r.Node, r.Value))
            {
                onResult?.Invoke(r);
            }
        });
        (second.Number, second.LooksForOverlaps) = (first.Number, true);
        await second.Block(whole).ConfigureAwait(false);
        foreach (var (node, value) in second.Results)
        {
            if (!own.Contains(node) && Changed(node, value))
            {
                onResult?.Invoke(new NodeResult(node, value, false, TimeSpan.Zero));
            }
        }

        return second;
    }

    // Whether a result is in the cache.
    private bool Has(CacheKey key)
    {
        lock (_lock)
        {
            return _cache.ContainsKey(key);
        }
    }

    /// <summary>
    /// An item of a List shown as the model that is an earlier item's part again (C8, the owner's ruling;
    /// <see cref="PartAgain"/>): said on the item, once the run is done, as which Lists are shown is the model's end as it
    /// ran (<see cref="ModelEnd.Shown"/>, the rule the view reads), never a guess before; a List in a function's body on
    /// each of the graph's calls that shows it, each walked by its own run, after "In Pick's body:", as only a call's result is kept. What was said in
    /// the run before, and carried over while this one ran (<see cref="_warned"/>), is confirmed, said anew, or taken away.
    /// </summary>
    private void PartsAgain(Graph graph, Dictionary<NodeId, Value> results, Action<NodeResult>? onResult, Run ran, Function? previewed = null)
    {
        var passes = new Dictionary<string, int>(ran.Passes, StringComparer.Ordinal);
        var shown = ModelEnd.Shown(graph, _registry, results.GetValueOrDefault, Ran(ran.Ran), from: previewed?.Body,
                                   passes: way => passes.TryGetValue(way, out var n) ? n : null);
        var said = new Dictionary<NodeId, List<Notice>>();
        foreach (var (tip, run) in PartAgain.In(graph, _registry, shown.Keys))
        {
            var warning = PartAgain.Warning(graph, _registry, run);
            // On the item; for a List in a function's body, on every call that shows it, each by its own run. Where that
            // node's result is the last pass's of a loop and that pass didn't take it ("not taken"), but an earlier pass's
            // is shown, on the loop.
            IEnumerable<(NodeId Node, Notice Notice)> Placed(ModelEnd.Showing showing)
            {
                var notice = showing.Functions.Count > 0 ? OnCall(graph, run, warning, showing.Functions) : warning;
                var on = showing.Call ?? tip;
                return results.GetValueOrDefault(on) is not (null or ErrorValue or OffValue) ? [(on, notice)]
                    : showing.Earlier is { } loop && results.GetValueOrDefault(on) is null or ErrorValue { Code: "swarf.not-taken" } ? [(loop, InAPass(graph, run, notice, loop, on))]
                    : [];
            }

            foreach (var (node, notice) in shown[run.List] is { Count: > 0 } showings ? showings.SelectMany(Placed) : [(tip, warning)])
            {
                if (results.GetValueOrDefault(node) is not (null or ErrorValue or OffValue) &&
                    !(said.TryGetValue(node, out var list) ? list : said[node] = []).Contains(notice))
                {
                    said[node].Add(notice);
                }
            }
        }

        var warned = new Dictionary<NodeId, (Value Bare, IReadOnlyList<Notice> Said)>();
        foreach (var node in results.Where(r => r.Value.Warnings.Any(w => w.Code == PartAgain.Code)).Select(r => r.Key).Union(said.Keys).ToList())
        {
            var value = results[node];
            var bare = value.Warnings.Any(w => w.Code == PartAgain.Code) ? value with { Warnings = [.. value.Warnings.Where(w => w.Code != PartAgain.Code)] } : value;
            var now = said.TryGetValue(node, out var notices) ? bare with { Warnings = [.. bare.Warnings, .. notices] } : bare;
            if (notices is not null)
            {
                warned[node] = (bare, notices);
            }

            if (!value.Warnings.SequenceEqual(now.Warnings))
            {
                results[node] = now;
                onResult?.Invoke(new NodeResult(node, now, false, TimeSpan.Zero));
            }
        }

        // A preview's is its own: what a run of the graph said is carried over by the graph's runs alone.
        if (previewed is null)
        {
            _warned = warned;
        }
    }

    // The warning as a call says it: in the body of the function holding the List, through the functions between ("In
    // Pick's body (through Top, then Outer): …"); answered there, as the answer changes every call of the function.
    private static Notice OnCall(Graph graph, PartAgain.Run run, Notice warning, IReadOnlyList<string> functions)
    {
        string Name(string id) => graph.Function(id)?.Name ?? "a function";
        var holder = Name(functions[^1]);
        var through = functions.Count > 1 ? $" (through {string.Join(", then ", functions.Take(functions.Count - 1).Select(Name))})" : "";
        var tip = graph[run.Tip].Name ?? "its item";
        return warning.After($"In {holder}'s body{through}") with
        {
            Try = $"Open {holder} (edit the function) and answer it there, on {tip}: Edit it in place or Keep both. The List is in {holder}'s body, so " +
                  $"the answer changes every call of {holder}.",
        };
    }

    // The warning as a loop says it, where what shows it in an earlier pass (the item, or the call) has the last pass's
    // result, one that pass didn't take: said on the loop, and answered where it would have been, on the item (for a call,
    // in its function's body, as the call's words say).
    private static Notice InAPass(Graph graph, PartAgain.Run run, Notice notice, NodeId loop, NodeId on)
    {
        var name = graph[loop].Name ?? "the loop";
        var where = graph[on].Name ?? "its item";
        var tip = graph[run.Tip].Name ?? "its item";
        var why = $"{where} is in a branch of {name}'s body that its last pass didn't take, so it shows that pass's result, not this.";
        return notice.After($"In an earlier pass of {name}") with
        {
            Try = on == run.Tip ? $"{why} Answer it on {tip}: Edit it in place or Keep both." : $"{why} {notice.Carrying.Try}",
        };
    }

    /// <summary>
    /// What the last finished run said of a part twice in a List, by node: the result as it was without it, and what was
    /// said. While the next run works the model out, a node whose result comes back the same carries it over, so the
    /// warning and its answers don't vanish from the problems list and the inspector until the run is done; the pass after
    /// the run confirms it or takes it away. Read while a run goes, replaced when it ends.
    /// </summary>
    private volatile IReadOnlyDictionary<NodeId, (Value Bare, IReadOnlyList<Notice> Said)> _warned = new Dictionary<NodeId, (Value, IReadOnlyList<Notice>)>();

    // Which of a block's nodes ran, by the way it was worked out, a call or a loop's pass (ModelEnd.Shown's walk): null for
    // a way none ran for (a call's result served whole from elsewhere), which is then walked from the graph, so a mistake
    // is a false alarm.
    private static Func<string, IReadOnlySet<NodeId>?> Ran(System.Collections.Concurrent.ConcurrentDictionary<string, System.Collections.Concurrent.ConcurrentDictionary<NodeId, byte>> ran)
    {
        var byPath = ran.ToDictionary(r => r.Key, r => (IReadOnlySet<NodeId>)r.Value.Keys.ToHashSet(), StringComparer.Ordinal);
        return path => byPath.GetValueOrDefault(path) is { Count: > 0 } done ? done : null;
    }

    /// <summary>
    /// A preview of a function's body with its inputs' defaults, so its nodes show results while it is edited (C8). An
    /// input with no default has no value to preview with: the nodes using it say so.
    /// </summary>
    public Task<IReadOnlyDictionary<NodeId, Value>> Preview(Graph graph, Function function, CancellationToken cancellationToken = default,
                                                            Action<NodeResult>? onResult = null) =>
        Preview(graph, function, null, cancellationToken, onResult);

    /// <summary>
    /// A preview of a function's body with given inputs (a call's, from <see cref="CallInputs"/>), and the defaults for
    /// any not given, as the instance <paramref name="way"/> names (null: the defaults' own), checked against what that
    /// instance remembers and raising from it (C14).
    /// </summary>
    public async Task<IReadOnlyDictionary<NodeId, Value>> Preview(Graph graph, Function function, IReadOnlyDictionary<string, Value>? given,
                                                                  CancellationToken cancellationToken = default, Action<NodeResult>? onResult = null,
                                                                  Action<SelectorResult>? onSelection = null, Action<SnapshotResult>? onSnapshot = null,
                                                                  string? way = null, Action<string>? onShown = null, string? showing = null,
                                                                  Action<NodeId, int>? onPasses = null, Action<string, int>? onEnded = null)
    {
        var inputs = function.Inputs.ToDictionary(i => i.Name, i => given?.GetValueOrDefault(i.Name) ?? i.DefaultValue ?? new ErrorValue("swarf.no-preview",
            $"The input \"{i.Name}\" has no default to preview with; give it one, or preview with a call."), StringComparer.Ordinal);
        var run = new Run(this, graph, cancellationToken, onResult) { OnSelection = onSelection, OnSnapshot = onSnapshot, OnShown = onShown, Showing = showing, OnPasses = onPasses, OnEnded = onEnded };
        // The instance previewed (C14): a call's, checked against what that call remembers, or the function's defaults,
        // under a way of their own; nested calls and passes are instances under it, as in the graph's run.
        var previewed = way ?? Ways.Defaults(function.Id);
        ForgetGone(graph);
        run = await WithOverlaps(run, () => new Scope
        {
            Nodes = function.Body, Inputs = inputs, Way = previewed,
            Within = way is null ? $" in {function.Name}, with its defaults" : $" in {function.Name}, {Ways.Named(graph, way)}",
        }, onResult, told => new Run(this, graph, cancellationToken, told) { Showing = showing }).ConfigureAwait(false);
        Trim(run.Number);
        // While a function is edited its body's own Lists are said on their items, where the maker answers them (a call
        // says only where: the answer changes every call of the function).
        var results = new Dictionary<NodeId, Value>(run.Results);
        PartsAgain(graph, results, onResult, run, function);
        return results;
    }

    /// <summary>
    /// The nodes of one block being evaluated (C7, C8): their tasks; what the block works on, for the blocks of an if, a
    /// switch or a loop (D3 of docs/format-4.md: From, or a loop's running result), which a reference to the owner from
    /// inside means and an empty block gives; where the block sits in the block around it (for what is visible, C7);
    /// and what it binds: a loop's variable, or a function's inputs.
    /// </summary>
    private sealed class Scope
    {
        public required ISchematiqList<Node> Nodes { get; init; }
        public Task<Value>[] Tasks { get; set; } = [];
        public Scope? Parent { get; init; }
        public int ParentIndex { get; init; }
        public Task<Value>? Seed { get; init; }
        public NodeId? Loop { get; init; }
        public int Pass { get; init; }
        public IReadOnlyDictionary<string, Value>? Inputs { get; init; }

        /// <summary>Whether its nodes' results are the graph's (not a function's body).</summary>
        public bool Reported { get; init; } = true;

        /// <summary>Whether it is a loop's condition, worked out once more than its body where the loop stops: never an
        /// instance of its own the maker is shown.</summary>
        public bool Condition { get; init; }

        /// <summary>Whether it is a pass after the one the maker chose to see: worked out, but not shown.</summary>
        public bool Hidden { get; init; }

        /// <summary>Whether its results are what the maker sees: the graph's own, or the previewed body's, and not a pass
        /// after the one chosen.</summary>
        public bool Shows => Reported && !Hidden;

        /// <summary>Which instance of its block this is (C14, <see cref="Ways"/>): each call and each loop's pass round it,
        /// from the graph; null for the graph's own nodes outside any loop. A selector in it is checked against, and
        /// remembers, its case for this way.</summary>
        public string? Way { get; init; }

        /// <summary>For a function's body, how a node of it is named after its own name where what it raises is carried
        /// out of it (" in Round, as rounded calls it"); null in the graph.</summary>
        public string? Within { get; init; }

        /// <summary>The way this block is worked out, from the graph: each call it is worked out through, and each pass
        /// of a loop round it, by their ids ("c0/inner", "again#1/pick"); null for the graph's own nodes outside any loop.
        /// Which of a block's nodes ran is kept by it (<see cref="Run.Ran"/>), so each pass of a loop and each call has its
        /// own (<see cref="Graphs.ModelEnd.Shown"/>).</summary>
        public string? Call { get; init; }

        public int Depth { get; init; }

        /// <summary>For an assembly with joints in it: its parts', frames' and joints' results as they were worked out, not told yet, since where
        /// each stands is known only once every joint is (<see cref="Run.Jointed"/>). Null for any other block.</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<NodeId, (bool FromCache, TimeSpan Elapsed)>? Waiting { get; init; }
    }

    /// <summary>One evaluation of one graph.</summary>
    private sealed class Run(Evaluator evaluator, Graph graph, CancellationToken token, Action<NodeResult>? onResult)
    {
        private const int MaxDepth = MaxBlocks;

        /// <summary>This run's number, in the order runs start: the cache marks what each run uses with it.</summary>
        public long Number { get => _number == 0 ? _number = Interlocked.Increment(ref evaluator._runs) : _number; set => _number = value; }

        private long _number;

        /// <summary>Whether it works out which parts of an assembly overlap; else it takes only what is known already (<see cref="WithOverlaps"/>).</summary>
        public bool LooksForOverlaps { get; set; }

        /// <summary>Whether it left any of that to be worked out.</summary>
        public bool LeftOverlaps { get; private set; }

        // Every node's latest result: for a node in a loop's block, the last pass's (C8).
        public System.Collections.Concurrent.ConcurrentDictionary<NodeId, Value> Results { get; } = new();

        /// <summary>Each node that ran in a function's body or a loop's pass, by the way it was worked out
        /// (<see cref="Scope.Call"/>): the branches each call and each pass took, as a body's results aren't kept, a loop's
        /// are its last pass's, and two calls, or two passes, may take different ones.</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<string, System.Collections.Concurrent.ConcurrentDictionary<NodeId, byte>> Ran { get; } = new();

        /// <summary>How many passes each loop ran, by the way to it and its id ("c0/again"): which passes a loop's result
        /// shows (its last; or, for a running list pushed to, every one).</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<string, int> Passes { get; } = new();

        /// <summary>Told each call's inputs, every call reached at any depth, by its way.</summary>
        public Action<CallInputs>? OnCall { get; init; }

        /// <summary>Told what each selector gave where it is written, for every instance reached, by its way (C14): each
        /// pass of a loop and each call has its own, and <see cref="SelectorResult.Shown"/> says which is what the maker
        /// sees there (a loop's last pass, told last).</summary>
        public Action<SelectorResult>? OnSelection { get; init; }

        /// <summary>Told the way of each instance of a loop's or a function's body the maker sees (C14), as it is begun:
        /// for a loop, each pass in turn, so the last told is the last pass's.</summary>
        public Action<string>? OnShown { get; init; }

        /// <summary>Told how many passes each loop the maker sees ran, as it finishes: what choosing a pass chooses among.</summary>
        public Action<NodeId, int>? OnPasses { get; init; }

        /// <summary>Told each loop instance that ran to its end without failing, wherever it is (in a pass, a call, a preview),
        /// by its way without its pass (<see cref="Ways.Within"/>), with how many passes it ran: what a settled run lets go
        /// the passes beyond of (C14).</summary>
        public Action<string, int>? OnEnded { get; init; }

        /// <summary>The instance the maker chose to see (a way), or null for each loop's last pass.</summary>
        public string? Showing { get; init; }

        // The pass of a loop the maker chose to see, where the chosen way names it.
        private int? Wanted(NodeId loop) =>
            Showing is null ? null : Ways.Segments(Showing).Select(Ways.AsPass).FirstOrDefault(p => p is { } q && q.Loop == loop)?.Pass;

        /// <summary>Told the snapshot each sketch that owes one gives (<see cref="SnapshotResult"/>), for sketches whose
        /// nodes' results are the graph's, as <see cref="OnSelection"/> is told selections.</summary>
        public Action<SnapshotResult>? OnSnapshot { get; init; }


        // Whether each sketch's latest solve was served from the cache, for its node's result to say so.
        // By the block it is in, as a function's body called twice at once, or a loop's passes, each have blocks of their own.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<(Scope Block, NodeId Sketch), bool> _solvedFromCache = new();

        // The snapshot last told for each sketch in this run, so that one served again from the cache isn't told again.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<NodeId, Node> _told = new();

        /// <summary>Evaluates a block's nodes, each as a task, and gives the block's result: its last node's, or what it
        /// works on if it has no nodes (an empty branch gives its owner's From).</summary>
        public async Task<Value> Block(Scope scope)
        {
            // The instance the maker sees, where this is one (C14): a loop's passes are told in turn, so the last told is the
            // last pass; a function's body only where it is previewed.
            if (scope.Shows && !scope.Condition && scope.Way is { } shown)
            {
                OnShown?.Invoke(shown);
            }

            scope.Tasks = new Task<Value>[scope.Nodes.Count];
            for (var i = 0; i < scope.Nodes.Count; i++)
            {
                scope.Tasks[i] = Node(scope, i);
            }

            await Task.WhenAll(scope.Tasks).ConfigureAwait(false);
            // Its last node's result. One that is off gives what it hands on, so a loop whose last step is suppressed gives
            // what it worked on; one that hands nothing on (off with nothing, or a reference image: HandingOn.HandsNothingOn)
            // is passed over, as a delete takes it away, and a block with every node so gives what an empty one does.
            OffValue? firstOff = null;
            for (var i = scope.Nodes.Count - 1; i >= 0; i--)
            {
                var value = await scope.Tasks[i].ConfigureAwait(false);
                if (value is OffValue { Passed: { } passed })
                {
                    return passed;
                }

                if (HandingOn.HandsNothingOn(evaluator._registry.Find, scope.Nodes[i], value))
                {
                    firstOff = value as OffValue ?? firstOff;
                    continue;
                }

                return value;
            }

            // Every node off with nothing, and nothing to work on: off with the first's root, as what it holds is (D2,
            // "Suppress"), never an empty block's error. A block of nothing but pictures is an empty one.
            if (scope.Seed is null && firstOff is not null)
            {
                return new OffValue(firstOff.Root, null);
            }

            return scope.Seed is { } seed
                ? await seed.ConfigureAwait(false)
                : new ErrorValue("swarf.empty-block", "An empty block gives what its node works on, its From, and it has none.")
                {
                    Try = "Give the node a From, or put a node in the block.",
                };
        }

        private async Task<Value> Node(Scope scope, int index)
        {
            var node = scope.Nodes[index];
            var clock = Stopwatch.StartNew();
            (Value Value, bool FromCache) result;
            if (!InSketch(scope) && Offs.TryGetValue(node.Id, out var off))
            {
                // Off (D2, "Suppress"): suppressed, or off with a node that is, by the one rule (HandingOn.Offs). Not run,
                // and what it holds is off with it. It hands on its base, the very value its base gave, so nothing above
                // is worked out again; or, with nothing to hand on, nothing.
                Mark(node.Blocks, new OffValue(off.Root, null));
                result = (off.Passes ? await PassOn(node, scope, index, off.Root).ConfigureAwait(false) : new OffValue(off.Root, null), false);
                await Would(node, scope, index, off.Root).ConfigureAwait(false);
            }
            else if (node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal))
            {
                result = (await FunctionCall(node, scope, index).ConfigureAwait(false), false);
            }
            else if (evaluator._registry.Find(node.Operation) is { } flow && Flow.HasBlocks(flow))
            {
                // A sketch's own work is its solve, which the cache may serve; any other flow node's is its blocks' nodes'.
                var value = await RunFlow(node, flow, scope, index).ConfigureAwait(false);
                result = (value, node.Operation == Flow.Sketch && _solvedFromCache.TryRemove((scope, node.Id), out var cached) && cached);
            }
            else
            {
                result = await Operation(node.Operation, node.Version, node.Arguments, scope, index).ConfigureAwait(false);
            }

            // A grave warning (a check that met a bug in Kerf, Notice.Grave) travels with what is made from this node, as a
            // warning raised to travel does (Notice.RaisedAt, C24): a part built on an unchecked result is never shown,
            // exported or fit-checked as checked, and the problems list says it once, here (the review of kerf/offline-14).
            if (result.Value is { Warnings.Count: > 0 } carrying && carrying.Warnings.Any(w => w.Grave && w.RaisedAt is null))
            {
                result = (carrying with { Warnings = [.. carrying.Warnings.Select(w => w.Grave && w.RaisedAt is null ? w with { RaisedAt = node.Id } : w)] }, result.FromCache);
            }

            // A changed selection travels too (C14, C24, 2 December 2026): what is made from this node's result may be wrong
            // with it, so every step made from it says so, until the selection is remembered here or the selector changed. Each
            // says where it came from and what clears it, never as its own fault; the problems list says it once, here.
            // In every pass and every call, each checked against its own case (C14, 3 December 2026), and never at a call, whose
            // body's own words it holds. A selection that can't be checked travels the same way, in words of its own.
            if (!node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal) && result.Value is { Warnings.Count: > 0 } changed &&
                changed.Warnings.Any(w => Travels.ContainsKey(w.Code) && w.RaisedAt is null))
            {
                result = (Raised(changed, node, scope), result.FromCache);
            }

            // What an assembly or a part says of itself (two parts in one place, none at all, a shape since changed) is as true of an assembly it goes
            // in (C36), which is all a maker may be looking at: it travels there, saying whose it is.
            if (result.Value is AssemblyValue or PlacedValue && result.Value.Warnings.Any(w => OfAssemblies.Contains(w.Code) && w.RaisedAt is null))
            {
                result = (Whose(result.Value, node, scope), result.FromCache);
            }

            // What a node holds that was raised at another (a loop's, an if's or a call's body's last node's, a list's item's)
            // is carried here: said in the words of a step made from it, never as this node's own fault, and each once,
            // however many ways it came (a sketch's plane and a model edge of the same carrier).
            if (result.Value is { Warnings.Count: > 0 } holding && holding.Warnings.Any(w => w.RaisedAt is { } at && at != node.Id) &&
                holding.Warnings.Select(w => w.RaisedAt is { } at && at != node.Id ? w.Carried() : w).Distinct().ToList() is var carried &&
                !carried.SequenceEqual(holding.Warnings))
            {
                result = (holding with { Warnings = [.. carried] }, result.FromCache);
            }

            // A list or a group holds its items' warnings on them, not its own: those raised to travel are said on it too, so
            // its row and the inspector mark it as they mark what is made from it (the problems list says each once, where it
            // was raised, as it does any that travel).
            if (result.Value is ListValue or GroupValue or AssemblyValue && Travelling(result.Value).Where(w => w.RaisedAt != node.Id && !result.Value.Warnings.Contains(w)).Distinct().ToList() is { Count: > 0 } held)
            {
                result = (result.Value with { Warnings = [.. result.Value.Warnings, .. held] }, result.FromCache);
            }

            // The threads this node cut are named by it, so a mirror further on can say whose hand it turned: by its name, or
            // by its place; in a function's body, an unnamed node's by what it is, and the call names the function (the
            // review: "2 M3 threads of ycyze96j7e" named a node no maker sees).
            if (result.Value is PartValue { Threads.Count: > 0 } marked && marked.Threads.Any(t => t.Node.Length == 0))
            {
                var name = node.Name ?? (scope.Reported ? $"node {index + 1}" : InBody + (evaluator._registry.Find(node.Operation)?.DisplayName ?? "a step"));
                result = (Kept(marked with { Threads = [.. marked.Threads.Select(t => t.Node.Length == 0 ? t with { Node = name } : t)] }), result.FromCache);
            }

            // An input it uses was off in a way a delete wouldn't hand on: it is off with that input's root, and hands on
            // its own base by the same rule, so what is off follows the chain down and no error is made of it.
            if (result.Value is OffValue { Passed: null } lost && !node.Suppressed && !Offs.ContainsKey(node.Id))
            {
                result = (await PassOn(node, scope, index, lost.Root).ConfigureAwait(false), false);
            }

            // A loop's, an if's, a switch's or a call's result is made by the nodes inside it: marked so where it is made, so
            // whatever later asks what made it (a made-by step, F14), by this node's name or through an input, a path or a
            // list's item, hears the same (SwarfSteps.Problem). A group's and a list's own values are their nodes' results.
            if (result.Value is PartValue or SketchValue && MadeInsideKind(node) is { } kind)
            {
                var mark = (node.Name ?? $"the {kind[(kind.IndexOf(' ', StringComparison.Ordinal) + 1)..]}", kind);
                result = (result.Value switch
                {
                    PartValue p => p with { MadeInside = mark },
                    SketchValue s => s with { MadeInside = mark },
                    var other => other,
                }, result.FromCache);
            }

            // A failure is this node's own until it is given to another (D17): what waits on it names it as the cause.
            if (result.Value is ErrorValue { Cause: null, IsNotRun: false, Code: not "swarf.not-taken" } failed)
            {
                result = (failed with { Cause = node.Id }, result.FromCache);
            }

            // What the last run said of a part twice in a List, carried over while this one runs where the node's result
            // is the same as then (or served from the cache): the pass after the run confirms it, or takes it away.
            if (scope.Reported && evaluator._warned.TryGetValue(node.Id, out var warned) && result.Value is not (ErrorValue or OffValue) &&
                !result.Value.Warnings.Any(w => w.Code == PartAgain.Code) && (result.FromCache || result.Value.Equals(warned.Bare)))
            {
                result = (result.Value with { Warnings = [.. result.Value.Warnings, .. warned.Said] }, result.FromCache);
            }

            if (scope.Call is { } call)
            {
                Ran.GetOrAdd(call, _ => new()).TryAdd(node.Id, 0);
            }

            if (scope.Waiting is { } waiting && node.Operation is Flow.Part or Flow.JointFrame or Flow.Joint)
            {
                waiting[node.Id] = (result.FromCache, clock.Elapsed);
            }
            else if (scope.Shows)
            {
                Results[node.Id] = result.Value;
                onResult?.Invoke(new NodeResult(node.Id, result.Value, result.FromCache, clock.Elapsed));
            }

            return result.Value;
        }

        // What the selectors of a node that is off select of their shapes as those are, told as off, for what they remember to go along with (C14):
        // else a Chamfer suppressed through several edits would be compared over all of them at once. Only where their shape is worked out.
        private async Task Would(Node node, Scope scope, int index, NodeId root)
        {
            foreach (var (path, selector) in OnSelection is null ? [] : SelectorPlace.In(node))
            {
                if (path != SelectorPlace.Taken && (scope.Way is { } way ? selector.Cases[way] is not null : selector.Expect is not null) &&
                    await WorkedOut(selector, scope, index, path, unused: true).ConfigureAwait(false) is SelectionValue would)
                {
                    OnSelection!(new SelectorResult(new SelectorPlace(node.Id, path, scope.Way), new OffValue(root, null) { Would = would }) { Shown = scope.Shows });
                }
            }
        }

        // What a node is whose result the nodes inside it made ("a Repeat", "a call of the function Ease"); null for any other.
        private string? MadeInsideKind(Node node) =>
            node.Operation.StartsWith(Function.Prefix, StringComparison.Ordinal)
                ? $"a call of the function {graph.Function(node.Operation)?.Name ?? node.Operation}"
                : evaluator._registry.Find(node.Operation) is { } op && Flow.TakesFrom(op.Id) ? Article(op.DisplayName) : null;

        // What is off in this graph (HandingOn.Offs), worked out once for the run.
        private IReadOnlyDictionary<NodeId, Off> Offs => _offs ??= HandingOn.Offs(graph, evaluator._registry);

        private IReadOnlyDictionary<NodeId, Off>? _offs;

        // Whether a block is a sketch's drawing, whose nodes are never suppressed (HandingOn.CanSuppress): the solve takes
        // them whole.
        private static bool InSketch(Scope scope) => scope.Parent is { } parent && parent.Nodes[scope.ParentIndex].Operation == Flow.Sketch;

        /// <summary>
        /// What a node that is off hands on (HandingOn, the one rule a delete shares): its base's value, as that base
        /// gave it, as off with <paramref name="root"/>; where the base is itself off with nothing to hand on, nothing,
        /// off with the base's root (the first suppressed node up the chain); and where it has no base, nothing.
        /// </summary>
        private async Task<Value> PassOn(Node node, Scope scope, int index, NodeId root)
        {
            if (HandingOn.BaseOf(graph, evaluator._registry, node) is not { } @base)
            {
                return new OffValue(root, null);
            }

            var (pending, _) = Resolve(@base.Reference, @base.Parameter, scope, index, @base.Parameter.Name);
            var given = await pending.ConfigureAwait(false);
            return given is OffValue off
                ? off.Passed is { } passed ? new OffValue(root, passed) : new OffValue(off.Root, null)
                : new OffValue(root, given);
        }

        /// <summary>
        /// A value as an input takes it (HandingOn): what a node that is off hands on, which the input then checks as it
        /// checks anything it is given; off with nothing, it stays off, and so is what takes it (the rule has made that
        /// node off already, so this is only ever met where it is so). A list is given its items as a delete would leave
        /// it, each off item handing on what it hands on, or left out where it has nothing. Anything else as it is.
        /// </summary>
        private static Value Handed(Value value, Parameter? parameter) => value switch
        {
            OffValue { Passed: { } passed } => Handed(passed, parameter),
            ListValue list when list.Items.Any(i => i is OffValue or ListValue || i.HandsNothingOn) => Listed(list),
            // A group goes where a shape goes as its shape, which may be a list.
            GroupValue { Shape: ListValue list } group when Handed(list, parameter) is var handed && !ReferenceEquals(handed, list) => group with { Shape = handed },
            _ => value,
        };

        private static ListValue Listed(ListValue list)
        {
            var given = list.Items.Select(item => item is OffValue or ListValue ? Handed(item, null) : item).ToList();
            var items = given.Where(item => item is not OffValue && !item.HandsNothingOn).ToSchematiqList();
            if (items.SequenceEqual(list.Items))
            {
                return list;
            }

            // Counted in the list as it was first made, so past any it was already made without.
            var places = Enumerable.Range(1, given.Count + list.LeftOut.Count).Except(list.LeftOut).ToList();
            var off = given.Select((item, k) => (item, k)).Where(x => x.item is OffValue).Select(x => places[x.k]);
            return list with { Items = items, LeftOut = list.LeftOut.Concat(off).Order().ToSchematiqList() };
        }

        /// <summary>Gives every node in some blocks the same result: the nodes of a branch not taken, or of a loop that
        /// didn't run.</summary>
        private void Mark(IEnumerable<Block> blocks, Value value)
        {
            foreach (var node in blocks.SelectMany(b => b.Nodes))
            {
                Results[node.Id] = value;
                onResult?.Invoke(new NodeResult(node.Id, value, false, TimeSpan.Zero));
                Mark(node.Blocks, value);
            }
        }

        // ----- Control flow (C8)

        // What a block works on, as its nodes are given it: what an off From hands on, or off.
        // A placed part is refused here, as an If's or a loop's From is looked at by none of the checks an input is.
        private static async Task<Value> HandedFrom((Task<Value> Value, string Source) from, Parameter parameter) =>
            Handed(await from.Value.ConfigureAwait(false), parameter) is var value && parameter.RefusesAssembly(value, from.Source) is { } refused ? refused : value;

        private async Task<Value> RunFlow(Node node, Operation operation, Scope scope, int index)
        {
            // From isn't waited for with the node's own inputs: the nodes in its blocks that don't use it run at once, as
            // independent nodes do (C12), and those that do wait for it as for any input. So a From that failed stops
            // only what uses it.
            var own = Flow.TakesFrom(operation.Id) ? node.Arguments.Remove(Flow.From) : node.Arguments;
            var (values, failure) = await Arguments(operation, own, scope, index).ConfigureAwait(false);
            // A From whose node was deleted is this node's own fault, not a failure further up: it says so itself, and
            // its blocks wait on it, whether or not they use what it worked on (D2).
            if (failure is null && node.Arguments.GetValueOrDefault(Flow.From) is Missing gone)
            {
                failure = MissingInput(operation.Parameter(Flow.From)!, gone);
            }

            if (failure is OffValue)
            {
                Mark(node.Blocks, failure);
                return failure;
            }

            if (failure is ErrorValue ownFailure)
            {
                Mark(node.Blocks, ErrorValue.NotRun($"{operation.DisplayName}'s own input", ownFailure, node.Id));
                return ownFailure;
            }

            if (scope.Depth >= MaxDepth)
            {
                return new ErrorValue(TooDeep, $"Blocks nest more than {MaxDepth} deep here: Swarf works out groups, lists, loops, ifs, switches and sketches " +
                                               $"at most {MaxDepth} inside each other (a function's body one fewer, as its call is one).")
                {
                    Try = "Take something out of the blocks round it.",
                };
            }

            // What its blocks work on (D3 of docs/format-4.md): an if's, a switch's or a loop's From, said by the node
            // and never found by its place. A group, a list and a sketch give their nodes nothing: those refer to the
            // nodes outside directly.
            var seed = Flow.TakesFrom(operation.Id) && node.Arguments.TryGetValue(Flow.From, out var from)
                ? HandedFrom(Resolve(from, operation.Parameter(Flow.From)!, scope, index, Flow.From), operation.Parameter(Flow.From)!)
                : null;

            var loops = operation.Id is Flow.Repeat or Flow.While or Flow.Until;
            // A loop's pass is a way of its own (ModelEnd.Pass), so what ran in each pass is kept apart: a running list
            // shows every pass's result, not the last alone.
            Scope Inner(Block? block, Task<Value>? start, int pass = 0, bool condition = false) => new()
            {
                Waiting = operation.Id == Flow.Assembly && block?.Nodes.Any(n => n.Operation == Flow.Joint || n.Arguments.ContainsKey("placed-by")) == true ? new() : null,
                Condition = condition,
                Nodes = block?.Nodes ?? SchematiqList.Empty<Node>(), Parent = scope, ParentIndex = index, Seed = start,
                Loop = loops ? node.Id : null, Pass = pass, Reported = scope.Reported, Within = scope.Within,
                // A pass after the one the maker chose to see isn't shown, so what is shown is that pass's (or the last,
                // where the loop doesn't reach it): C14, the code review's MUST 1.
                Hidden = scope.Hidden || (loops && Wanted(node.Id) is { } wanted && pass > wanted),
                Way = loops ? Ways.Pass(scope.Way, node.Id, pass) : scope.Way,
                Call = loops ? ModelEnd.Pass(scope.Call, node.Id, pass) : scope.Call, Depth = scope.Depth + 1,
            };

            switch (operation.Id)
            {
                case Flow.Group:
                {
                    // A group: its block's named nodes give its values, by name (C8); a failed one fails the group, saying which.
                    var block = Inner(node.Block("nodes"), seed);
                    await Block(block).ConfigureAwait(false);
                    var named = SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal);
                    for (var i = 0; i < block.Nodes.Count; i++)
                    {
                        if (block.Nodes[i].Name is not { } name)
                        {
                            continue;
                        }

                        var value = await block.Tasks[i].ConfigureAwait(false);
                        // A node whose kind hands nothing on (a reference image) is no member, as a delete would leave it.
                        if (evaluator._registry.Find(block.Nodes[i].Operation)?.HandsNothingOn == true)
                        {
                            continue;
                        }

                        if (value is ErrorValue e)
                        {
                            return Within(e, $"Its node \"{name}\" failed: {e.Carrying.Message}");
                        }

                        named = named.SetItem(name, value);
                    }

                    // Its shape, its last node that makes one (Flow.ShapeOf): a failed one fails the group, as a failed
                    // named node does, so nothing using it quietly gets an earlier shape.
                    Value? shape = null;
                    // One off with nothing to hand on is passed over; one that hands something on gives that (D2, "Suppress").
                    if (Flow.ShapeOf(node, evaluator._registry.Find, id => block.Nodes.ToList().FindIndex(n => n.Id == id) is var at &&
                                                                           HandingOn.HandsNothingOn(evaluator._registry.Find, block.Nodes[at], block.Tasks[at].Result)) is { } made)
                    {
                        shape = OffValue.Shown(await block.Tasks[block.Nodes.ToList().FindIndex(n => n.Id == made.Id)].ConfigureAwait(false));
                        shape = shape is GroupValue inner ? inner.Shape : shape; // a group ending in a group has that one's
                        if (shape is ErrorValue e)
                        {
                            return Within(e, $"Its shape, {made.Name ?? "its last shape"}, failed: {e.Carrying.Message}");
                        }
                    }

                    return new GroupValue(named) { Shape = shape };
                }

                case Flow.Sketch:
                {
                    // One block (docs/sketch-nodes.md): its Number nodes run as any block's do; its geometry and
                    // constraints wait for the one solve, which first takes each dimension's value from what it refers to.
                    var block = Inner(node.Block(Sketching.SketchNodes.Nodes), seed);
                    var waiting = new Dictionary<NodeId, TaskCompletionSource<Value>>();
                    block.Tasks = new Task<Value>[block.Nodes.Count];
                    for (var i = 0; i < block.Nodes.Count; i++)
                    {
                        if (Sketching.SketchNodes.InSketchOnly(block.Nodes[i].Operation))
                        {
                            var done = new TaskCompletionSource<Value>(TaskCreationOptions.RunContinuationsAsynchronously);
                            waiting[block.Nodes[i].Id] = done;
                            block.Tasks[i] = done.Task;
                        }
                        else
                        {
                            block.Tasks[i] = Node(block, i);
                        }
                    }

                    var given = new Dictionary<NodeId, Value>();
                    foreach (var (id, (argument, problem)) in Sketching.SketchNodes.Values(node))
                    {
                        var at = Enumerable.Range(0, block.Nodes.Count).First(i => block.Nodes[i].Id == id);
                        var parameter = evaluator._registry.Find(block.Nodes[at].Operation)?.Parameter("value") ?? new Parameter("value", "Value", ValueKind.Number);
                        given[id] = problem is not null
                            ? new ErrorValue("swarf.sketch-value", $"It can't take its value: {problem}")
                            : Handed(await Resolve(argument!, parameter, block, at, parameter.Name).Value.ConfigureAwait(false), parameter);
                    }

                    // Each pattern's and offset's sizes that name something (C20): worked out before the solve, as a dimension's
                    // value is; one worked out from the sketch's own solve would wait on itself, so it is refused.
                    var sizes = new Dictionary<(NodeId, string), Value>();
                    foreach (var (id, name, argument) in Sketching.SketchNodes.Sizes(node))
                    {
                        var at = Enumerable.Range(0, block.Nodes.Count).First(i => block.Nodes[i].Id == id);
                        var parameter = evaluator._registry.Find(block.Nodes[at].Operation)?.Parameter(name) ?? new Parameter(name, name, ValueKind.Number);
                        sizes[(id, name)] = Sketching.SketchNodes.DependsOnSolve(node, argument)
                            ? new ErrorValue("swarf.sketch-value", $"It can't take its {name}: it is worked out from the sketch's own solved geometry, so the solve would depend on itself.")
                            : Handed(await Resolve(argument, parameter, block, at, parameter.Name).Value.ConfigureAwait(false), parameter);
                    }

                    // Each model edge's edge (F11b): its selector worked out where it is written, as any selector is (so it is
                    // owed, paid and checked against what it remembers), then projected onto the sketch's plane.
                    var edges = new Dictionary<NodeId, Value>();
                    for (var at = 0; at < block.Nodes.Count; at++)
                    {
                        if (!Sketching.ModelEdges.Is(block.Nodes[at]))
                        {
                            continue;
                        }

                        var parameter = evaluator._registry.Find(block.Nodes[at].Operation)!.Parameter(Sketching.ModelEdges.Of)!;
                        Value selected;
                        if (block.Nodes[at].Arguments.TryGetValue(parameter.Name, out var edge))
                        {
                            var (pending, source) = Resolve(edge, parameter, block, at, parameter.Name);
                            selected = Handed(await pending.ConfigureAwait(false), parameter);
                            selected = selected is ErrorValue notSelected && source != "" ? ErrorValue.NotRun(source, notSelected) : selected;
                        }
                        else
                        {
                            selected = new ErrorValue(Sketching.ModelEdges.NoEdge, "No edge chosen yet: a model edge is one edge of the model, seen on the sketch's plane.")
                            {
                                Try = "Pick the edge in the view, in sketch mode, with Model edge.",
                            };
                        }

                        // A line's ends named by where they were when the sketch was last drawn, as its node stores it (D11).
                        var modelEdge = block.Nodes[at];
                        edges[modelEdge.Id] = selected is OffValue ? selected : Sketching.ModelEdges.Project(selected, (PlaneValue)values[0], Sketching.ModelEdges.Projection.Stored(modelEdge),
                            modelEdge.Name ?? Sketching.SketchNodes.Names(node).GetValueOrDefault(modelEdge.Id));
                    }

                    // A dimension's value or a model edge off with nothing to hand on: the sketch is off with it, as the
                    // line a model edge's delete would leave it missing (D2), and its drawing with it.
                    if (given.Values.Concat(edges.Values).Concat(sizes.Values).OfType<OffValue>().FirstOrDefault() is { } offInside)
                    {
                        var off = new OffValue(offInside.Root, null);
                        foreach (var (id, done) in waiting)
                        {
                            if (scope.Shows)
                            {
                                Results[id] = off;
                                onResult?.Invoke(new NodeResult(id, off, false, TimeSpan.Zero));
                            }

                            done.SetResult(off);
                        }

                        await Task.WhenAll(block.Tasks).ConfigureAwait(false);
                        return off;
                    }

                    var (solved, solvedFromCache) = await Solve(node, given, edges, values[0], sizes, scope.Way).ConfigureAwait(false);
                    _solvedFromCache[(scope, node.Id)] = solvedFromCache;
                    // Told once: a snapshot served again from the cache, the last told for this sketch in this run (a loop's
                    // passes that all solve it alike), isn't told again. One another pass gave in between is, so the last
                    // told is still the last pass's.
                    // Never one worked out through a step that is off: it would remember the model without that step, and
                    // switching the step back on would find the sketch moved (D2, "Suppress").
                    if (solved.Snapshot is { } snapshot && scope.Shows && !HandingOn.Downstream(graph).Contains(node.Id) &&
                        !(solvedFromCache && _told.TryGetValue(node.Id, out var last) && ReferenceEquals(last, snapshot)))
                    {
                        _told[node.Id] = snapshot;
                        OnSnapshot?.Invoke(new SnapshotResult(node.Id, snapshot));
                    }
                    foreach (var (id, done) in waiting)
                    {
                        var value = solved.Nodes.GetValueOrDefault(id) ?? ErrorValue.NotRun("the sketch's solve", null, node.Id);
                        if (scope.Shows)
                        {
                            Results[id] = value;
                            onResult?.Invoke(new NodeResult(id, value, solvedFromCache, TimeSpan.Zero));
                        }

                        done.SetResult(value);
                    }

                    await Task.WhenAll(block.Tasks).ConfigureAwait(false);
                    return solved.Result;
                }

                case Flow.Assembly:
                {
                    // An assembly: its Parts in order, each worked out as any node is, so parts that wait on different shapes don't
                    // wait on each other, and moving one works out that one; the assembly says which is grounded and which are alike.
                    var block = Inner(node.Block("nodes"), seed);
                    await Block(block).ConfigureAwait(false);
                    var results = new Value[block.Nodes.Count];
                    for (var i = 0; i < results.Length; i++)
                    {
                        results[i] = await block.Tasks[i].ConfigureAwait(false);
                    }

                    // Said before what follows from it: a frame found by one of the names says less.
                    var unusable = AssemblyShapes.NameProblem(node) is { } names ? new ErrorValue(BuiltIn.PartNames, $"Its parts' names can't be used: {names}.") { Try = "Rename it." } : null;
                    if (block.Waiting is null)
                    {
                        return unusable ?? await Checked(Assembled(node.Id, block.Nodes, results)).ConfigureAwait(false);
                    }

                    var (stands, unplaced) = await Jointed(node.Id, block, results).ConfigureAwait(false);
                    for (var i = 0; i < stands.Length; i++)
                    {
                        if (scope.Shows && block.Waiting.TryGetValue(block.Nodes[i].Id, out var how))
                        {
                            Results[block.Nodes[i].Id] = stands[i];
                            onResult?.Invoke(new NodeResult(block.Nodes[i].Id, stands[i], how.FromCache, how.Elapsed));
                        }
                    }

                    // What failed of its own is said before what couldn't be placed for it.
                    // Its parts are compared once each is where its joints put it.
                    return unusable ?? Failing(block.Nodes, results) ?? unplaced ?? await Checked(Assembled(node.Id, block.Nodes, stands)).ConfigureAwait(false);
                }

                case Flow.List:
                {
                    // A list: every node of its block is an item, in order (C8); a failed one fails the list, saying which.
                    var block = Inner(node.Block("items"), seed);
                    await Block(block).ConfigureAwait(false);
                    var items = new List<Value>();
                    for (var i = 0; i < block.Nodes.Count; i++)
                    {
                        var value = await block.Tasks[i].ConfigureAwait(false);
                        // A node whose kind hands nothing on (a reference image) is no item, as a delete would leave it.
                        if (evaluator._registry.Find(block.Nodes[i].Operation)?.HandsNothingOn == true)
                        {
                            continue;
                        }

                        if (value is ErrorValue e)
                        {
                            return Within(e, $"Item {i} failed: {e.Carrying.Message}");
                        }

                        items.Add(value);
                    }

                    return new ListValue(items.ToSchematiqList());
                }

                case Flow.If:
                {
                    var taken = ((BooleanValue)values[0]).Boolean ? "then" : "else";
                    Mark(node.Blocks.Where(b => b.Name != taken), Flow.NotTaken);
                    return await Block(Inner(node.Block(taken), seed)).ConfigureAwait(false);
                }

                case Flow.Switch:
                {
                    var key = Flow.CaseKey(values[0]);
                    var block = node.Block(Flow.CasePrefix + key) ?? node.Block(Flow.Default);
                    if (block is null)
                    {
                        Mark(node.Blocks, Flow.NotTaken);
                        return new ErrorValue("swarf.no-case", $"No case matches {values[0].Worded}, and there is no default.");
                    }

                    Mark(node.Blocks.Where(b => b != block), Flow.NotTaken);
                    return await Block(Inner(block, seed)).ConfigureAwait(false);
                }

                case Flow.Repeat:
                {
                    var count = ((NumberValue)values[0]).Number;
                    if (Checks.BadPasses(count) is { } bad)
                    {
                        Mark(node.Blocks, ErrorValue.NotRun("the count", null, node.Id));
                        return new ErrorValue("swarf.bad-count", bad);
                    }

                    if (count == 0)
                    {
                        Mark(node.Blocks, new ErrorValue("swarf.no-passes", "Not run: the loop runs no passes."));
                    }

                    var current = seed;
                    for (var pass = 0; pass < count; pass++)
                    {
                        var result = await Block(Inner(node.Block("body"), current, pass)).ConfigureAwait(false);
                        if (result is ErrorValue e)
                        {
                            return Failed(e, pass);
                        }

                        current = Task.FromResult(result);
                    }

                    Passes[ModelEnd.Way(scope.Call, node.Id)] = (int)count;
                    if (scope.Shows)
                    {
                        OnPasses?.Invoke(node.Id, (int)count);
                    }

                    OnEnded?.Invoke(Ways.Within(scope.Way, node.Id), (int)count);

                    return current is null ? new ErrorValue("swarf.empty-block", "The loop runs no passes, and has no From to give.") : LoopNoted(await current.ConfigureAwait(false), node, scope);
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
                            if (await Condition(Inner(node.Block("condition"), current, passes, condition: true)).ConfigureAwait(false) is { } stop)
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

                        var result = await Block(Inner(node.Block("body"), current, passes)).ConfigureAwait(false);
                        if (result is ErrorValue failed)
                        {
                            return Failed(failed, passes);
                        }

                        current = Task.FromResult(result);
                        passes++;
                        if (until)
                        {
                            var done = await Condition(Inner(node.Block("condition"), current, passes - 1, condition: true)).ConfigureAwait(false);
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
                        Mark(node.Blocks.Where(b => b.Name == "body"), new ErrorValue("swarf.no-passes", "Not run: the loop runs no passes."));
                    }

                    Passes[ModelEnd.Way(scope.Call, node.Id)] = passes;
                    if (scope.Shows)
                    {
                        OnPasses?.Invoke(node.Id, passes);
                    }

                    OnEnded?.Invoke(Ways.Within(scope.Way, node.Id), passes);

                    return current is null ? new ErrorValue("swarf.empty-block", "The loop runs no passes, and has no From to give.") : LoopNoted(await current.ConfigureAwait(false), node, scope);
                }

                default:
                    throw new UnreachableException($"A flow operation Swarf doesn't run: {operation.Id}.");
            }
        }

        /// <summary>
        /// A sketch's solve, and its result put on its plane, served from the cache as an operation's result is (C12), so
        /// a sketch nothing above has changed gives the very value it gave before, and what takes it (an Extrude, and all
        /// that follows) is served from the cache too. Its key is everything the solve reads: the sketch's node whole (its
        /// geometry, constraints, dimensions as written, model edges with where they were stored, its plane as written),
        /// each value a dimension takes from elsewhere, each model edge's projection with what it says, the names of the
        /// nodes its dimensions refer to (which Kerf's messages use), and the plane it is put on.
        /// </summary>
        private async Task<(Sketching.SketchNodes.Solved Solved, bool FromCache)> Solve(Node node, IReadOnlyDictionary<NodeId, Value> given,
                                                                                         IReadOnlyDictionary<NodeId, Value> edges, Value? plane,
                                                                                         IReadOnlyDictionary<(NodeId, string), Value> sizes, string? way)
        {
            var nodes = Sketching.SketchNodes.NodesOf(node);
            var names = new Dictionary<NodeId, string?>();
            foreach (var id in nodes.SelectMany(n => References(n.Arguments.Values)))
            {
                names.TryAdd(id, graph.Find(id)?.Node.Name);
            }

            // The plane's warnings (a face's selection that changed) are the sketch's too, as BuiltIn.OnPlane puts them,
            // but nothing in the solve reads them: added after it, so a selection remembered anew doesn't solve it again.
            var bare = plane is PlaneValue { Warnings.Count: > 0 } warned ? warned with { Warnings = [] } : plane;
            var key = new List<object?> { node, bare };
            foreach (var inner in nodes)
            {
                if (given.TryGetValue(inner.Id, out var value))
                {
                    key.AddRange(["given", inner.Id, value]);
                }

                if (edges.TryGetValue(inner.Id, out var edge))
                {
                    key.AddRange(["edge", inner.Id, edge]);
                }
            }

            // Each pattern's and offset's sizes worked out from elsewhere (C20), in a fixed order (by id, then parameter): a
            // count driven from a Number is another key when the Number changes.
            foreach (var ((id, parameter), value) in sizes.OrderBy(s => s.Key.Item1.Value, StringComparer.Ordinal).ThenBy(s => s.Key.Item2, StringComparer.Ordinal))
            {
                key.AddRange(["size", id, parameter, value]);
            }

            foreach (var (id, name) in names.OrderBy(n => n.Key.ToString(), StringComparer.Ordinal))
            {
                key.AddRange(["name", id, name]);
            }

            var (result, fromCache) = await evaluator.Compute(new CacheKey(Flow.Sketch, node.Version, [.. key]), "The sketch's solve", () =>
            {
                if (evaluator.SolveFault?.Invoke(node) is { } fault)
                {
                    throw fault;
                }

                var solved = Sketching.SketchNodes.Evaluate(node, given, id => names.TryGetValue(id, out var name) ? name : graph.Find(id)?.Node.Name, edges, sizes);
                // Drawn in its own XY, then put on its plane (D11): its named values stay in its own coordinates.
                return new SolvedSketch(solved.Result is SketchValue drawn && bare is PlaneValue on ? solved with { Result = BuiltIn.OnPlane(drawn, on) } : solved);
            }, Number, token, own: true, place: new SelectorPlace(node.Id, "", way)).ConfigureAwait(false);

            // A fault in the solve isn't caught (own: it reaches the store's boundary, as it always did, and is never
            // cached), so what comes back is always a solve.
            var done = (SolvedSketch)result;
            return done.Solved.Result is SketchValue placed && plane?.Warnings.Count > 0
                ? (done.Solved with { Result = placed with { Warnings = [.. placed.Warnings, .. plane!.Warnings] } }, fromCache)
                : (done.Solved, fromCache);

            static IEnumerable<NodeId> References(IEnumerable<Argument> arguments) => arguments.SelectMany(argument => argument switch
            {
                NodeReference r => [r.Node],
                PathReference p => References([p.Root]),
                Call c => References(c.Arguments.Values),
                Selector s => References(s.Arguments),
                ArgumentList l => References(l.Items),
                _ => [],
            });
        }

        // The results of an assembly's nodes with every part where it stands (Joints.Places), and why its joints can't place them, where they
        // can't: each part they were to place then says it didn't run, and is never shown where it was drawn.
        private async Task<(Value[] Results, ErrorValue? Problem)> Jointed(NodeId assembly, Scope block, Value[] results)
        {
            var (nodes, stands) = (block.Nodes, (Value[])results.Clone());
            var on = Enumerable.Range(0, nodes.Count).Where(i => results[i] is PlacedValue).ToList();
            var ties = AssemblyShapes.Ties(graph, nodes, Offs);
            (ErrorValue Error, string Why)? stopped = null;
            if (ties.FirstOrDefault(t => results[t.At] is ErrorValue) is { } failed)
            {
                stopped = ((ErrorValue)results[failed.At], $"the joint {failed.Name}");
            }
            else if (Enumerable.Range(0, nodes.Count).Where(i => nodes[i].Operation == Flow.Part && results[i] is ErrorValue).Take(1).ToList() is [var broken])
            {
                stopped = ((ErrorValue)results[broken], $"the part {AssemblyShapes.Called(nodes, broken)}");
            }

            (Kerf.Topology.Placement Place, int By)[] places = [];
            ErrorValue? problem = null;
            var live = ties.Where(t => results[t.At] is JointValue).ToList();
            if (stopped is null)
            {
                try
                {
                    places = Joints.Places([.. on.Select(i => (AssemblyShapes.Called(nodes, i), results[i] is PlacedValue { ByJoints: false } still ? still.Place : (Kerf.Topology.Placement?)null))],
                        [.. live.Select(t => (t.Name, on.IndexOf(t.Moves), on.IndexOf(t.Against), ((JointValue)results[t.At]).Between))],
                        [.. ties.Where(t => t.Off is not null).Select(t => (on.IndexOf(t.Moves), on.IndexOf(t.Against), t.Off!))]);
                }
                catch (Refused refused)
                {
                    problem = ErrorValue.Of(refused) with { Cause = assembly };
                    stopped = (problem, "placing the assembly's parts by its joints");
                }
            }

            for (var k = 0; k < on.Count; k++)
            {
                if (results[on[k]] is not PlacedValue { ByJoints: true } part)
                {
                    continue;
                }

                if (stopped is var (error, why))
                {
                    stands[on[k]] = ErrorValue.NotRun(why, error, assembly);
                    continue;
                }

                // One copy for a shape and a place, so a part no joint has moved is the same value and isn't drawn again; an assembly is put there whole.
                var place = places[k].Place;
                var (moved, _) = await evaluator.Compute(new CacheKey("assembly: a part where its joints put it", 1, [Bare(part.Shape), new PlaneValue(place.Frame)]), "Placing a part by its joints",
                    () => BuiltIn.Held(Bare(part.Shape), place), Number, token).ConfigureAwait(false);
                stands[on[k]] = moved is ErrorValue unmade ? unmade : part with { Place = place, Placed = moved, By = live[places[k].By].Name };
            }

            for (var i = 0; i < nodes.Count; i++)
            {
                stands[i] = stands[i] switch
                {
                    JointFrameValue frame => WhereItIs(frame),
                    JointValue joint => joint with
                    {
                        Move = WhereItIs(joint.Move), Against = WhereItIs(joint.Against),
                        Places = stopped is null && Array.FindIndex(places, p => p.By >= 0 && live[p.By].At == i) is >= 0 and var placed ? AssemblyShapes.Called(nodes, on[placed]) : null,
                    },
                    var other => other,
                };
            }

            return (stands, problem);

            JointFrameValue WhereItIs(JointFrameValue frame) =>
                nodes.ToList().FindIndex(n => n.Id == frame.Part) is >= 0 and var at && stands[at] is PlacedValue there ? frame with { Place = there.Place } : frame;
        }

        // Why an assembly fails with one of its nodes; null where none has failed that it needs. A joint always is: a part may stand where it does by it.
        private static ErrorValue? Failing(IReadOnlyList<Node> nodes, Value[] results)
        {
            // A joint that didn't run is said by what failed before it.
            for (var i = 0; i < nodes.Count; i++)
            {
                if (results[i] is ErrorValue failed && (nodes[i].Operation is Flow.Part or Flow.Joint || nodes[i].Name is not null))
                {
                    var what = nodes[i].Operation switch { Flow.Part => "part", Flow.Joint => "joint", Flow.JointFrame => "joint frame", _ => "node" };
                    return Within(failed, $"Its {what} \"{nodes[i].Name ?? AssemblyShapes.Called(nodes, i)}\" failed: {failed.Carrying.Message}");
                }
            }

            return null;
        }

        // An assembly of what its nodes gave, or why there is none.
        private Value Assembled(NodeId assembled, IReadOnlyList<Node> nodes, Value[] results)
        {
            if (Failing(nodes, results) is { } fails)
            {
                return fails;
            }

            var parts = new List<AssemblyPart>();
            // Each shape's number is its place among all of them, in the order AssemblyValue.Every goes through them; an inner assembly's own is below 0.
            var (shapes, inners) = (new Dictionary<Value, int>(), new Dictionary<Value, int>());
            var joints = new List<AssemblyJoint>();
            var carried = new List<Notice>();
            var (leftOut, named) = (new List<string>(), SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal));
            var (grounded, off) = (new List<AssemblyPart>(), new List<(string Name, string Why, bool Asked)>());
            string? firstOff = null;
            for (var i = 0; i < nodes.Count; i++)
            {
                var (inner, called) = (nodes[i], AssemblyShapes.Called(nodes, i));
                var isPart = inner.Operation == Flow.Part;
                if (!isPart)
                {
                    // What a frame or a joint warns of is the assembly's too: the parts beyond it stand where it puts them.
                    if (inner.Operation is Flow.JointFrame or Flow.Joint)
                    {
                        carried.AddRange(Travelling(results[i]).Where(w => !carried.Contains(w)));
                    }

                    if (results[i] is JointValue joint)
                    {
                        joints.Add(new AssemblyJoint(inner.Id, called, joint));
                    }

                    named = inner.Name is { } name ? named.SetItem(name, results[i]) : named;
                    continue;
                }

                if (results[i] is not PlacedValue placed)
                {
                    // Off, as it is suppressed or its shape is. It still says whether it is the grounded one, as far as it is written in it.
                    var why = AssemblyShapes.Off(nodes, i);
                    firstOff ??= !AssemblyShapes.ByJoints(inner) && off.Count == 0 && parts.TrueForAll(p => p.Placed.ByJoints) ? why : null;
                    leftOut.Add(called);
                    off.Add((called, why, inner.Arguments.GetValueOrDefault("grounded") is Literal { Value: BooleanValue { Boolean: true } }));
                    continue;
                }

                int kind;
                if (placed.Inner is { } whole)
                {
                    foreach (var leaf in whole.Every)
                    {
                        shapes.TryAdd(leaf.Part.Placed.Shape, shapes.Count);
                    }

                    inners.TryAdd(whole, -1 - inners.Count);
                    kind = inners[whole];
                    leftOut.AddRange(whole.LeftOut.Select(n => $"{called}.{n}"));
                }
                else
                {
                    shapes.TryAdd(placed.Shape, shapes.Count);
                    kind = shapes[placed.Shape];
                }

                var (shapeName, shapeNode) = AssemblyShapes.Of(graph, inner);
                parts.Add(new AssemblyPart(inner.Id, called, placed, shapeName, shapeNode, kind) { IsNamed = inner.Name is not null });
                if (placed.Grounded)
                {
                    grounded.Add(parts[^1]);
                }
            }

            if (grounded.Count > 1)
            {
                return new ErrorValue(BuiltIn.TwoGrounded, $"Its parts \"{grounded[0].Name}\" and \"{grounded[1].Name}\"{(grounded.Count > 2 ? $", and {grounded.Count - 2} more," : "")} " +
                                                           "each say they are the grounded one, and only one part stays still.")
                {
                    Try = $"Set Grounded to no on every one of them but the part that stays still.",
                };
            }

            // The one that says so; or else the first. Where that one is off nothing is grounded, and it is said, rather than
            // the next taking its place, since turning it on again would then move the rest.
            var notGrounded = grounded.Count > 0 ? null : off.FirstOrDefault(o => o.Asked).Why ?? firstOff;
            var assembly = new AssemblyValue(parts.ToSchematiqList())
            {
                Node = assembled,
                Grounded = grounded.Count > 0 ? grounded[0].Node : notGrounded is null ? parts.Find(p => !p.Placed.ByJoints)?.Node : null,
                WhyNotGrounded = notGrounded, LeftOut = leftOut.ToSchematiqList(), Named = named, Joints = joints.ToSchematiqList(), Warnings = [.. carried],
            };
            // One shape twice in one place looks like one part, and is two in every file and every count.
            var together = parts.GroupBy(p => (p.Kind, AssemblyValue.Where(p.Placed))).Where(g => g.Count() > 1).Select(g => g.ToList()).ToList();
            // And one in an inner assembly with one outside it, or in another. Two in the same one are that one's to say, and two assemblies in one
            // place are said whole.
            var said = together.SelectMany(g => g.Select(p => (p.Node, First: g[0].Node))).ToDictionary(p => p.Node, p => p.First);
            if (parts.Exists(p => p.Placed.Inner is not null))
            {
                together.AddRange(assembly.Every.GroupBy(l => (l.Part.Kind, AssemblyValue.Where(l.Part.Placed)))
                    .Select(g => g.DistinctBy(l => said.GetValueOrDefault(l.Top, l.Top)).ToList()).Where(g => g.Count > 1).Select(g => g.Select(l => l.Part).ToList()));
            }

            if (together.Count > 0)
            {
                assembly = assembly with
                {
                    Warnings =
                    [
                        .. assembly.Warnings,
                        .. together.Select(g => new Notice(BuiltIn.SamePlace, $"{AssemblyValue.Listed(g.Select(p => p.Name))} are {(g.Count == 2 ? "both" : "all")} " +
                            $"{g[0].ShapeName ?? "the same shape"} in the same place, so they look like one part.")
                        {
                            Try = $"Give {(g.Count == 2 ? "one of them" : "all but one")} another {(g.Exists(p => p.Placed.ByJoints) ? "place" : "Offset or Angle")}, or delete {(g.Count == 2 ? "one" : "them")}.",
                        }),
                    ],
                };
            }

            return assembly.Every.Count > 0 ? assembly : assembly with
            {
                Warnings =
                [
                    .. assembly.Warnings,
                    new Notice(BuiltIn.EmptyAssembly, leftOut.Count == 0 ? "It has no parts yet, so there is nothing to show or export." : "Every part of it is suppressed, or its shape is, so there is nothing to show or export.")
                    {
                        Try = leftOut.Count == 0 ? "Add a part for each shape it is made of." : "Unsuppress a part, or the shape it places.",
                    },
                ],
            };
        }

        // An assembly made is compared part with part, where there are two, or one that says what it is meant to overlap.
        private async Task<Value> Checked(Value made) =>
            made is AssemblyValue assembly && (assembly.Every.Count > 1 || assembly.Parts.Any(p => p.Placed.Meant.Length > 0)) ? await Clashing(assembly).ConfigureAwait(false) : made;

        // The assembly with what is wrong of how its parts meet (Clashes): each two whose boxes share room judged once for the shapes and how
        // one lies to the other, so a bolt and its hole that are placed forty times are judged once, and moving a part judges only it again. Every
        // shape of it, however deep, but two of one assembly in it: they don't move against each other out here, so what that found of them holds.
        private async Task<Value> Clashing(AssemblyValue assembly)
        {
            var leaves = assembly.Every;
            var parts = leaves.Select(l => l.Part).ToList();
            var tops = assembly.Parts.ToDictionary(p => p.Node);
            var bodies = parts.Select(p => new ClashBodies(p.Placed)).ToList();
            var named = leaves.Select(l => new Clashes.Named(l.Part.Name, l.Bare is null, tops[l.Top].Placed.Meant)
            {
                Bare = l.Bare, In = l.Way.Count > 1 ? tops[l.Top].Name : null,
            }).ToList();
            var where = parts.Select(p => AssemblyValue.Where(p.Placed)).ToList();
            var together = new List<(int A, int B)>();
            var asked = new List<(int A, int B, Task<(Value Value, bool FromCache)> Judged)>();
            // One assembly placed twice in one place is said whole (Assembled), and each of its shapes is on its own copy.
            var whole = assembly.Parts.ToDictionary(p => p.Node, p => (p.Kind, AssemblyValue.Where(p.Placed)));
            var toAsk = new List<(int A, int B, CacheKey Key)>();
            for (var a = 0; a < parts.Count; a++)
            {
                for (var b = a + 1; b < parts.Count; b++)
                {
                    var (one, other) = (bodies[a], bodies[b]);
                    if (leaves[a].Top == leaves[b].Top)
                    {
                        continue;
                    }

                    if (parts[a].Kind == parts[b].Kind && where[a] == where[b])
                    {
                        together.Add((a, b)); // already said (Assembled)
                    }
                    else if (whole[leaves[a].Top] != whole[leaves[b].Top] && Clashes.MayMeet(one.Box, other.Box))
                    {
                        toAsk.Add((a, b, new CacheKey("asm.assembly clash", 1, [parts[a].Placed.Shape, parts[b].Placed.Shape, new TextValue(Between(parts[a].Placed, parts[b].Placed))])));
                    }
                }
            }

            await Task.WhenAll(asked.Select(p => p.Judged)).ConfigureAwait(false);
            if (!LooksForOverlaps && (assembly.Parts.Any(p => p.Placed.Inner is { Checking: true }) || toAsk.Exists(k => !evaluator.Has(k.Key))))
            {
                LeftOverlaps = true;
                return assembly with { Checking = true };
            }

            foreach (var (a, b, key) in toAsk)
            {
                var (one, other) = (bodies[a], bodies[b]);
                asked.Add((a, b, evaluator.Compute(key, "Assembly", () => new ClashValue(ClashBodies.Judge(one, other)), Number, token)));
            }

            var (pairs, kerfs) = (new List<Clashes.Pair>(), new List<(Notice Notice, int A, int B)>());
            foreach (var (a, b, judged) in asked)
            {
                var value = (await judged.ConfigureAwait(false)).Value;
                kerfs.AddRange(value.Warnings.Select(w => (w, a, b)));
                var shared = value switch
                {
                    ClashValue clash => clash.Shared,
                    ErrorValue failed => new Clashes.Shared(Clashes.Verdict.Unknown, Why: failed.Message.TrimEnd('.')),
                    _ => throw new InvalidOperationException($"A check for clashes gave {value.Kind}."),
                };
                if (shared.Is != Clashes.Verdict.Clear)
                {
                    pairs.Add(new Clashes.Pair(a, b, shared));
                }
            }

            var meant = Clashes.Meant(named);
            var once = kerfs.GroupBy(k => (k.Notice.Code, k.Notice.Message)).Select(g => (First: g.First(), Pairs: g.Count())).ToList();
            return assembly with
            {
                Overlaps =
                [
                    .. together.Select(p => new PartOverlap(p.A, p.B, new Clashes.Shared(Clashes.Verdict.Overlap), meant.Contains(p)) { Together = true }),
                    .. pairs.Select(p => new PartOverlap(p.A, p.B, p.Shared, meant.Contains((p.A, p.B)))),
                    .. Within(assembly),
                ],
                Warnings =
                [
                    .. assembly.Warnings,
                    .. Clashes.Say(named, pairs, together, [.. assembly.LeftOut]).Select(f => f.Fault is { } fault ? Notice.Unchecked(fault, f.Said) : new Notice(f.Code, f.Said) { Try = f.Try }),
                    // Kerf's own warnings of the comparing, each once, with the first pair it is about.
                    .. once.Select(k => k.First.Notice.After(
                        $"{parts[k.First.A].Name} and {parts[k.First.B].Name}{(k.Pairs == 1 ? "" : k.Pairs == 2 ? ", and 1 more pair" : $", and {k.Pairs - 1} more pairs")}")),
                ],
            };
        }

        // The pairs the assemblies in one found, by their places in the whole: said by them already, and shown here with the rest.
        private static IEnumerable<PartOverlap> Within(AssemblyValue assembly)
        {
            var first = 0;
            foreach (var part in assembly.Parts)
            {
                foreach (var pair in part.Placed.Inner?.Overlaps ?? [])
                {
                    yield return pair with { A = first + pair.A, B = first + pair.B };
                }

                first += part.Placed.Inner?.Every.Count ?? 1;
            }
        }

        // How one part lies to another, to what a millionth of a millimetre tells apart: finer than two parts can be judged by.
        private static string Between(PlacedValue a, PlacedValue b)
        {
            var frame = (a.Place.Inverted() * b.Place).Frame;
            static double R(double x, int places) => Math.Round(x, places) + 0.0;
            return string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{R(frame.Origin.X, 9)} {R(frame.Origin.Y, 9)} {R(frame.Origin.Z, 9)} {R(frame.XDirection.X, 12)} {R(frame.XDirection.Y, 12)} {R(frame.XDirection.Z, 12)} {R(frame.ZDirection.X, 12)} {R(frame.ZDirection.Y, 12)} {R(frame.ZDirection.Z, 12)}");
        }

        // A failure inside a group or a list, said by it as its own. But blocks nested too deeply are one fault, said once
        // where they are too deep: each group round it giving it on as it is, its cause the node where it was met, so it is
        // one sentence however many levels there are, never a sentence for each.
        private static ErrorValue Within(ErrorValue e, string message) => e.Code == TooDeep ? e : e with { Message = message };

        // A loop's condition block: its last node's result, which must be true or false.
        private async Task<Value> Condition(Scope scope)
        {
            var value = await Block(scope).ConfigureAwait(false);
            return value is BooleanValue or ErrorValue
                ? value
                : new ErrorValue("swarf.bad-condition", $"A loop's condition must end in true or false, not {value.Worded}.");
        }

        // A loop's result with what its passes remember as they were made, and nobody has looked at since, said on it once,
        // folded (C14): "2 passes not checked yet". Its own, never travelling.
        private Value LoopNoted(Value value, Node node, Scope scope)
        {
            var under = NotCheckedUnder((scope.Way is null ? "" : scope.Way + "/") + node.Id.Value);
            var passes = under.Select(w => Ways.Segments(w).Select(Ways.AsPass).First(p => p is { } q && q.Loop == node.Id)!.Value.Pass).Distinct().Count();
            return passes == 0 || value is ErrorValue or OffValue ? value : value with
            {
                Warnings =
                [
                    // Said once, for the loop: what its last pass's step notes of itself is folded into it.
                    .. value.Warnings.Where(w => !(w.Note && w.Code == BuiltIn.SelectionNotChecked)),
                    new Notice(BuiltIn.SelectionNotChecked,
                        $"Not checked yet: {(passes == 1 ? "1 pass" : $"{passes} passes")} of this loop remember what {(passes == 1 ? "it" : "they")} selected " +
                        "when made. Look at each (Show pass, in the inspector), then choose Remember every pass.")
                    {
                        Note = true, Instances = under,
                    },
                ],
            };
        }

        private static ErrorValue Failed(ErrorValue e, int pass, string what = "") =>
            e with { Message = $"Pass {pass + 1}{(what.Length > 0 ? $"'s {what}" : "")}: {e.Carrying.Message}" };

        // ----- Functions (C8)

        private async Task<Value> FunctionCall(Node node, Scope scope, int index)
        {
            if (graph.Function(node.Operation) is not { } function)
            {
                return new ErrorValue("swarf.unknown-operation", $"There is no function \"{node.Operation}\".");
            }

            if (scope.Depth >= MaxDepth)
            {
                return new ErrorValue(TooDeep, $"Functions call each other more than {MaxDepth} deep (a function calling itself?).");
            }

            var operation = Functions.AsOperation(function);
            var (values, failure) = await Arguments(operation, node.Arguments, scope, index).ConfigureAwait(false);
            if (failure is not null)
            {
                return failure;
            }

            var inputs = new Dictionary<string, Value>(StringComparer.Ordinal);
            for (var i = 0; i < values.Length; i++)
            {
                inputs[operation.Parameters[i].Name] = values[i];
            }

            // Every call reached, at any depth, by its way: what previews it, and what says which instances there are (only a
            // run knows: C14).
            OnCall?.Invoke(new CallInputs(node.Id, function.Id, inputs) { Way = Ways.Call(scope.Way, node.Id) });

            // A function's body sees its inputs, not the graph's nodes: what it uses comes in through its inputs.
            // Which of its body's nodes run is kept by the path of calls it is worked out through; run again (a loop's next
            // pass), only this run's are kept, as its result is the one given on.
            var path = ModelEnd.Way(scope.Call, node.Id);
            Ran[path] = new();
            // Each call is an instance of its own (C14, 3 December 2026): its body's selectors are checked against what they
            // remember for it, and what changed there travels out of it, named by the call.
            var callName = node.Name ?? Apart.Label(graph, node.Id);
            var way = Ways.Call(scope.Way, node.Id);
            var body = new Scope
            {
                Nodes = function.Body, Inputs = inputs, Reported = false, Call = path, Depth = scope.Depth + 1, Way = way,
                Within = $" in {function.Name}, as {callName} calls it",
            };
            var result = await Block(body).ConfigureAwait(false);
            // What this call's body remembers as the call was made, and nobody has looked at since, said on the call once
            // (C14): the maker looks at the call, and remembers there.
            if (NotCheckedUnder(way) is { Count: > 0 } notChecked && result is not (ErrorValue or OffValue))
            {
                // Said once, for the call: what its body's last step notes of itself is folded into it.
                result = result with
                {
                    Warnings =
                    [
                        .. result.Warnings.Where(w => !(w.Note && w.Code == BuiltIn.SelectionNotChecked)),
                        new Notice(BuiltIn.SelectionNotChecked,
                            $"Not checked yet: {function.Name}'s selectors remember what they selected when {callName} was made. Look at them (preview " +
                            $"{function.Name} with {callName}), then choose Remember this call's selections.")
                        {
                            Note = true, Instances = notChecked,
                        },
                    ],
                };
            }

            // The threads an unnamed step of the body cut are named by the function and the call, which the maker sees.
            if (result is PartValue { Threads.Count: > 0 } marked && marked.Threads.Any(t => t.Node.StartsWith(InBody, StringComparison.Ordinal)))
            {
                var call = node.Name is { } named ? $", called by {named}" : scope.Reported ? $", called by node {index + 1}" : "";
                result = Kept(marked with
                {
                    Threads = [.. marked.Threads.Select(t => t.Node.StartsWith(InBody, StringComparison.Ordinal)
                        ? t with { Node = $"the {t.Node[InBody.Length..]} in {function.Name}{call}" } : t)],
                });
            }

            // A failure in the body is the call's own, as the body's nodes aren't the graph's (the call is the nearest
            // node the maker can see, and the message says "In …"); one that came in through an input keeps the graph's
            // node it started at. A call within its own function (recursion) is said once.
            return result is ErrorValue e
                ? e with
                {
                    Message = e.Within == function.Id ? e.Carrying.Message : $"In {function.Name}: {e.Carrying.Message}",
                    Within = function.Id,
                    Cause = e.Cause is { } c && graph.Contains(c) ? c : node.Id,
                }
                : result;
        }

        // ----- Operations

        // Evaluates an operation with its arguments, for a node or an inline call within the node at `index`. `within` is
        // the way to the call through the node's arguments (SelectorPlace), empty for the node itself.
        private async Task<(Value Value, bool FromCache)> Operation(string id, int version, IReadOnlyDictionary<string, Argument> arguments, Scope scope, int index,
                                                                    string within = "", bool handing = true)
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
                    $"{operation.DisplayName} is at version {version} here, but this Swarf has only version {operation.Version}, and nothing converts between them."), false);
            }

            var (values, failure) = await Arguments(operation, arguments, scope, index, within, handing).ConfigureAwait(false);
            if (failure is not null)
            {
                return (failure, false);
            }

            // A selector node is its selection, named (D4): given as it is, with its own warnings. Not through the cache,
            // where two selections of the same edges are one value whatever they warn.
            if (BuiltIn.IsSelectorNode(operation.Id))
            {
                return (values[0], false);
            }

            // No rule chosen yet (D7 of docs/format-4.md): an operation whose base is the selection's shape gives that
            // shape unchanged and says so, so what follows it has the shape it had, and the solid is there to pick on.
            if (operation.Base(arguments) is { } @base && Chain.IsSelection(@base.Kind) &&
                values[operation.Parameters.ToList().IndexOf(@base)] is SelectionValue { NoRule: true, Of: Part unchanged } none)
            {
                var what = none is EdgesValue ? "edges" : "faces";
                // What its selection carries from above goes on with it, as it would with the rule chosen.
                return (WithTravelling(Recorded(operation, values, new PartValue(unchanged)
                {
                    Warnings = [new Notice(BuiltIn.NothingChosen, $"No {what} chosen yet: {@base.NothingChosen}.") { Try = "Pick them in the view, or choose a rule." }],
                }), values), false);
            }

            // No rule chosen yet for what an operation that carries another shape on works with (an Extrude or a Thicken of
            // faces, joined to its target): the shape it carries on, unchanged, and said, as for a Fillet (D7).
            if (operation.Base(arguments) is { } carried && Chain.IsShape(carried.Kind) && values[operation.Parameters.ToList().IndexOf(carried)] is PartValue kept)
            {
                for (var p = 0; p < values.Length; p++)
                {
                    if (values[p] is SelectionValue { NoRule: true } unchosen && Carried(operation, arguments, p))
                    {
                        var what = unchosen is EdgesValue ? "edges" : "faces";
                        return (WithTravelling(Recorded(operation, values, kept with
                        {
                            Warnings = [new Notice(BuiltIn.NothingChosen, $"No {what} chosen yet: {operation.Parameters[p].NothingChosen}.") { Try = "Pick them in the view, or choose a rule." }],
                        }), values), false);
                    }
                }
            }

            // The operation is given its inputs without their warnings, but for one it passes on as its own (a Text's
            // plane, Parameter.PassesWarnings): its work then reads nothing its cache key doesn't hold, and a warning
            // changed elsewhere (a selection remembered anew) works nothing out again. What its inputs warn is said below.
            var bare = new Value[values.Length];
            for (var p = 0; p < values.Length; p++)
            {
                bare[p] = operation.Parameters[p].PassesWarnings ? values[p] : Bare(values[p]);
            }

            // A selection whose shape may not be made from another's (Place against's Against, apart from its Face): only the
            // graph knows what a shape was made from, which the cached result doesn't hold, so it is refused here, naming both.
            if (Graphs.Apart.Refusal(graph, operation, arguments) is { } cycle)
            {
                return (cycle, false);
            }

            // Which part a frame is taken from, likewise.
            if ((AssemblyShapes.FrameProblem(graph, operation, scope.Nodes[index]) ?? AssemblyShapes.JointProblem(graph, operation, scope.Nodes[index])) is { } unheld)
            {
                return (unheld, false);
            }

            var (value, fromCache) = await evaluator.Compute(operation, bare, new SelectorPlace(scope.Nodes[index].Id, within, scope.Way), Number, token).ConfigureAwait(false);
            value = Recorded(operation, values, value);
            value = MeshNodesNamed(operation, values, value);
            if (value is PlacedValue placedPart)
            {
                // Its shape as its node gives it now, with what is said of it and its name, none of which the kept result knows.
                value = placedPart with { Shape = values[0], From = AssemblyShapes.Of(graph, scope.Nodes[index]).Name };
                if (AssemblyShapes.Later(graph, evaluator._registry, scope.Nodes[index].Id) is { } later)
                {
                    var (called, step) = (((PlacedValue)value).From ?? "its shape", later.Name ?? $"a {evaluator._registry.Find(later.Operation)!.DisplayName}");
                    value = value with
                    {
                        Warnings =
                        [
                            .. value.Warnings,
                            new Notice(BuiltIn.LaterShape, Flow.TakesFrom(later.Operation)
                                ? $"It places {called} as it was before a later step, {step}, which may change it." // an If's branch isn't always taken
                                : $"It places {called} as it was before a later step, {step}, changed it.")
                            {
                                Try = $"Give its Shape {step}, to place {called} as it is now. Or place both, each in a part, if both are meant.",
                            },
                        ],
                    };
                }
            }

            // A frame's part, which the kept result doesn't know: another part of the same shape has the same one.
            if (operation.Id == Flow.JointFrame && AssemblyShapes.FramePart(graph, scope.Nodes[index]) is { } held)
            {
                // It has run: what was picked on it was selected of its shape.
                var there = Position(scope, held.Node) is { } partAt ? await scope.Tasks[partAt].ConfigureAwait(false) as PlacedValue : null;
                var place = there?.Place ?? Kerf.Topology.Placement.Identity;
                // On a part inside: where its assembly has it, a joint there having put it so. By the steps that found its face (Walk).
                var (inside, lost) = there is null ? (Kerf.Topology.Placement.Identity, null) : AssemblyShapes.Within(graph, there, AssemblyShapes.Called(scope.Nodes, Position(scope, held.Node)!.Value), held.Inside);
                value = value is JointFrameValue && lost is not null ? lost : value;
                value = value switch
                {
                    ErrorValue unmade => BuiltIn.InPart(unmade, held.Name),
                    JointFrameValue frame => frame with { Part = held.Node, PartName = held.Name, Place = place, Within = inside },
                    _ => value,
                };
            }

            // A Hole's sketch that comes before its target can't take the target's face as its Plane until it is moved
            // below it: the advice says so first. Only the graph's order knows, which the cached result doesn't hold.
            if (value is ErrorValue { Code: Holes.HolePoint } && arguments.GetValueOrDefault("at") is NodeReference at &&
                arguments.GetValueOrDefault("target") is NodeReference target && Position(scope, at.Node) is { } atPlace && Position(scope, target.Node) is { } targetPlace && atPlace < targetPlace)
            {
                value = Holes.SketchFirst(value);
            }

            value = Threaded(operation, arguments, values, value);
            value = NamesDropped(scope.Nodes[index].Name ?? $"the {operation.DisplayName}", values, value);
            value = Taking(operation, value, scope, index, within);

            // An inline selector's warnings belong to the node it is written in, or nobody would see them (C14). One the
            // operation already passed on as it is (a Text's plane's, as a Sketch's) isn't said twice.
            var inline = new List<Notice>();
            for (var p = 0; p < values.Length; p++)
            {
                if (values[p]?.Warnings.Count > 0 && arguments.TryGetValue(operation.Parameters[p].Name, out var a) && a is Call or Selector)
                {
                    // An axis taken from an edge or a face, written into an input, is that input's: "Axis: …", not "Axis: Edge: …".
                    var written = within.Length > 0 && operation.Parameters[p].Name == BuiltIn.AxisFrom(operation.Id);
                    inline.AddRange(values[p].Warnings.Where(w => w.RaisedAt is null && !value.Warnings.Contains(w)).Select(w => written ? w : w.After(operation.Parameters[p].DisplayName)));
                }
            }

            // A warning raised to travel (a model edge's changed selection, Notice.RaisedAt) goes on with what is made from what
            // carries it, since that may be wrong too: the problems list says it once, where it was raised (C24).
            return (WithTravelling(value, values, inline), fromCache);
        }

        /// <summary>
        /// What a step's selection says that may make what is made from it wrong, and how each step made from it carries it
        /// (C14, C24): a changed selection, and one that can't be checked. Each carried under a code of its own, never as
        /// the carrying step's own fault, and cleared at the step. Nothing a healthy loop or call says is in it.
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, (string CarriedCode, string Why, string Clears)> Travels =
            new Dictionary<string, (string, string, string)>(StringComparer.Ordinal)
            {
                [BuiltIn.SelectionChanged] = (BuiltIn.MadeFromChangedSelection, "whose selection changed",
                    "its selector says what it selects now, unlike when it was made. Remember this selection there, if it's right, and this goes from every step " +
                    "made from it; if it isn't, change {0}'s rule."),
                [BuiltIn.CasesFull] = (BuiltIn.MadeFromUncheckedSelection, "whose selection can't be checked",
                    "its selector keeps no more cases, so what it selects there isn't checked. Fewer passes or calls clear this from every step made from it."),
            };

        // A node's value with what travels from it raised (a changed selection, one that can't be checked), in the words a
        // step made from it says them in, and where it was raised: the node, and the instance without its passes, so one
        // call's passes say it once and two calls say it twice; once raised, without the same carried back to it (a loop's
        // later pass is made from its earlier one's).
        private Value Raised(Value value, Node node, Scope scope)
        {
            var name = (node.Name ?? (scope.Within is null ? Apart.Label(graph, node.Id) : $"a {evaluator._registry.Find(node.Operation)?.DisplayName ?? "step"}")) + scope.Within;
            var raisedIn = scope.Way is { } way ? Ways.WithoutPasses(way) : null;
            var raising = value.Warnings.Count(w => Travels.ContainsKey(w.Code) && w.RaisedAt is null);
            var raised = value.Warnings.Select(w => Travels.TryGetValue(w.Code, out var travels) && w.RaisedAt is null
                ? w with
                {
                    RaisedAt = node.Id,
                    RaisedIn = raisedIn,
                    RaisedInput = Which(w),
                    Way = scope.Way,
                    // Where one step has two raised, each carried says which (by the input it is put after).
                    CarriedAs = $"Made from {name}, {travels.Why}{(raising > 1 && Which(w) is { } which ? $" ({which})" : "")}: check it there, and " +
                                "remember the selection if it's what you meant.",
                    CarriedTry = $"Choose {name}: " + string.Format(System.Globalization.CultureInfo.InvariantCulture, travels.Clears, name),
                    CarriedCode = travels.CarriedCode,
                }
                : w).ToList();
            var own = raised.Where(o => !o.IsCarried && o.RaisedAt == node.Id).Select(Key).ToHashSet();
            return value with { Warnings = [.. raised.Where(w => !(w.IsCarried && own.Contains(Key(w))))] };
        }

        // What is said of an assembly, or of a part of one, that an assembly it goes in says too.
        private static readonly HashSet<string> OfAssemblies = [BuiltIn.SamePlace, BuiltIn.EmptyAssembly, BuiltIn.LaterShape, Clashes.Clash, Clashes.Unchecked, Clashes.Excuse];

        // Those a bill of it doesn't say again: it has words of its own for one shape twice and for nothing to count, and what overlaps is counted all the same.
        private static readonly HashSet<string> NotOfBills = [BuiltIn.SamePlace, BuiltIn.EmptyAssembly, Clashes.Clash, Clashes.Unchecked, Clashes.Excuse];

        // Those raised to travel, each in its own words with the name of what it is of.
        private Value Whose(Value value, Node node, Scope scope)
        {
            var name = (node.Name ?? (scope.Within is null ? Apart.Label(graph, node.Id) : $"a {evaluator._registry.Find(node.Operation)!.DisplayName}")) + scope.Within;
            return value with
            {
                Warnings =
                [
                    .. value.Warnings.Select(w => !OfAssemblies.Contains(w.Code) || w.RaisedAt is not null ? w : w.Carrying is var (said, advice) ? w with
                    {
                        RaisedAt = node.Id, RaisedIn = scope.Way is { } way ? Ways.WithoutPasses(way) : null, Way = scope.Way,
                        CarriedAs = w.Code == BuiltIn.SamePlace ? $"In {name}, {said}" : w.Code is Clashes.Clash or Clashes.Unchecked or Clashes.Excuse ? $"In {name}: {said}"
                            : said.StartsWith("It ", StringComparison.Ordinal) ? $"{name}{said[2..]}" : said.Replace("Every part of it", $"Every part of {name}", StringComparison.Ordinal),
                        CarriedTry = w.Code == BuiltIn.LaterShape ? advice?.Replace("Give its Shape", $"Give {name}'s Shape", StringComparison.Ordinal) : $"In {name}: {advice}",
                    } : w),
                ],
            };
        }

        // The input a warning was put after ("Edges" of "Edges: This selector …"), where it was.
        private static string? Which(Notice w) =>
            w.Own is { } own && w.Message.Length > own.Length + 2 && w.Message.EndsWith(own, StringComparison.Ordinal) ? w.Message[..(w.Message.Length - own.Length - 2)] : null;

        // The same warning raised at the same node, whatever words it is said in here.
        private static bool Same(Notice a, Notice b) => Key(a) == Key(b);

        // What makes a raised warning the one it is (C24): where it was raised, in which instance (without passes: a loop's
        // passes raise one), its own code, and which input it was put after (two at one step stay two); never the rest of
        // its words, which differ pass by pass. Hashed, so a loop of a thousand passes carries it in time in proportion.
        private static (NodeId? At, string? In, string Code, string? Input, string? Own) Key(Notice w) =>
            (w.RaisedAt, w.RaisedIn, w.OwnCode ?? w.Code, w.RaisedInput, w.RaisedIn is null ? w.Own ?? w.Message : null);

        // A node's value with what it is given that travels (Notice.RaisedAt) added, each once, after what it says itself
        // (`said`, its inline selectors' words): a warning raised to travel goes on with what is made from what carries it.
        private static Value WithTravelling(Value value, Value[] values, List<Notice>? said = null)
        {
            var inline = said ?? [];
            foreach (var given in values)
            {
                foreach (var travelling in Travelling(given))
                {
                    if (value is BillValue && NotOfBills.Contains(travelling.Code))
                    {
                        continue;
                    }

                    if (!value.Warnings.Contains(travelling) && !inline.Contains(travelling) && !inline.Any(w => Same(w, travelling) && w.RaisedAt is not null))
                    {
                        inline.Add(travelling);
                    }
                }
            }

            return inline.Count == 0 ? value : value with { Warnings = [.. value.Warnings, .. inline] };
        }

        // The warnings raised to travel (Notice.RaisedAt) a value carries: its own, and its list's items' and group's values'
        // at any depth, as a list or a group keeps what it holds with its own warnings (the review of kerf/offline-14: a Join
        // whose tool was a List of the faulted pattern's Move carried none).
        internal static IEnumerable<Notice> Travelling(Value? value) => value switch
        {
            null => [],
            ListValue l => value.Warnings.Where(w => w.RaisedAt is not null).Select(w => w.Carried()).Concat(l.Items.SelectMany(Travelling)),
            GroupValue g => value.Warnings.Where(w => w.RaisedAt is not null).Select(w => w.Carried()).Concat(g.Named.Values.SelectMany(Travelling)).Concat(Travelling(g.Shape)),
            AssemblyValue a => value.Warnings.Where(w => w.RaisedAt is not null).Select(w => w.Carried()).Concat(a.Parts.SelectMany(p => Travelling(p.Placed))),
            _ => value.Warnings.Where(w => w.RaisedAt is not null).Select(w => w.Carried()),
        };

        // A result without what its operation's rule took (Operation.Takes), which is checked against what its node remembers,
        // as a selection is (Checked, for this instance; Off, below a suppressed step) and told as one, so that it is paid
        // and remembered as one: with the warning that it changed. Nothing is said for a node that holds no memory.
        private Value Taking(Operation operation, Value value, Scope scope, int index, string within)
        {
            if (value.Took is not { } took)
            {
                return value;
            }

            value = value with { Took = null };
            var node = scope.Nodes[index];
            if (within.Length > 0 || node.Taken is not { } taken || operation.Takes.Count == 0)
            {
                return value;
            }

            // Which rule a frame's zero is picked by, which its operation, given what was picked, isn't told.
            if (took.Framed is { How: [var points, var at, var zero] } frame && zero.StartsWith(JointFrames.Picked, StringComparison.Ordinal))
            {
                took = took with { Framed = frame with { How = [points, at, zero + AssemblyShapes.FrameZero(node)] } };
            }

            var place = new SelectorPlace(node.Id, SelectorPlace.Taken, scope.Way);
            var told = Off(Checked(new PlacesValue { Now = took }, taken, scope, place.Written), node.Id);
            OnSelection?.Invoke(new SelectorResult(place, told) { Shown = scope.Shows });
            return told.Warnings.Count == 0 ? value : value with { Warnings = [.. value.Warnings, .. told.Warnings] };
        }

        // A value without its warnings, and so a list's items and a group's values: what an operation is given.
        private static Value Bare(Value value) => value switch
        {
            null => null!,
            ListValue l when l.Warnings.Count > 0 || l.Items.Any(i => i.Warnings.Count > 0 || i is ListValue or GroupValue) =>
                l with { Items = l.Items.Select(Bare).ToSchematiqList(), Warnings = [] },
            GroupValue g when g.Warnings.Count > 0 || g.Shape is not null || g.Named.Values.Any(v => v.Warnings.Count > 0 || v is ListValue or GroupValue) =>
                g with
                {
                    Named = g.Named.ToSchematiqDictionary(p => p.Key, p => Bare(p.Value), StringComparer.Ordinal),
                    Shape = g.Shape is null ? null : Bare(g.Shape),
                    Warnings = [],
                },
            // Its parts' warnings too, as a list's items': a kept result must not hold what was said of one another time.
            AssemblyValue a when a.Warnings.Count > 0 || a.Parts.Any(p => p.Placed.Warnings.Count > 0 || p.Placed.Shape.Warnings.Count > 0 || p.Placed.Inner is not null) =>
                a with { Parts = a.Parts.Select(p => p with { Placed = p.Placed with { Shape = Bare(p.Placed.Shape), Warnings = [] } }).ToSchematiqList(), Warnings = [] },
            { Warnings.Count: > 0 } => value with { Warnings = [] },
            _ => value,
        };

        /// <summary>
        /// A result marked where the record of Kerf's it carries doesn't say what this operation made (D5's made-by step,
        /// F14): where it is the very record of a shape the operation was given, the operation gave that shape back
        /// (unchanged, or moved, as a Move does, whose copy shares its record), so the record says what some earlier
        /// operation made, which a made-by step naming this node would take for its own. Found by what the result is,
        /// never from a list of operations; the operations that know more say it themselves (a cut with a list of tools).
        /// </summary>
        private static Value Recorded(Operation operation, Value[] values, Value value)
        {
            var record = value switch { PartValue p => p.Part.History, SketchValue s => s.Sketch.History, _ => null };
            if (record is null || SwarfSteps.Unrecorded(value) is not null || !values.Any(given => Shapes(given).Any(m => ReferenceEquals(m.History, record))))
            {
                return value;
            }

            var why = $"a {operation.DisplayName} gives back the shape it was given{(operation.Id is "op.move" or "op.rotate" ? ", moved" : "")}, so it made nothing of its own";
            return value switch
            {
                PartValue p => p with { Unrecorded = why },
                SketchValue s => s with { Unrecorded = why },
                _ => value,
            };

            static IEnumerable<ModelShape> Shapes(Value? given) => given switch
            {
                PartValue p => [p.Part],
                SketchValue s => [s.Sketch],
                SelectionValue selection => [selection.Of],
                ListValue list => list.Items.SelectMany(Shapes),
                GroupValue { Shape: { } shape } => Shapes(shape),
                _ => [],
            };
        }

        /// <summary>A step that makes a new sketch without the names on the points of the one it was given notes which it dropped.
        /// It is no warning: most sketches are for no loft, and a name may be given again. The names go on with the sketch
        /// (<see cref="Sketching.PointNames.Carried"/>, as the exported code keeps them), and a loft that joins without them warns.</summary>
        private static Value NamesDropped(string step, Value[] values, Value value)
        {
            if (value is ErrorValue || !values.Any(v => Sketches(v) is not null))
            {
                return value;
            }

            if (value is SketchValue made && Sketching.PointNames.Carried(step, made.Sketch, values.SelectMany(Given)) is var gone && (gone.Count > 0 || made.NamesGone.Count > 0))
            {
                value = made with { NamesGone = gone };
            }

            if (Sketching.PointNames.Lost(Sketches(value), [.. values.Select(Sketches)]) is not { Count: > 0 } lost)
            {
                return value;
            }

            return value with
            {
                Warnings =
                [
                    .. value.Warnings,
                    new Notice(Sketching.PointNames.Dropped, Sketching.PointNames.DroppedWords(lost))
                    {
                        Try = $"If a loft is to join at {(lost.Count == 1 ? "it, name the point" : "them, name the points")} again after this step, with Name a point. If none is, there is nothing to do.",
                        Note = true,
                    },
                ],
            };

            static IEnumerable<(Sketch, IReadOnlyList<(string, IReadOnlyList<string>)>)> Given(Value? given) => given switch
            {
                SketchValue s => [(s.Sketch, s.NamesGone)],
                SelectionValue { Of: Sketch of } s => [(of, s.NamesGone)], // an edge of a sketch, which a Full round makes a new one of
                ListValue l => l.Items.SelectMany(Given),
                GroupValue g => g.Named.Values.Append(g.Shape).SelectMany(Given),
                _ => [],
            };

            static object? Sketches(Value? given) => given switch
            {
                SketchValue s => s.Sketch,
                SelectionValue { Of: Sketch of } => of,
                ListValue l => l.Items.Select(Sketches).OfType<object>().ToArray() is { Length: > 0 } items ? items : null,
                GroupValue g => g.Named.Values.Append(g.Shape).Select(Sketches).OfType<object>().ToArray() is { Length: > 0 } items ? items : null,
                _ => null,
            };
        }

        /// <summary>Every argument's value, in the parameters' order, awaited together and checked; or the error that
        /// stops the operation running.</summary>
        private async Task<(Value[] Values, Value? Failure)> Arguments(Operation operation, IReadOnlyDictionary<string, Argument> arguments, Scope scope, int index,
                                                                       string within = "", bool handing = true)
        {
            foreach (var name in arguments.Keys)
            {
                if (operation.Parameter(name) is null)
                {
                    return ([], new ErrorValue("swarf.unknown-parameter", $"{operation.DisplayName} has no parameter \"{name}\"."));
                }
            }

            // A choice that decides which parameters are used, where it is driven (D15 of docs/format-4.md: a Choice node, a
            // function's input), is worked out first: what is used follows its value, not its literal.
            var chosen = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var deciding in operation.Parameters.SelectMany(p => p.OnlyWhen?.Every ?? []).Where(when => !when.Without).Select(when => when.Choice).Distinct(StringComparer.Ordinal))
            {
                if (arguments.GetValueOrDefault(deciding) is { } driven and not Literal and not Missing && operation.Parameter(deciding) is { } decider)
                {
                    var (task, _) = Resolve(driven, decider, scope, index, SelectorPlace.Within(within, decider.Name));
                    if (Operations.Operation.Deciding(await task.ConfigureAwait(false)) is { } known)
                    {
                        chosen[deciding] = known;
                    }
                }
            }

            var values = new Value[operation.Parameters.Count];
            var pending = new Task<Value>[operation.Parameters.Count];
            var sources = new string[operation.Parameters.Count];
            // An axis that is one of the sketch's own (D10: a Revolve's vertical), worked out once that sketch is known.
            var own = new SketchFrame?[operation.Parameters.Count];
            for (var p = 0; p < operation.Parameters.Count; p++)
            {
                var parameter = operation.Parameters[p];
                if (!operation.Uses(parameter, arguments, chosen))
                {
                    // Not needed for this node's choice (a new solid's target): left out, whatever it says.
                    (pending[p], sources[p]) = (Task.FromResult<Value>(null!), "");
                    continue;
                }

                if (!arguments.TryGetValue(parameter.Name, out var argument))
                {
                    if (!parameter.HasDefault && parameter.Optional)
                    {
                        // Left out, and the operation does without (a flow node's From): no value, as one not used.
                        (pending[p], sources[p]) = (Task.FromResult<Value>(null!), "");
                        continue;
                    }

                    if (parameter.DefaultArgument is not { } fallback)
                    {
                        return ([], new ErrorValue("swarf.missing-argument", $"{operation.DisplayName} needs {parameter.DisplayName}.")
                        {
                            Try = parameter.WhenMissing ?? $"Choose its {parameter.DisplayName} in the inspector.",
                        });
                    }

                    argument = fallback;
                }

                // What it used was deleted (D2): the node's own error, whatever the parameter would accept or fall back to.
                if (argument is Missing gone)
                {
                    return ([], MissingInput(parameter, gone));
                }

                // One of the sketch's own axes, where this parameter takes them: of the sketch the node is given, which is
                // worked out beside it, so it is resolved below, once that is known.
                if (argument is SketchFrame { IsAxis: true } frame && parameter.SketchAxesOf is not null)
                {
                    own[p] = frame;
                    (pending[p], sources[p]) = (Task.FromResult<Value>(null!), "");
                    continue;
                }

                (pending[p], sources[p]) = Resolve(argument, parameter, scope, index, SelectorPlace.Within(within, parameter.Name));
            }

            for (var p = 0; p < pending.Length; p++)
            {
                values[p] = await pending[p].ConfigureAwait(false);
            }

            // An input that is off (D2, "Suppress"): handed what a delete would hand it; or, where a delete would leave it
            // with nothing (and always in an expression, which is used whole), the node is off with it. Before anything
            // else is said of its inputs: it doesn't run, so nothing it would have failed on is an error.
            for (var p = 0; p < values.Length; p++)
            {
                if (values[p] is null)
                {
                    continue;
                }

                values[p] = handing ? Handed(values[p], operation.Parameters[p]) : values[p];
                if (values[p] is OffValue off)
                {
                    return ([], new OffValue(off.Root, null));
                }
            }

            for (var p = 0; p < own.Length; p++)
            {
                if (own[p] is { } frame)
                {
                    (values[p], sources[p]) = SketchAxis(operation, operation.Parameters[p], frame, values, sources);
                }
            }

            for (var p = 0; p < values.Length; p++)
            {
                if (values[p] is null)
                {
                    continue; // not used
                }

                if (values[p] is ErrorValue error && !operation.Parameters[p].AcceptsErrors)
                {
                    // A failed input: an inline call's own error says what failed; another node's says not run (C10),
                    // naming the failure's root as its cause (D17).
                    // An axis written in from an edge or a face is refused by its own Points, or its edge: here that is this input.
                    return ([], sources[p] != "" ? ErrorValue.NotRun(sources[p], error)
                        : error.Input is not null && error.Code is KeptWays.BadAxis or "swarf.not-an-axis" ? error with { Input = operation.Parameters[p].Name } : error);
                }

                // A group goes where a shape goes as its shape (Flow.ShapeOf); one with none says so.
                if (values[p] is GroupValue group && operation.Parameters[p].Kind is not (ValueKind.Group or ValueKind.Any) &&
                    !operation.Parameters[p].AlsoAccepts.Contains(ValueKind.Group))
                {
                    if (group.Shape is null)
                    {
                        return ([], new ErrorValue("swarf.wrong-argument", $"{operation.Parameters[p].DisplayName} takes {sources[p] switch { "" => "a group", var s => s }}, a group with nothing in it that makes a shape."));
                    }

                    values[p] = group.Shape;
                }

                // A surface is taken only where the input says so, on its own or in a list: refused here, for every operation
                // there is and will be, never read as a solid of no volume or passed over.
                if (operation.Parameters[p].RefusesSurface(values[p], sources[p]) is { } surface)
                {
                    return ([], surface);
                }

                // An assembly likewise, and one of its placed parts.
                if (operation.Parameters[p].RefusesAssembly(values[p], sources[p]) is { } assembly)
                {
                    return ([], assembly);
                }

                // A selector with no rule yet (D7): where the operation carries the selection's shape on, the node gives
                // that shape unchanged (Operation, above); anywhere else nothing was chosen for an input that needs
                // something, which is the missing input it would be with no selector at all.
                if (values[p] is SelectionValue { NoRule: true } unchosen && operation.Base(arguments)?.Name != operation.Parameters[p].Name &&
                    !Carried(operation, arguments, p))
                {
                    var what = unchosen is EdgesValue ? "edges" : "faces";
                    return ([], new ErrorValue("swarf.missing-argument", $"{operation.DisplayName} needs {operation.Parameters[p].DisplayName}: no {what} are chosen yet.")
                    {
                        Try = "Pick them in the view, or choose a rule for the selector.",
                    });
                }

                // A mesh goes where a solid goes, where the input takes one so, as the solid it bounds (C28, the owner's ruling
                // of 4 December 2026), each mesh in a list too: made in the node's own work (Compute), under its cancellation
                // and its protection, and cached by the mesh. Here it is only told the node it came from, to name it.
                if (operation.Parameters[p].MeshAsSolid)
                {
                    values[p] = Tagged(values[p], sources[p]);
                }

                // A face goes where a plane goes as its frame, an edge or a round face where an axis goes as its axis (D10
                // of docs/format-4.md); what can't stand for one is an error saying what was given.
                if (Planes.Convert(values[p], operation.Parameters[p]) is var converted && !ReferenceEquals(converted, values[p]))
                {
                    if (converted is ErrorValue notConverted)
                    {
                        return ([], notConverted);
                    }

                    values[p] = converted;
                }

                if (operation.Parameters[p].Check(values[p]) is { } problem)
                {
                    return ([], new ErrorValue("swarf.wrong-argument", problem) { Try = operation.Parameters[p].Instead?.Invoke(values[p].Kind) });
                }

                // A choice that names a row of the document's table (a Hole's Size, D18): the row, as the document holds
                // it, goes with it; one the document hasn't got is this node's error, naming it.
                if (operation.Parameters[p] is { Table: { } table } rowed && values[p] is ChoiceValue named && rowed.Option(named.Choice) is null)
                {
                    if (graph.Row(table, named.Choice) is not { } row)
                    {
                        return ([], MissingRow(rowed, table, named.Choice));
                    }

                    values[p] = named with { Row = row, RowDoubts = table.Doubts(row, graph.Tables) };
                }
            }

            return (values, null);
        }

        // One of a sketch's own axes (D10 of docs/format-4.md; a Revolve's Axis by default, its sketch's vertical): from the
        // plane of the sketch the node is given, as it is now, so the axis follows the sketch onto another plane. A sketch
        // with no one plane of its own (sketches on different planes combined) has no vertical, and that is said, never
        // another axis taken.
        private static (Value Value, string Source) SketchAxis(Operation operation, Parameter parameter, SketchFrame frame, Value[] values, string[] sources)
        {
            var at = operation.Parameters.ToList().FindIndex(q => q.Name == parameter.SketchAxesOf);
            var given = values[at];
            if (given is ErrorValue)
            {
                return (given, sources[at]); // the sketch's own failure, said where the sketch is
            }

            var sketch = given is GroupValue { Shape: { } shape } ? shape : given;
            if (sketch is SketchValue { Frame: { } plane })
            {
                return (new AxisValue(Planes.OwnAxis(plane, frame.Part)) { Said = frame.Words }, "");
            }

            var input = operation.Parameters[at].DisplayName;
            var from = sources[at] is { Length: > 0 } named ? named : $"the {input}";
            return sketch is SketchValue planeless
                ? (BuiltIn.NoPlaneOfItsOwn(parameter.DisplayName, frame.Words, from, planeless), "")
                : (new ErrorValue("swarf.wrong-argument", $"The {parameter.DisplayName} is {frame.Words}, and {from} isn't a sketch."), "");
        }

        // A size the document's table hasn't a row for (D18): said, with where to find one. Never Swarf's own row read in
        // its place, which would make the file mean something else on a machine whose table differs.
        // The threads of each solid a result holds, by the solid itself, so a selection of its edges or faces (which carries
        // the solid, not its value) hands them on too: one rule for every operation, whatever it takes a solid by.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Part, IReadOnlyList<ThreadMark>> ThreadsOf = new();

        // A result kept with its threads, for selections of it to find.
        internal static PartValue Kept(PartValue part)
        {
            if (part.Threads.Count > 0)
            {
                ThreadsOf.AddOrUpdate(part.Part, part.Threads);
            }

            return part;
        }

        // The threads a result holds (PartValue.Threads), each with its place: what the operation cut itself (a threaded
        // Hole's, a Thread's), and its inputs' carried on by this one rule. A rigid step (Operation.Rigid: a Move, a Rotate,
        // a Place against, a Mirror or a Scale as a new solid) carries each by its own transform, which a mirror's turns the
        // hand of and a scale's scales; a pattern carries each to every copy's place (PartValue.Copies); a Mirror joined to
        // its target carries its shape's mirrored by the same transform. Two of one size and hand at one place are one
        // thread. After any step that isn't rigid, each carried thread is kept only where it is still on the solid
        // (ThreadsOnSolid). A Mirror says when it turns a thread that is there; a Scale other than 1, when it scales one.
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Part, Judged> JudgedOf = new();

        // What was judged on a solid, by the marks it was handed: a cached result is judged once.
        private sealed record Judged(string Handed, IReadOnlyList<ThreadMark> Kept);

        private static Value Threaded(Operation operation, IReadOnlyDictionary<string, Argument> arguments, Value[] values, Value value)
        {
            // A fillet or a chamfer Kerf couldn't make on a threaded hole's mouth (round 5 of the review: past a sixteenth of a
            // pitch, Kerf's "too large for the circular edge"): said in Swarf's words, pointing to the Hole's lead-in.
            if (value is ErrorValue failed && operation.Id is "op.fillet" or "op.chamfer" && Mouth(values) is { } mouth)
            {
                var deep = InWords.Figure(mouth.Place.Pitch / 16, NumberValue.Format(mouth.Place.Pitch / 16), 4, up: false);
                return failed with
                {
                    Code = BuiltIn.ThreadMouth,
                    Message = $"An edge chosen is the mouth of the {mouth.Size} thread of {mouth.Node}: with no lead-in, the hole opens a hair over the thread's " +
                              $"major diameter for a sixteenth of its pitch, {deep} mm, so a {operation.DisplayName.ToLowerInvariant()} larger than that can't be cut there.",
                    Try = $"Give the Hole its Lead-in chamfer, a 90° cone a quarter pitch wider than the thread, made with it; or make the {operation.DisplayName} " +
                          $"no more than {deep} mm.",
                    Detail = InWords.NotKerfs(failed.Carrying.Message),
                };
            }

            if (value is not PartValue made)
            {
                return value;
            }

            // What the result is made from, by the rule delete and suppress hand on by: its base (a feature's target while it
            // joins, cuts or intersects; a mirror's or a pattern's shape; a fillet's, a chamfer's, a shell's or a draft's
            // selection, whose solid it reshapes); a Join, a Cut or an Intersect, every input; a Mirror, its shape and its
            // target. A new solid an operation makes of its own (a Thicken's or an Extrude's, not joined) takes none.
            var basis = operation.Base(arguments)?.Name;
            var all = operation.Id is "op.join" or "op.cut" or "op.intersect";
            var inputs = new Inputs(Enumerable.Range(0, values.Length).Where(p => values[p] is not null)
                .ToDictionary(p => operation.Parameters[p].Name, p => values[p]!, StringComparer.Ordinal));
            var rigid = operation.Rigid is var (shapeName, transformOf) ? (Shape: shapeName, Transform: Safely(() => transformOf(inputs))) : (Shape: (string?)null, Transform: null);
            // What the operation cut of its own: the result's threads less those it was handed (an operation that gives back
            // its input, a Scale by 1, a Move by nothing, a function returning its argument, already holds them, once).
            var own = new List<ThreadMark>(made.Threads);
            var handed = new List<ThreadMark>();
            var moved = new List<ThreadMark>();
            var scaling = rigid.Transform is { } scale && Math.Abs(scale.Factor - 1) > 1e-12 ? scale.Factor : (double?)null;
            for (var p = 0; p < values.Length; p++)
            {
                var name = operation.Parameters[p].Name;
                if (!all && name != basis && name != rigid.Shape && !(operation.Id == "op.mirror" && name is "shape" or "target"))
                {
                    continue;
                }

                var marks = Marks(values[p]).ToList();
                foreach (var mark in marks)
                {
                    own.RemoveAll(m => m == mark);
                }

                handed.AddRange(marks);
                if (marks.Count == 0)
                {
                    continue;
                }

                if (name == rigid.Shape && rigid.Transform is { } t)
                {
                    // The result is the shape moved, mirrored or scaled whole: each thread goes where it went.
                    moved.AddRange(marks.Select(m => Scaled(m.Moved(t), scaling)));
                }
                else if (operation.Id == "op.mirror" && name == "shape" && Reflection(operation, inputs) is { } mirror)
                {
                    // Joined to its target, a mirror's copy is the shape reflected by the same transform.
                    moved.AddRange(marks.Select(m => m.Moved(mirror)));
                }
                else if (name == "shape" && made.Copies.Count > 0)
                {
                    // A pattern: the shape where it is, and a copy at each place.
                    moved.AddRange(marks);
                    moved.AddRange(made.Copies.SelectMany(c => marks.Select(m => m.Moved(c))));
                }
                else
                {
                    moved.AddRange(marks);
                }
            }

            if (handed.Count == 0 && made.Copies.Count == 0)
            {
                return Kept(made);
            }

            // One thread at one place, however it came: a part joined with itself, a list of a part and its own copy.
            var carried = new List<ThreadMark>();
            foreach (var mark in moved)
            {
                if (!carried.Any(c => c.IsSame(mark)) && !own.Any(c => c.IsSame(mark)))
                {
                    carried.Add(mark);
                }
            }

            // A step that isn't rigid may have taken a thread away: what is left is judged from the solid, once for a result.
            if (rigid.Transform is null && carried.Count > 0)
            {
                var key = string.Join("|", carried.Select(c => c.ToString()));
                carried = JudgedOf.TryGetValue(made.Part, out var judged) && judged.Handed == key
                    ? [.. judged.Kept]
                    : ThreadsOnSolid.Kept(made.Part, carried);
                JudgedOf.AddOrUpdate(made.Part, new Judged(key, carried));
            }

            var threads = (IReadOnlyList<ThreadMark>)[.. own, .. carried];
            if (threads.Count == made.Threads.Count && threads.SequenceEqual(made.Threads))
            {
                return Kept(made);
            }

            var result = made with { Threads = threads };
            // A mirror turns the hand of each thread of its shape that is on the result; a scale names each it scaled.
            var turned = operation.Id == "op.mirror" ? carried.Where(c => !Marks(values[Index("target")]).Any(m => m.IsSame(c))).ToList() : [];
            if (operation.Id == "op.mirror" && turned.Count > 0)
            {
                result = result with { Warnings = [.. result.Warnings, BuiltIn.MirroredThreads(operation.DisplayName, turned)] };
            }

            if (scaling is { } factor && carried.Count > 0)
            {
                var named = carried.GroupBy(t => (t.Node, t.Size)).Select(g => $"{(g.Count() == 1 ? "the" : $"{g.Count()}")} thread{(g.Count() == 1 ? "" : "s")} of {g.Key.Node}, now {g.Key.Size}").ToList();
                result = result with
                {
                    Warnings = [.. result.Warnings, new Notice(BuiltIn.ScaleThread, $"Scaling makes {string.Join("; ", named)}: its diameter and its pitch both change, so it fits no standard screw or nut.")
                    {
                        Try = "Scale the part before its threads are cut, then cut them at the size meant; or, if a thread of this size is meant, keep it.",
                    }],
                };
            }

            return Kept(result);

            int Index(string name) => Array.FindIndex(operation.Parameters.ToArray(), q => q.Name == name);

            static ThreadMark Scaled(ThreadMark m, double? factor) =>
                factor is { } f ? m with { Size = $"{m.Size} scaled by {NumberValue.Format(f)}" } : m;

            static RigidTransform? Safely(Func<RigidTransform?> transform)
            {
                try
                {
                    return transform();
                }
                catch (Exception e) when (KerfFaults.Catches(e, asWas: e is KeyNotFoundException or InvalidCastException or ArgumentException, out var threw))
                {
                    // An input it can't be read from, or one Kerf refuses as a transform (a plane of no normal), carries no
                    // threads; a bug in Kerf is said as Kerf's (C10).
                    KerfFaults.Caught(e, threw, "the transform that carries the threads of its shape");
                    return null;
                }
            }

            // A Mirror's reflection whatever its Result: its own declared transform, asked as for a new solid.
            static RigidTransform? Reflection(Operation mirror, Inputs given) =>
                mirror.Rigid is var (_, of)
                    ? Safely(() => of(new Inputs(given.All.Where(kv => kv.Key != "result").Append(new("result", new ChoiceValue("new")))
                        .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal))))
                    : null;

            // A chosen edge that is a threaded hole's mouth: a circle a hair over the thread's major radius, on its axis.
            static ThreadMark? Mouth(Value[] given)
            {
                foreach (var chosen in given.OfType<EdgesValue>())
                {
                    if (chosen.Of is not Part of || !ThreadsOf.TryGetValue(of, out var held))
                    {
                        continue;
                    }

                    foreach (var edge in chosen.Edges.Where(e => e.GeometryKind == Kerf.Modeling.GeometryKind.Circle))
                    {
                        if (edge.Radius is not { } r || edge.ArcCenter is not { } c)
                        {
                            continue;
                        }

                        foreach (var mark in held.Where(m => m.Place.Inside && Math.Abs(r - (m.Place.Major + Operations.Threads.Hair)) < 1e-4))
                        {
                            var (o, z) = (mark.Place.Origin, mark.Place.Axis);
                            var d = (c.X - o.X, c.Y - o.Y, c.Z - o.Z);
                            var along = d.Item1 * z.X + d.Item2 * z.Y + d.Item3 * z.Z;
                            var off = Math.Sqrt(Math.Pow(d.Item1 - along * z.X, 2) + Math.Pow(d.Item2 - along * z.Y, 2) + Math.Pow(d.Item3 - along * z.Z, 2));
                            if (off < 1e-4)
                            {
                                return mark;
                            }
                        }
                    }
                }

                return null;
            }

            static IEnumerable<ThreadMark> Marks(Value? given) => given switch
            {
                PartValue p => p.Threads,
                ListValue list => list.Items.SelectMany(Marks),
                // A selection of a solid's edges or faces (a Fillet's, a Chamfer's, a Shell's openings, a Draft's faces): the
                // solid's threads, as the operation reshapes that solid.
                SelectionValue { Of: Part of } => ThreadsOf.TryGetValue(of, out var held) ? held : [],
                GroupValue { Shape: { } shape } => Marks(shape),
                _ => [],
            };
        }

        private ErrorValue MissingRow(Parameter parameter, TableKind table, string key) =>
            new(BuiltIn.NoRow, graph.Table(table) is null
                ? $"{parameter.DisplayName} is {key}, and this document has no {table.Name}."
                : $"{parameter.DisplayName} is {key}, which isn't a row of this document's {table.Name}.")
            {
                // What works: choosing the same size again changes nothing and copies nothing, so it isn't offered.
                Try = TableLibrary.Swarf.Row(table, key) is not null
                    ? $"Add {key} from Swarf's table: the button under the error in the inspector does it (an assistant: the table tool, given the size " +
                      $"{key} alone). Or choose a size the document has."
                    : $"Add a row for {key} to the document's {table.Name} (an assistant: the table tool, given the size {key}, every figure and where " +
                      "they come from), or choose a size the document has.",
            };

        // An argument's value, and how to name it if it failed ("" for an inline call, whose own error is shown). `path`
        // is the way to the argument through the node's arguments, by which a selector written there is known.
        private (Task<Value> Value, string Source) Resolve(Argument argument, Parameter parameter, Scope scope, int index, string path)
        {
            switch (argument)
            {
                case Literal literal:
                    return (Task.FromResult(literal.Value), parameter.DisplayName);
                case NodeReference reference:
                    return Reference(reference.Node, parameter, scope, index);
                case LoopVariable variable:
                    for (var s = scope; s is not null; s = s.Parent)
                    {
                        if (s.Loop == variable.Loop)
                        {
                            return (Task.FromResult<Value>(new NumberValue(s.Pass, Dimension.None)), parameter.DisplayName);
                        }
                    }

                    return (Fail("swarf.not-in-loop", $"{parameter.DisplayName} takes a loop's variable, but this node isn't in that loop."), "");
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

                    return (Fail("swarf.not-in-function", $"{parameter.DisplayName} takes a function's input, but this node isn't in a function."), "");
                case Call call:
                    return (Inline(call, scope, index, path), "");
                case Selector selector:
                    return (Select(selector, scope, index, path), "");
                case Missing gone:
                    return (Task.FromResult<Value>(MissingInput(parameter, gone)), "");
                case SketchFrame { IsAxis: true } axis:
                    // A sketch's own axis where no sketch is taken to have one of (the check refuses it in a file; this is
                    // for a graph made some other way): said, never resolved to some other axis (D10).
                    return (Fail("swarf.sketch-axis", $"{parameter.DisplayName} is {axis.Words}, and only an axis of an operation that takes a sketch " +
                                                      "(a Revolve's) can be one of a sketch's own.", $"Choose another {parameter.DisplayName} in the inspector."), "");
                case SketchFrame:
                    // A sketch's origin is held to by its constraints in the solve, never worked out as a value (D11).
                    return (Fail("swarf.sketch-origin", $"{parameter.DisplayName} takes a value, and the sketch's origin is a point its constraints hold things to, not a value."), "");
                case PathReference reached:
                {
                    // The walk says why a step fails; a failed root says it didn't run, as any failed input does.
                    var (root, source) = Resolve(reached.Root, parameter, scope, index, path);
                    return (Walk(root, source, reached, Rooted(reached, scope)), "");
                }

                case ArgumentList list when parameter.Item is not null:
                    return (Listed(list, parameter, scope, index, path), "");
                default:
                    throw new UnreachableException($"An argument of an unknown kind: {argument.GetType().Name}.");
            }
        }

        // A list written in item by item (a polyline's points): each worked out as an argument of its own kind is, its
        // failure said of that item. What isn't of that kind is the operation's to refuse, by the rule that judges a list made
        // elsewhere too, which the exported code runs. An item that is off leaves nothing in its place, as deleting it would,
        // and a curve with a point left out unsaid would be another curve: so the node is off with it (D2, "Suppress").
        private async Task<Value> Listed(ArgumentList list, Parameter parameter, Scope scope, int index, string path)
        {
            var pending = list.Items.Select((item, k) => Resolve(item, parameter.ItemAt(k), scope, index, $"{path}/{k}")).ToList();
            var items = new List<Value>();
            for (var k = 0; k < pending.Count; k++)
            {
                var value = Handed(await pending[k].Value.ConfigureAwait(false), parameter.Item);
                switch (value)
                {
                    case OffValue:
                        return value;
                    case ErrorValue error:
                        return pending[k].Source == "" ? error : ErrorValue.NotRun(pending[k].Source, error);
                }

                items.Add(value);
            }

            return new ListValue([.. items]);
        }

        /// <summary>
        /// A reference to a node, visible as C7 says: a node above in the same block, or above the block's owner in an
        /// enclosing block. A node below isn't visible (which also keeps references free of cycles), nor is a node inside
        /// another node's block.
        /// </summary>
        private (Task<Value>, string) Reference(NodeId id, Parameter parameter, Scope scope, int index)
        {
            var position = index;
            for (var s = scope; s is not null; position = s.ParentIndex, s = s.Parent)
            {
                // From inside a block, its own owner (a loop, an if, a switch) means what the block works on: a loop's
                // running result, or the owner's From (D3); in C# that is the loop's running variable. A group, a list
                // and a sketch give their nodes nothing to work on, so a reference to one from inside it means nothing.
                if (s.Parent is { } parent && parent.Nodes[s.ParentIndex].Id == id)
                {
                    var owner = Describe(parent.Nodes[s.ParentIndex], s.ParentIndex);
                    if (!Flow.TakesFrom(parent.Nodes[s.ParentIndex].Operation))
                    {
                        if (scope.Nodes[index].Operation == Flow.Part)
                        {
                            return (Fail(BuiltIn.InItself, $"It is inside {owner}, so it can't place {owner}: an assembly would be a part of itself, without end.",
                                         "Choose a shape, or an assembly, made above this one."), "");
                        }

                        return (Fail("swarf.own-block", $"{parameter.DisplayName} refers to {owner}, which this node is inside: it has no result until its nodes " +
                                                        "have run, and gives them nothing to work on.", $"Choose a node before {owner} for {parameter.DisplayName}."), "");
                    }

                    return s.Seed is { } seed
                        ? (seed, s.Loop is null ? $"what {owner} works on" : $"{owner}'s running result")
                        : (Fail("swarf.no-from", $"{parameter.DisplayName} refers to what {owner} works on, and it has no From.",
                                $"Give {owner} a From, or choose another node for {parameter.DisplayName}."), "");
                }

                for (var i = 0; i < s.Nodes.Count; i++)
                {
                    if (s.Nodes[i].Id != id)
                    {
                        continue;
                    }

                    return i < position
                        ? (s.Tasks[i], Describe(s.Nodes[i], i))
                        : (Fail("swarf.node-below", $"{parameter.DisplayName} refers to {Describe(s.Nodes[i], i)}, which isn't above this node."), "");
                }
            }

            // A reference to a node that isn't in the graph can't be opened or saved (C13), and no edit leaves one (D2);
            // a graph built in code may still hold one, and it is still an error, never a guess.
            return graph.Find(id) is not null
                ? (Fail("swarf.not-visible", $"{parameter.DisplayName} refers to a node inside another node's block or a function, which can't be seen from here."), "")
                : (Fail("swarf.missing-node", $"{parameter.DisplayName} refers to a node that isn't in the graph.",
                                 $"Choose another node for {parameter.DisplayName}."), "");
        }

        // What the node a path starts at is called, where it is in sight.
        private static string Rooted(PathReference path, Scope scope) =>
            path.Root is NodeReference { Node: var id } && scope.Nodes.ToList().FindIndex(n => n.Id == id) is >= 0 and var at ? AssemblyShapes.Called(scope.Nodes, at) : "It";

        /// <summary>Steps into a group or list (C8): a missing name or an index past the end is an error saying
        /// what there is.</summary>
        private async Task<Value> Walk(Task<Value> root, string source, PathReference path, string rooted)
        {
            var value = await root.ConfigureAwait(false);
            if (value is ErrorValue failed)
            {
                return source == "" ? failed : ErrorValue.NotRun(source, failed);
            }

            var at = "";
            foreach (var step in path.Steps)
            {
                if (value is ErrorValue)
                {
                    return value;
                }

                // A path into a node that is off is lost, as a delete loses it (HandingOn): what it hands on is its base's
                // shape, which hasn't the off node's own parts. Through a group to a node whole, the steps reach that
                // node's own value, which is handed on where it is taken.
                if (value is OffValue off)
                {
                    return new OffValue(off.Root, null);
                }

                // A part that places an assembly is stepped into as the assembly is (C36).
                if (value is PlacedValue { Inner: { } inner })
                {
                    value = inner;
                }

                switch (step, value)
                {
                    case (NameStep p, GroupValue o):
                        if (!o.Named.TryGetValue(p.Name, out var next))
                        {
                            var has = o.Named.Count == 0 ? "none" : string.Join(", ", o.Named.Keys.Order(StringComparer.Ordinal));
                            // A node inside renamed since (a path names it by its name): either way back works.
                            return new ErrorValue("swarf.no-property", $"There is nothing named \"{p.Name}\"{(at.Length > 0 ? $" in {at}" : "")}; it has {has}.")
                            {
                                Try = o.Named.Count == 0
                                    ? $"Give the input a shape that has a node named \"{p.Name}\", or choose another."
                                    : $"If one of them was \"{p.Name}\" and was renamed, rename it back to \"{p.Name}\"; or choose the input again, by the name it has now.",
                            };
                        }

                        value = next;
                        break;
                    case (NameStep p, AssemblyValue a):
                        value = AssemblyShapes.Step(graph, a, p.Name);
                        break;
                    // A part placed one shape where the way goes on into it: that was an assembly when the way was written.
                    case (NameStep p, PlacedValue):
                        value = AssemblyShapes.NoLonger(rooted + at, p.Name);
                        break;
                    case (NameStep p, SketchValue k) when k.Parts.TryGetValue(p.Name, out var part):
                        value = part;
                        break;
                    case (IndexStep i, ListValue l):
                        if (i.Position < 0 || i.Position >= l.Items.Count)
                        {
                            return new ErrorValue("swarf.no-item", $"There is no item {i.Position}{(at.Length > 0 ? $" in {at}" : "")}: the list has {l.Items.Count}, numbered from 0.");
                        }

                        value = l.Items[i.Position];
                        break;
                    default:
                        return new ErrorValue("swarf.bad-path", $"Can't take {step} of {value.Worded}{(at.Length > 0 ? $" ({at})" : "")}: only groups have named nodes and lists items.");
                }

                at += step;
            }

            return value;
        }

        private async Task<Value> Inline(Call call, Scope scope, int index, string path) =>
            (await Operation(call.Operation, call.Version, call.Arguments, scope, index, path, HandingOn.HandsInto(call)).ConfigureAwait(false)).Value;

        /// <summary>
        /// What a selector gives (C14; D4 of docs/format-4.md): the edges or faces its rule selects of its shape, as a
        /// selection that knows that shape, checked against what it selected when made. Its shape is an input like any
        /// other: one that failed means the selector didn't run; one that was deleted is said. With no rule yet it
        /// selects nothing and says so (D7). The selection is cached by its shape and its rule, so remembering it anew,
        /// which changes neither, works nothing out again.
        /// </summary>
        private async Task<Value> Select(Selector selector, Scope scope, int index, string path)
        {
            var value = await WorkedOut(selector, scope, index, path).ConfigureAwait(false);
            // Said where it is written, for every instance reached (C14: each pass and each call has its own), and whether it
            // is what the maker sees there: what the selector is owed, what Remember stores and what the app shows all come
            // from this, and nowhere else.
            OnSelection?.Invoke(new SelectorResult(new SelectorPlace(scope.Nodes[index].Id, path, scope.Way), value) { Shown = scope.Shows });

            return value;
        }

        private async Task<Value> WorkedOut(Selector selector, Scope scope, int index, string path, bool unused = false)
        {
            var (pending, source) = Resolve(selector.Of, SelectorShape, scope, index, path);
            // Its shape off: handed what a delete would hand it, or off itself, and so is its node.
            var shape = Handed(await pending.ConfigureAwait(false), SelectorShape);
            // A warning raised to travel that the shape carries goes on with what is selected of it, and so with the node the
            // selector is written in: a Fillet's or a Chamfer's shape reaches it only through its selection, and was lost there
            // (a grave warning or a model edge's, above a fillet, said nothing below it).
            var carried = Travelling(shape).Distinct().ToList();
            if (shape is OffValue lost)
            {
                return new OffValue(lost.Root, null);
            }

            if (shape is ErrorValue failed)
            {
                return source == "" ? failed : ErrorValue.NotRun(source, failed);
            }

            var what = selector.Selects == Selects.Edges ? "edges" : "faces";
            if (shape is GroupValue group)
            {
                // A group stands for its shape here as anywhere a shape goes (Flow.ShapeOf).
                if (group.Shape is null)
                {
                    return new ErrorValue("swarf.wrong-argument", $"The {what} are selected of a group with nothing in it that makes a shape.");
                }

                shape = group.Shape;
            }

            // Of a part, where they are to be (a Joint frame's): of the shape it places, as that is drawn.
            var taking = evaluator._registry.Find(scope.Nodes[index].Operation);
            var ofPart = taking?.Parameter(path.Split('/')[0]) is { OfPart: true };
            if (ofPart && shape is (AssemblyValue or PlacedValue) && AssemblyShapes.FrameProblem(graph, taking!, scope.Nodes[index]) is { } unheld)
            {
                return unheld; // of an assembly, or of a part that isn't beside it: the frame's own words, not a selector's
            }

            ofPart &= shape is PlacedValue;
            if (ofPart)
            {
                shape = ((PlacedValue)shape).Shape;
            }

            ModelShape? model = shape switch { PartValue p => p.Part, SketchValue s => s.Sketch, _ => null };
            if (ofPart && shape is AssemblyValue)
            {
                var whole = AssemblyShapes.FramePart(graph, scope.Nodes[index], path.Split('/')[0])!.Name;
                return new ErrorValue(BuiltIn.FrameOfNoPart, $"{whole} is an assembly, and a face or an edge is of one of its parts.") { Try = $"Pick it on the part of {whole} it is to be on." };
            }

            if (shape is AssemblyValue or PlacedValue)
            {
                return new ErrorValue(shape is AssemblyValue ? Parameter.AssemblyNotTaken : Parameter.PlacedNotTaken,
                    $"The {what} are selected of a solid or a sketch, not of {(shape is AssemblyValue ? "an assembly" : "a part of an assembly")}.")
                {
                    Try = "Select them of the shape the part places, and every part of that shape has them.",
                };
            }

            if (shape is SurfaceValue)
            {
                return new ErrorValue(Parameter.SurfaceNotTaken, $"The {what} are selected of a solid or a sketch, not a surface: a surface has no thickness and encloses nothing.") { Try = Parameter.InsteadOfSurface };
            }

            if (model is null)
            {
                return new ErrorValue("swarf.wrong-argument", $"The {what} are selected of a solid or a sketch, not {Parameter.Describe(shape.Kind)}.")
                {
                    Try = "Choose a solid or a sketch for the selector's shape.",
                };
            }

            if (selector.Steps is not { } steps)
            {
                return Carrying(BuiltIn.Unchosen(model, selector.Selects), carried);
            }

            // What a step takes from elsewhere (which group, from a number node or a loop's pass; an axis from a node; an
            // "of" step's faces, a selector of their own; a point: D5) is an input like any other, given its value here,
            // in the selector's own place, so each pass of a loop selects with its own. A selector inside a step is
            // known by its own place, within this one's (SelectorPlace: "edges/steps/0/faces"), so it is owed, paid and
            // remembered as any selector is. The rule is then applied with everything written in, and cached by that.
            var inner = new List<Notice>();
            // A made-by step names a node for what its operation made (F14). Each is judged here, by the one judge
            // (SwarfSteps.Problem), against the node's own result as it was given (its warnings too), before anything is
            // cached: whether the node can be named, and whether it is this selector's shape, are never part of what a
            // cached selection shares with another selector. The step is told the node's name for what it says itself.
            var makers = new Dictionary<Argument, (string Name, string? Inside)>(ReferenceEqualityComparer.Instance);
            if (steps.Steps.Any(step => step is MadeByStep))
            {
                var named = new List<SelectorStep>();
                foreach (var step in steps.Steps)
                {
                    if (step is MadeByStep { Node: Missing gone })
                    {
                        // Said as the step says it (Selectors.Describe), whichever way the node went.
                        return new ErrorValue(MissingInputCode, $"These {what} are those made by {InWords.AsTyped(gone.Was)}, which {gone.Gone}.")
                        {
                            Try = gone.Gone == Missing.WasDeleted ? $"Choose another rule for the {what}, or undo the delete." : $"Choose another rule for the {what}.",
                        };
                    }

                    // The maker in whatever form the selector's shape may take (F14): a node, a path into a group to one
                    // (judged by the node it reaches), or a function's input (judged by the shape given).
                    if (step is MadeByStep made && made.Node is NodeReference or PathReference or Input)
                    {
                        var node = SwarfSteps.Reached(made.Node, id => Find(scope, id));
                        var operation = node is null ? null : evaluator._registry.Find(node.Operation);
                        var name = SwarfSteps.Called(made.Node, id => Find(scope, id)) ?? $"the {operation?.DisplayName ?? "node"}";
                        var inside = node is null ? null
                            : operation is null ? "a call of a function" : Flow.HasBlocks(operation) && operation.Id != Flow.Sketch ? Article(operation.DisplayName) : null;
                        var stepNamed = made with { Name = name };
                        makers[stepNamed.Node] = (name, inside);
                        named.Add(stepNamed);
                        continue;
                    }

                    named.Add(step);
                }

                steps = SelectorSteps.Of(named);
            }

            if (!steps.IsWrittenIn)
            {
                var taken = new Dictionary<Argument, (Task<Value> Value, string Source, Parameter Parameter)>(ReferenceEqualityComparer.Instance);
                for (var i = 0; i < steps.Steps.Count; i++)
                {
                    foreach (var (name, argument) in steps.Steps[i].Arguments)
                    {
                        if (argument is not Literal && !taken.ContainsKey(argument))
                        {
                            var parameter = SelectorStep.ParameterFor(name);
                            var (value, from) = Resolve(argument, parameter, scope, index, SelectorPlace.Within(path, $"steps/{i}/{name}"));
                            taken[argument] = (value, from, parameter);
                        }
                    }
                }

                var values = new Dictionary<Argument, Value>(ReferenceEqualityComparer.Instance);
                foreach (var (argument, (value, from, parameter)) in taken)
                {
                    // A made-by step's maker off is lost, never handed on: its base didn't make what it made (D2's delete).
                    var given = makers.ContainsKey(argument) ? await value.ConfigureAwait(false) : Handed(await value.ConfigureAwait(false), parameter);
                    if (given is OffValue lostStep)
                    {
                        return new OffValue(lostStep.Root, null);
                    }

                    if (given is ErrorValue notGiven)
                    {
                        return from == "" ? notGiven : ErrorValue.NotRun(from, notGiven);
                    }

                    // An edge or a round face given for an axis stands for its axis (D10), as anywhere an axis goes.
                    if (Planes.Convert(given, parameter, steps.Steps.Any(s => s is ParallelStep p && ReferenceEquals(p.To, argument))) is var converted && !ReferenceEquals(converted, given))
                    {
                        if (converted is ErrorValue notConverted)
                        {
                            return notConverted;
                        }

                        given = converted;
                    }

                    if (given is SelectionValue { NoRule: true })
                    {
                        return new ErrorValue("swarf.missing-argument", $"The {what} round some faces need those faces chosen: no faces are chosen yet.")
                        {
                            Try = "Choose a rule for the faces.",
                        };
                    }

                    // Which group is the step's own to check, saying what it was given; anything else is checked here.
                    if (!ReferenceEquals(parameter, SelectorStep.TakeParameter) && parameter.Check(given) is { } problem)
                    {
                        return new ErrorValue("swarf.wrong-argument", problem);
                    }

                    // What a selector inside warns (a changed selection, picks by number) is said on this one, and so on
                    // the node it is written in, or nobody would see it (C14).
                    if (given is SelectionValue && given.Warnings.Count > 0)
                    {
                        inner.AddRange(given.Warnings.Select(w => w.RaisedAt is null ? w.After("Its faces") : w).Where(w => !inner.Contains(w)));
                    }

                    if (makers.TryGetValue(argument, out var maker))
                    {
                        var shapeName = SwarfSteps.Called(selector.Of, id => Find(scope, id));
                        var here = scope.Nodes[index].Name;
                        if (SwarfSteps.Problem(given, selector.Selects, maker.Name, model, shapeName, here, maker.Inside) is { } refused)
                        {
                            return BuiltIn.Refused(refused);
                        }
                    }

                    values[argument] = given with { Warnings = [] };
                }

                steps = steps.With(argument => values.TryGetValue(argument, out var given) ? new Literal(given) : argument);
            }

            var key = new CacheKey(selector.Selects == Selects.Edges ? "selector: edges" : "selector: faces", 1, [shape, steps]);
            var (selection, _) = await evaluator.Compute(key, $"The selector of {what}", () => BuiltIn.Select(model, selector.Selects, steps), Number, token,
                                                         place: new SelectorPlace(scope.Nodes[index].Id, path, scope.Way)).ConfigureAwait(false);
            var remembered = Off(unused ? BuiltIn.Remembered(selection, scope.Way is { } way ? selector.Cases[way]?.Expect : selector.Expect, selector.Selects, AxisSources.Has(graph, selector))
                : Checked(selection, selector, scope, new SelectorPlace(scope.Nodes[index].Id, path)), scope.Nodes[index].Id);
            // Of a part, by name: a frame's faces are of the one part, and which is what the maker looks for.
            if (ofPart && remembered is ErrorValue { Code: Selection.NothingSelected.Code } none && AssemblyShapes.FramePart(graph, scope.Nodes[index], path.Split('/')[0]) is { } on)
            {
                remembered = none with { Message = $"No {what} of {on.Name} are picked: the selector selects nothing there." };
            }

            if (remembered is SelectionValue picked && shape is SketchValue of && (of.Frame is not null || of.NamesGone.Count > 0))
            {
                remembered = picked with { Frame = of.Frame, NamesGone = of.NamesGone };
            }

            return Carrying(inner.Count == 0 || remembered is ErrorValue ? remembered : remembered with { Warnings = [.. remembered.Warnings, .. inner] }, carried);
        }

        // A selection with the warnings raised to travel that its shape carries, each once; an error or an off value is said
        // as it is, carrying nothing.
        private static Value Carrying(Value selection, List<Notice> carried) =>
            selection is ErrorValue or OffValue || carried.All(selection.Warnings.Contains) ? selection
                : selection with { Warnings = [.. selection.Warnings, .. carried.Where(w => !selection.Warnings.Contains(w))] };

        /// <summary>
        /// A selection whose shape may come through a suppressed step (D2, "Suppress"), with what it says of remembering
        /// told so: what it selects now is of the model without that step, so remembering it now would remember that, and
        /// switching the step back on would then warn, or pick something else. Said where a maker would accept it.
        /// </summary>
        private Value Off(Value selection, NodeId node)
        {
            if (HandingOn.SuppressedAbove(graph, node) is not { } root ||
                !selection.Warnings.Any(w => w.Code is BuiltIn.SelectionChanged or BuiltIn.NotRemembered))
            {
                return selection;
            }

            var name = graph.Find(root)?.Node is { } r ? r.Name ?? $"a {HandingOn.OperationOf(graph, evaluator._registry, r.Operation)?.DisplayName ?? "node"} with no name" : "a step";
            return selection with
            {
                Warnings = [.. selection.Warnings.Select(w => w.Code is BuiltIn.SelectionChanged or BuiltIn.NotRemembered
                    ? w with { Try = $"A step above, {name}, is suppressed: this is what it {(selection is PlacesValue ? "takes" : "selects")} of the model without it. Switch {name} back on before remembering, or what is remembered is the model without it." }
                    : w)],
            };
        }

        /// <summary>
        /// A selection checked against what its selector remembers (D6) for this instance (C14, the owner's decision of 3
        /// December 2026): outside every loop and function body, its <c>expect</c>; inside one, its case for this way, so
        /// each pass and each call is checked against what it gave itself, and a loop given more passes or fewer warns of
        /// nothing that hasn't changed. An instance with nothing remembered is owed it, as an unset <c>expect</c> is. One
        /// remembered as its instance was made and not yet looked at says so beside it, never in place of a change. One
        /// beyond the most a selector keeps (<see cref="CaseMap.Most"/>) can't be checked, and says so: that travels.
        /// </summary>
        private Value Checked(Value selection, Selector selector, Scope scope, SelectorPlace place)
        {
            if (scope.Way is not { } way)
            {
                return BuiltIn.Remembered(selection, selector.Expect, selector.Selects, AxisSources.Has(graph, selector));
            }

            var entry = selector.Cases[way];
            // Full, and this instance after every one kept: beyond the most kept, so never paid, and said (it travels). One
            // before the last kept is paid in its place (the lowest ways are kept, whatever the history), so is owed.
            if (entry is null && selector.Steps is not null && selector.Cases.Count >= CaseMap.Most && selection is SelectionValue &&
                CaseMap.WayOrder.Instance.Compare(way, selector.Cases.Last) > 0)
            {
                return selection with
                {
                    Warnings =
                    [
                        .. selection.Warnings,
                        new Notice(BuiltIn.CasesFull, Selection.Instance.CasesFullWords(Ways.Named(graph, way)))
                        {
                            Try = "Fewer passes or calls bring it within what is kept; or put the work in a function called fewer times.",
                        },
                    ],
                };
            }

            var value = BuiltIn.Remembered(selection, entry?.Expect, selector.Selects, AxisSources.Has(graph, selector));
            // Where a rule had nothing to choose (a made curve's start is its own) there is nothing to check.
            if (entry is { AsMade: true, Expect.Types: not ["made"] } && value is SelectionValue { Now: { } } && !value.Warnings.Any(w => w.Code == BuiltIn.SelectionChanged))
            {
                NotChecked(way);
                value = value with
                {
                    Warnings =
                    [
                        .. value.Warnings,
                        new Notice(BuiltIn.SelectionNotChecked,
                            selector.Selects == Selects.Places
                                ? $"Not checked yet: this remembers {(entry.Expect.Types is ["meetings"] ? "which place it took" : entry.Expect.Types is [Expectation.FrameKind] ? "where it was and which way it pointed" : "where it started")} when {Made(way)} was made. Check it, and remember it."
                                : $"Not checked yet: this selector remembers what it selected when {Made(way)} was made ({entry.Expect.Count} " +
                                  $"{(selector.Selects == Selects.Edges ? entry.Expect.Count == 1 ? "edge" : "edges" : entry.Expect.Count == 1 ? "face" : "faces")}). " +
                                  "Check it, and choose Remember this selection.")
                        {
                            Note = true, Way = way,
                        },
                    ],
                };
            }
            else if (entry is { AsMade: true, Expect.Types: not ["made"] })
            {
                NotChecked(way);
            }

            return value;
        }

        // The instance a way ends at, in words: the call's name, or the loop's pass.
        private string Made(string way) =>
            Ways.Segments(way)[^1] is var last && Ways.AsPass(last) is { } p
                ? $"pass {p.Pass + 1} of {graph.Find(p.Loop)?.Node.Name ?? Apart.Label(graph, p.Loop)}"
                : graph.Find(new NodeId(last))?.Node is { } call ? call.Name ?? Apart.Label(graph, call.Id) : "it";

        // The instances whose selections were remembered as they were made and not yet looked at: by every call and loop
        // they are under (a way up to a call, or up to a loop without its pass), so what a call's or a loop's own node says,
        // folded (C14), is a look-up, never a scan.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Collections.Concurrent.ConcurrentDictionary<string, byte>> _notChecked =
            new(StringComparer.Ordinal);

        private void NotChecked(string way)
        {
            var segments = Ways.Segments(way);
            for (var i = 0; i < segments.Length; i++)
            {
                var upTo = string.Join('/', segments[..i]);
                var head = Ways.AsPass(segments[i]) is { } p ? p.Loop.Value : segments[i];
                _notChecked.GetOrAdd(upTo.Length == 0 ? head : $"{upTo}/{head}", _ => new(StringComparer.Ordinal)).TryAdd(way, 0);
                if (Ways.AsPass(segments[i]) is null)
                {
                    continue;
                }

                _notChecked.GetOrAdd(upTo.Length == 0 ? segments[i] : $"{upTo}/{segments[i]}", _ => new(StringComparer.Ordinal)).TryAdd(way, 0);
            }
        }

        /// <summary>The instances under a call's way, or a loop's (its way without its pass), not checked yet, in way order.</summary>
        public IReadOnlyList<string> NotCheckedUnder(string way) =>
            _notChecked.TryGetValue(way, out var under) ? [.. under.Keys.Order(CaseMap.WayOrder.Instance)] : [];

        // A node by its id, as a reference from this scope would reach it: in this block or an enclosing one. Null if
        // there is none (the reference's own error says why).
        private static Node? Find(Scope scope, NodeId id)
        {
            for (var s = scope; s is not null; s = s.Parent)
            {
                foreach (var node in s.Nodes)
                {
                    if (node.Id == id)
                    {
                        return node;
                    }
                }
            }

            return null;
        }

        private static string Article(string name) => (name.Length > 0 && "AEIOU".Contains(name[0], StringComparison.Ordinal) ? "an " : "a ") + name;

        // The shape a selector selects of, as an input: named in the errors of a reference that can't be followed.
        private static readonly Parameter SelectorShape = new("of", "The selector's shape", ValueKind.Part) { AlsoAccepts = [ValueKind.Sketch] };

        // An unnamed step of a function's body, named by what it is until its call names the function.
        private const string InBody = "\u0001";

        private static string Describe(Node node, int index) => node.Name is { } name ? $"\"{name}\"" : $"node {index + 1}";

        // A mesh, or a list's meshes, told the node it came from (MeshValue.TakenFrom, never part of what it is, so the
        // cache still knows it by its triangles alone).
        private static Value Tagged(Value given, string source)
        {
            var node = source.Length == 0 ? null : source;
            return given switch
            {
                MeshValue mesh => mesh with { TakenFrom = node },
                ListValue list when list.Items.Any(v => v is MeshValue) =>
                    list with { Items = SchematiqList.Create(list.Items.Select(v => v is MeshValue m ? m with { TakenFrom = node } : v).ToArray()) },
                _ => given,
            };
        }

        // Where a node is among the nodes of the block being run; null where it is in another (places compare only within
        // one block).
        private static int? Position(Scope scope, NodeId id)
        {
            for (var n = 0; n < scope.Nodes.Count; n++)
            {
                if (scope.Nodes[n].Id == id)
                {
                    return n;
                }
            }

            return null;
        }

        /// <summary>The error of an input whose source was deleted (D2 of docs/format-4.md): what it needs and what
        /// went, with what it was as the thing to go by. Never the parameter's default.</summary>
        private static ErrorValue MissingInput(Parameter parameter, Missing gone) =>
            new(MissingInputCode, $"{parameter.DisplayName} needs {Needed(parameter)}: {gone.Deleted} {gone.Gone}.")
            {
                // What it was, where that says more than the name of what went (a path into it, a sum): never the same
                // thing twice ("the Cylinder it used was deleted. It was the Cylinder it used.").
                Try = (gone.Was == gone.Deleted ? "" : $"It was {InWords.AsTyped(gone.Was)}. ") +
                      (ReferenceEquals(parameter, SelectorShape) ? "Choose another shape for the selector to select of"
                          : ReferenceEquals(parameter, SelectorStep.TakeParameter) ? "Say which group the step takes"
                          : $"Give {parameter.DisplayName} something else") +
                      $", or undo the {(gone.Gone == Missing.WasDeleted ? "delete" : "paste")}.",
            };

        private static string Needed(Parameter parameter) => parameter.Kind switch
        {
            ValueKind.Number when parameter.Dimension is { } dimension => Parameter.Describe(dimension),
            ValueKind.Boolean => "a yes or no",
            ValueKind.Text => "text",
            _ => parameter.Wanted,
        };

        private static Task<Value> Fail(string code, string message, string? tryThis = null) =>
            Task.FromResult<Value>(new ErrorValue(code, message) { Try = tryThis });
    }

    // An operation's result for its argument values: from the cache, a computation in progress, or a new one.
    private Task<(Value Value, bool FromCache)> Compute(Operation operation, Value[] values, SelectorPlace place, long run, CancellationToken token)
    {
        var inputs = new Inputs(operation.Parameters.Select((p, i) => (p.Name, Value: values[i])).Where(x => x.Value is not null)
                                               .ToDictionary(x => x.Name, x => x.Value));
        return Compute(new CacheKey(operation.Id, operation.Version, values), operation.DisplayName, () => Warmed(BuiltIn.WithVolume(operation, WithMeshes(operation, inputs))), run, token,
            value => Explain.Value(operation.Id, operation.DisplayName, inputs, value), place: place);
    }

    /// <summary>
    /// The operation's work with each mesh given where it takes one as a solid made that solid first (C28; <see
    /// cref="Parameter.MeshAsSolid"/>), each mesh in a list too, in the node's own work: under its cancellation, inside its
    /// protection, so a stop or a fault lands on this node. A mesh that bounds no solid is the node's error, naming the
    /// mesh, its node and its file; what Kerf turned round is said on the node's result.
    /// </summary>
    private static Value WithMeshes(Operation operation, Inputs inputs)
    {
        if (!operation.Parameters.Any(q => q.MeshAsSolid) || !inputs.All.Any(kv => kv.Value is MeshValue || kv.Value is ListValue l && l.Items.Any(v => v is MeshValue)))
        {
            return operation.Evaluate(inputs);
        }

        var given = new Dictionary<string, Value>(StringComparer.Ordinal);
        var said = new List<Notice>();
        foreach (var (name, value) in inputs.All)
        {
            given[name] = value;
            if (operation.Parameter(name) is not { MeshAsSolid: true })
            {
                continue;
            }

            if (value is MeshValue mesh)
            {
                var solid = Imports.MeshTaken.Of(mesh, MeshNodeMark(name), operation.DisplayName);
                if (solid is ErrorValue error)
                {
                    return error with { Input = name };
                }

                said.AddRange(solid.Warnings.Where(w => !said.Contains(w)));
                given[name] = solid;
            }
            else if (value is ListValue list && list.Items.Any(v => v is MeshValue))
            {
                var items = new List<Value>(list.Items.Count);
                for (var n = 0; n < list.Items.Count; n++)
                {
                    if (list.Items[n] is not MeshValue item)
                    {
                        items.Add(list.Items[n]);
                        continue;
                    }

                    var at = $"item {n} of {MeshNodeMark(name)} (numbered from 0)";
                    var solid = Imports.MeshTaken.Of(item, at, operation.DisplayName);
                    if (solid is ErrorValue error)
                    {
                        return error with { Input = name };
                    }

                    said.AddRange(solid.Warnings.Where(w => !said.Contains(w)));
                    items.Add(solid);
                }

                given[name] = list with { Items = SchematiqList.Create(items.ToArray()) };
            }
        }

        var made = operation.Evaluate(new Inputs(given));
        return made is ErrorValue || said.Count == 0 ? made : made with { Warnings = [.. said, .. made.Warnings.Where(w => !said.Contains(w))] };
    }

    /// <summary>
    /// Where the words of a mesh taken as a solid name its node: a mark for the input (never the node's name), as what is
    /// worked out is cached by the mesh's triangles, which a rename or a second import of the same file leaves the same,
    /// so a name read in the work would be another node's or an old one (the review of 4 December 2026). The node's name
    /// is put in after, outside the cache (<see cref="MeshNodesNamed"/>).
    /// </summary>
    internal static string MeshNodeMark(string input) => $"\u0001{input}\u0002";

    /// <summary>The node each mesh taken as a solid came from, put into the words where its mark is (<see cref="MeshNodeMark"/>):
    /// its name, or where it has none (an inline call's), the words without it.</summary>
    internal static Value MeshNodesNamed(Operation operation, Value?[] values, Value value)
    {
        string Named(string text)
        {
            if (!text.Contains('\u0001', StringComparison.Ordinal))
            {
                return text;
            }

            for (var p = 0; p < values.Length; p++)
            {
                var mark = MeshNodeMark(operation.Parameters[p].Name);
                if (!text.Contains(mark, StringComparison.Ordinal))
                {
                    continue;
                }

                var node = values[p] switch
                {
                    MeshValue mesh => mesh.TakenFrom,
                    ListValue list => list.Items.OfType<MeshValue>().Select(m => m.TakenFrom).FirstOrDefault(),
                    _ => null,
                };
                text = node is null
                    ? text.Replace($" of {mark}", "", StringComparison.Ordinal).Replace($" {mark}", "", StringComparison.Ordinal).Replace(mark, "", StringComparison.Ordinal)
                    : text.Replace(mark, node, StringComparison.Ordinal);
            }

            return text;
        }

        Notice Said(Notice w) => w.Message.Contains('\u0001', StringComparison.Ordinal) || w.Detail?.Contains('\u0001', StringComparison.Ordinal) == true
            ? w with { Message = Named(w.Carrying.Message), Detail = w.CarryingDetail is { } said ? Named(said) : null }
            : w;

        if (!operation.Parameters.Any(q => q.MeshAsSolid))
        {
            return value;
        }

        var said = value.Warnings.Any(w => w.Message.Contains('\u0001', StringComparison.Ordinal)) ? value with { Warnings = [.. value.Warnings.Select(Said)] } : value;
        return said is ErrorValue error && error.Message.Contains('\u0001', StringComparison.Ordinal)
            ? error with { Message = Named(error.Carrying.Message), Try = error.Carrying.Try is { } tryThis ? Named(tryThis) : null, Detail = error.CarryingDetail is { } detail ? Named(detail) : null }
            : said;
    }

    // A solid with a face on an offset surface has its volume measured finely here, off the app's thread, waiting under the
    // node's cancellation (in force as its work runs), before its result is given, so the app finds it measured and never
    // measures it itself (Volumes).
    private static Value Warmed(Value value)
    {
        if (value is PartValue part)
        {
            Volumes.Warm(part.Part);
        }

        return value;
    }

    // Serves a result from the cache, joins a computation in progress, or starts one: an operation's, or a selector's
    // selection, which is cached by its shape and its rule as an operation is by its inputs.
    private async Task<(Value Value, bool FromCache)> Compute(CacheKey key, string what, Func<Value> work, long run, CancellationToken token,
                                                              Func<Value, Value>? explain = null, bool own = false, SelectorPlace? place = null)
    {
        if (!Caches)
        {
            // For tests: nothing kept, nothing shared, every time worked out.
            var worked = await _schedule(() =>
            {
                Interlocked.Increment(ref _computations);
                using (Cancellation.Use(token))
                {
                    return Safely(what, work, explain, own);
                }
            }, token).ConfigureAwait(false);
            return (worked, false);
        }

        while (true)
        {
            // A cancelled run asks for nothing: it would only begin work nobody wants, and say its places had moved on.
            token.ThrowIfCancellationRequested();
            Computation? computation = null;
            Value? served = null;
            var ending = false;
            List<Computation> unwanted = [];
            lock (_lock)
            {
                // The place asks for something else than what ran out of time there: that try is over, so asking for it again
                // tries again. So is one still going, which a copy may still want: if it runs out, it isn't this place's.
                if (place is { } moved)
                {
                    if (_ranOut.TryGetValue(moved, out var tried) && !tried.Equals(key))
                    {
                        LetGo(moved);
                    }

                    foreach (var (other, going) in _running)
                    {
                        // Let be for a new run to take up (Handover), and the only place it was for wants something else: it
                        // goes now, as edits that come faster than a large graph is walked through keep a handover open.
                        if (!other.Equals(key) && going.Places.Remove(moved) && going.Places.Count == 0 && going.Unwanted)
                        {
                            going.Stopped = true;
                            unwanted.Add(going);
                        }
                    }
                }

                if (_cache.TryGetValue(key, out var cached))
                {
                    if (place is { } asks && cached.Value is ErrorValue { RanOutOfTime: true })
                    {
                        _ranOut[asks] = key;
                    }

                    _cache[key] = (cached.Value, Math.Max(cached.Used, run));
                    _hits++;
                    served = cached.Value;
                }
                else if (_running.TryGetValue(key, out computation) && computation.Stopped)
                {
                    ending = true;
                }
                else
                {
                    if (computation is null)
                    {
                        computation = _running[key] = new Computation { Tries = _tries };
                    }

                    computation.Interest++;
                    // Before it starts: on one thread it has finished by the time Start returns.
                    if (place is { } waits)
                    {
                        computation.Places.Add(waits);
                    }

                    computation.Task ??= Start(what, work, explain, key, computation, run, own);
                }
            }

            unwanted.ForEach(c => c.Cancel()); // outside the lock: cancellation runs callbacks
            if (served is not null)
            {
                return (served, true);
            }

            if (ending)
            {
                // The same work, told to stop and not stopped yet: Kerf can't always stop at once. Begun again beside it,
                // each quick edit would add a copy, all slowing each other. So it is let end, and then asked for afresh:
                // what it gave is in the cache if it was finished whole (Start), and otherwise it begins again.
                await ((Task)computation!.Task).WaitAsync(token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                continue;
            }

            // This run stops wanting the result once it has it, or the moment it is cancelled (WaitAsync throws then); the
            // computation stops when nobody wants it. (A token registration would be disposed by this finally before its
            // callback ran, so it would never release.)
            Value value;
            try
            {
                value = await computation!.Task.WaitAsync(token).ConfigureAwait(false);
            }
            finally
            {
                Release(computation!);
            }

            // It ran out of time, and another try was asked for since it began: it isn't the answer to that.
            if (value is ErrorValue { RanOutOfTime: true } && computation.Tries != Interlocked.Read(ref _tries))
            {
                continue;
            }

            return (value, false);
        }
    }

    // One run stops wanting a computation. The last one out cancels it, unless another run is taking a run's place and may
    // want it (Handover), which none does once every place it was for has asked for something else. It stays in _running
    // until it has ended, so that it is never begun again beside itself.
    private void Release(Computation computation)
    {
        bool cancel;
        lock (_lock)
        {
            computation.Interest--;
            cancel = computation.Unwanted && (_handovers == 0 || computation.Places.Count == 0);
            if (cancel)
            {
                computation.Stopped = true;
            }
        }

        if (cancel)
        {
            computation.Cancel(); // outside the lock: cancellation runs callbacks
        }
    }

    // After a run finishes: forgets results no run has used in the last KeptForRuns. Runs still going used theirs at
    // numbers above this one's, or will mark them again when they ask, so nothing they need is lost; at worst a result
    // is worked out again.
    private void Trim(long finished)
    {
        lock (_lock)
        {
            var oldest = finished - KeptForRuns;
            foreach (var key in _cache.Where(e => e.Value.Used <= oldest).Select(e => e.Key).ToList())
            {
                _cache.Remove(key);
            }

            foreach (var place in _ranOut.Where(e => !_cache.ContainsKey(e.Value)).Select(e => e.Key).ToList())
            {
                _ranOut.Remove(place);
            }
        }
    }

    private async Task<Value> Start(string what, Func<Value> work, Func<Value, Value>? explain, CacheKey key, Computation computation, long run, bool own)
    {
        try
        {
            var value = await _schedule(() =>
            {
                Interlocked.Increment(ref _computations);
                using (Cancellation.Use(computation.Token))
                {
                    return Safely(what, work, explain, own);
                }
            }, computation.Token).ConfigureAwait(false);
            lock (_lock)
            {
                _running.Remove(key);
                // Told to stop, only what was finished whole counts: Kerf throws where it stops, so a result is the inputs'
                // own; but an error may be only of the stopping, and is dropped.
                if (computation.Stopped && value is ErrorValue or SolvedSketch { Solved.Result: ErrorValue })
                {
                    return value;
                }

                // A refusal for want of time is kept only for the places that still ask for it, and never where another try
                // was asked for since it began.
                var ranOut = value is ErrorValue { RanOutOfTime: true };
                if (ranOut && (computation.Places.Count == 0 || computation.Tries != _tries))
                {
                    return value;
                }

                _cache[key] = (value, run);
                if (ranOut)
                {
                    foreach (var place in computation.Places)
                    {
                        _ranOut[place] = key;
                    }
                }
            }

            return value;
        }
        catch
        {
            lock (_lock)
            {
                _running.Remove(key);
            }

            throw;
        }
    }

    // An operation's result, with any failure as an error value rather than an exception (C10), and Kerf's codes said
    // for the operation by Explain (D17): Kerf's words are the detail, never the message. Cancellation passes. Swarf's own
    // work (a sketch's solve) is run as it always was: outside Kerf's warning scope (it says its own, from the solution),
    // and a fault in it thrown, to reach the store's fault boundary (C23), never made an error value and cached.
    private static Value Safely(string what, Func<Value> work, Func<Value, Value>? explain, bool own)
    {
        if (own)
        {
            return work();
        }

        // A node's own scope, setting aside one inherited from whoever started the computation (KerfWarnings.ForNode), so
        // its warnings are its own, said once, and never said by a node that merely scheduled it.
        var value = KerfWarnings.ForNode(() =>
        {
            try
            {
                return work();
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                return Failure(e, what);
            }
        });

        return Bounded(explain is null ? value : explain(value));
    }

    /// <summary>
    /// An operation's failure as its node's error (<see cref="Safely"/>'s catches, and a call evaluated in place inside an
    /// argument's, <see cref="Operations.Literals"/>), cancellation apart: Kerf's own failure with its codes, a fault in Kerf
    /// that ended a search of Swarf's, Swarf's own refusal, then Kerf's bug and Kerf's marked refusal thrown bare past
    /// Kerf.Modeling, and anything else as a failure Swarf doesn't expect.
    /// </summary>
    internal static Value Failure(Exception e, string what)
    {
        switch (e)
        {
            case ModelingException m:
                return ErrorValue.From(m.Diagnostics);
            case KerfFaulted f:
                // A fault in Kerf that ended a search or judgement of Swarf's (KerfFaults): said as Kerf's bug, never as a size.
                return ErrorValue.Of(f);
            case Refused r:
                // Swarf's own refusal, from a check the exported code makes too (a point Kerf couldn't place inside or
                // outside, Checks.Decided): the node's error in its own words, as the exported code throws it.
                return ErrorValue.Of(r);
        }

        if (KerfFaults.Threw(e, asWas: true) == KerfThrew.Bug)
        {
            // A bug in Kerf thrown bare past Kerf.Modeling (a box read straight from the kernel): said as Kerf's, never as a
            // fault Swarf doesn't expect. Marked by Kerf, or of a bug's kind (a null reference, a bad cast, an index, a
            // division) thrown inside Kerf; only an argument exception Kerf doesn't mark is said below, as before: Kerf's
            // upper layers refuse sizes with plain argument exceptions (KerfFaults.Threw).
            return ErrorValue.Of(KerfFaults.Of(e, what, asked: true));
        }

        if (KerfFaults.Threw(e) == KerfThrew.Refusal && KerfMarks.Refusal(e))
        {
            // Kerf's refusal thrown bare, past Kerf.Modeling, and marked with its failure (from Kerf 0.10.0-offline.21 an
            // approximation it wouldn't keep unwatched, geometry.conversion-inexact, among them): an error carrying
            // Kerf's code, so Explain says it in Swarf's words. One Kerf doesn't mark carries no code worth saying
            // (Kerf's diagnostic of it would call it a fault), so it is said below.
            return ErrorValue.From(KerfMarks.DiagnosticOf(e));
        }

        return new ErrorValue(FaultCodes.OperationFailed, $"{what} failed in a way Swarf doesn't expect.")
        {
            Detail = InWords.NotKerfs(e.Message),
            Try = "This is likely a fault in Swarf or Kerf: please report it, with the file.",
        };
    }

    // A part Kerf can't bound (a damaged face, C32) is said on its node's value, so every head that shows the node says it,
    // whichever of its readers needs the box. Where Kerf says why (its measurement.box-fallback, from 0.10.0-offline.19,
    // Swarf's request 66), its words are the detail, and any faces it names are where: the seam reads that warning as a
    // result, so it reaches no scope by itself, and is said here, once, on the node whose part it is. The loose box is
    // enough to tell (Kerf gives the whole space in both), and the seam keeps it for the part's other readers.
    internal static Value Bounded(Value value)
    {
        if (value is not PartValue part || value.Warnings.Any(w => w.Code == Boxes.Code) || Boxes.Loose(part.Part) is not { IsKnown: false } loose)
        {
            return value;
        }

        return value with
        {
            Warnings =
            [
                .. value.Warnings,
                new Notice(Boxes.Code, (loose.IsRefused ? loose.Words : Boxes.Words) + ".")
                {
                    Try = Boxes.TryThis, Detail = loose.Fallback?.Message, Where = loose.Fallback is { } said ? Place.Of(said.Shapes) : [],
                },
            ],
        };
    }

    /// <summary>What two parts share, as the cache keeps it (<see cref="Run"/>'s Clashing). Never a node's value.</summary>
    private sealed record ClashValue(Clashes.Shared Shared) : Value
    {
        public override ValueKind Kind => ValueKind.Placed;
        public override string Summary => "a check for clashes";
    }

    // One part's bodies as they are compared: its solids; or, against a mesh, triangles, made when first asked for and once for the
    // assembly's check, however many meshes it comes near.
    private sealed class ClashBodies(PlacedValue placed)
    {
        private readonly Lock _making = new();
        private IReadOnlyList<Kerf.Topology.Shape>? _solids;
        private MeshMeeting.FitMesh? _mesh;

        public Boxed Box { get; } = placed.Placed is MeshValue mesh ? new Boxed(new Kerf.Geometry.BoundingBox(mesh.Mesh.Box.Min, mesh.Mesh.Box.Max)) : Boxes.Loose(placed.Shown);

        private bool IsMesh => placed.Placed is MeshValue;

        private IReadOnlyList<Kerf.Topology.Shape> Solids
        {
            get
            {
                lock (_making)
                {
                    return _solids ??= [.. placed.Shown.Shape.Solids().Select(s => (Kerf.Topology.Shape)s)];
                }
            }
        }

        // The part's triangles as one mesh, a 3MF's bodies together, as its exported C# reads them.
        private MeshMeeting.FitMesh Mesh
        {
            get
            {
                // Kept only once made: a pair's work that is stopped leaves the next to make them.
                lock (_making)
                {
                    return _mesh ??= placed.Placed is MeshValue mesh ? MeshMeeting.FitMesh.Of(mesh.Mesh.Positions, mesh.Mesh.Corners, mesh.Health.OpenEdges == 0)
                        : MeshMeeting.FitMesh.Joined([.. Solids.Select(Clashes.Meshed)]);
                }
            }
        }

        public static Clashes.Shared Judge(ClashBodies a, ClashBodies b) => a.IsMesh || b.IsMesh ? Clashes.OfMeshes(a.Mesh, b.Mesh) : Clashes.OfSolids(a.Solids, b.Solids);
    }

    /// <summary>A sketch's solve as the cache keeps it (<see cref="Run"/>'s Solve): its result, its nodes' and the snapshot
    /// it gives. Never a node's value.</summary>
    private sealed record SolvedSketch(Sketching.SketchNodes.Solved Solved) : Value
    {
        public override ValueKind Kind => ValueKind.Sketch;
        public override string Summary => "a sketch's solve";
    }

    /// <summary>A computation in progress, how many runs want it (read and written under the evaluator's lock), and
    /// its own cancellation.</summary>
    private sealed class Computation
    {
        private readonly CancellationTokenSource _cancellation = new();

        public Task<Value> Task { get; set; } = null!;

        public CancellationToken Token => _cancellation.Token;

        public int Interest { get; set; }

        /// <summary>Whether it was told to stop, so that nobody may join it (under the evaluator's lock).</summary>
        public bool Stopped { get; set; }

        /// <summary>Whether no run wants it and it still runs, not yet told to stop (under the evaluator's lock).</summary>
        public bool Unwanted => Interest == 0 && !Stopped && !Task.IsCompleted;

        /// <summary>How many times another try had been asked for as it began (<see cref="ForgetRanOut"/>).</summary>
        public long Tries { get; init; }

        /// <summary>The places that asked for it (read and written under the evaluator's lock).</summary>
        public HashSet<SelectorPlace> Places { get; } = [];

        public void Cancel() => _cancellation.Cancel();
    }

    /// <summary>The cache's key (C12): the operation, its version, and its argument values in the parameters' order; for
    /// a selector's selection, its shape and its rule.</summary>
    private sealed class CacheKey(string operation, int version, object?[] values) : IEquatable<CacheKey>
    {
        private readonly int _hash = Hash(operation, version, values);

        public bool Equals(CacheKey? other) =>
            other is not null && _hash == other._hash && operation == other.Operation && version == other.Version &&
            values.Length == other.Values.Length && values.Zip(other.Values).All(p => Same(p.First, p.Second));

        public override bool Equals(object? obj) => Equals(obj as CacheKey);
        public override int GetHashCode() => _hash;

        private string Operation => operation;
        private int Version => version;
        private object?[] Values => values;

        // A key holds everything the work reads (C12), and warnings are read: two inputs are the same only if the work
        // can't tell them apart. Equal values (shapes the same Kerf objects), saying the same warnings in the same order,
        // each raised at the same node; a sketch on the same plane (what a Revolve checks its axis against) with the same
        // named values; and a list's items and a group's values each so. Never looser than the values' own equality,
        // which leaves warnings, planes and named values out. (An operation is given its inputs without their warnings,
        // but for one it passes on: so for an operation it is that one's warnings that count; for a sketch's solve, its
        // model edges' and its dimensions'.)
        private static bool Same(object? a, object? b) => ReferenceEquals(a, b) || (a is Value x && b is Value y ? Alike(x, y) : Equals(a, b));

        private static bool Alike(Value a, Value b) =>
            ReferenceEquals(a, b) ||
            a.Equals(b) &&
            a.Warnings.Count == b.Warnings.Count && a.Warnings.Zip(b.Warnings).All(w => w.First.Equals(w.Second) && w.First.RaisedAt == w.Second.RaisedAt) &&
            (a, b) switch
            {
                (SelectionValue s, SelectionValue t) => SameGone(s.NamesGone, t.NamesGone),
                (SketchValue s, SketchValue t) => Equals(s.Frame, t.Frame) && SameGone(s.NamesGone, t.NamesGone) && s.Parts.Count == t.Parts.Count &&
                                                  s.Parts.All(p => t.Parts.TryGetValue(p.Key, out var v) && Alike(p.Value, v)),
                (ListValue l, ListValue m) => l.Items.Zip(m.Items).All(p => Alike(p.First, p.Second)),
                (GroupValue g, GroupValue h) => (g.Shape is null ? h.Shape is null : h.Shape is not null && Alike(g.Shape, h.Shape)) &&
                                                g.Named.All(p => h.Named.TryGetValue(p.Key, out var v) && Alike(p.Value, v)),
                _ => true,
            };

        private static bool SameGone(IReadOnlyList<(string Step, IReadOnlyList<string> Names)> a, IReadOnlyList<(string Step, IReadOnlyList<string> Names)> b) =>
            a.Count == b.Count && a.Zip(b).All(g => g.First.Step == g.Second.Step && g.First.Names.SequenceEqual(g.Second.Names));

        private static int Hash(string operation, int version, object?[] values)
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

    /// <summary>Whether an input with no rule chosen is one whose operation then gives the shape it carries on unchanged
    /// (D7): a lead that says what the node doesn't do while nothing is chosen, the operation carrying another shape on
    /// (an Extrude or a Thicken joined to its target).</summary>
    private static bool Carried(Operation operation, IReadOnlyDictionary<string, Argument> arguments, int p) =>
        operation.Parameters[p] is { Lead: true, NothingChosen: not null } && operation.Base(arguments) is { } carried && Chain.IsShape(carried.Kind);
}
