using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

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
    private readonly TimeProvider _time;
    private CancellationTokenSource? _run;
    private TaskCompletionSource _idle = Completed();

    /// <param name="post">Runs an action on the UI thread later (the app's dispatcher, in the app).</param>
    /// <param name="registry">The operations.</param>
    /// <param name="evaluator">The evaluator.</param>
    /// <param name="time">The clock <see cref="Patience"/> is measured by: the system's, but for tests.</param>
    public AppStore(Action<Action> post, Registry? registry = null, Evaluator? evaluator = null, TimeProvider? time = null)
    {
        // Everything the store posts to the UI thread (results arriving, what selectors remember being given to them,
        // patience running out) passes the same boundary as a command: a fault in it is said, not left to end the app.
        _post = action => post(() => Guarded(FaultDuring.Results, action));
        _time = time ?? TimeProvider.System;
        Registry = registry ?? Registry.Default;
        _evaluator = evaluator ?? new Evaluator(Registry);
        Landed(new WeakReference<AppStore>(this));
    }

    // A fine volume landing (Volumes.Measured, on its worker's thread), or a loft's report (LoftFound.Landed), is posted to the UI thread as results are, and counted
    // in the state, so what showed "volume: working…" is drawn again. Held weakly, so a store let go of (a test's, a window
    // closed) isn't kept alive by the static event, and takes its handler off at the next landing. After the app has shut
    // down, the post is the dispatcher's as every result's is.
    private static void Landed(WeakReference<AppStore> weak)
    {
        Landing(weak, s => s with { VolumesLanded = s.VolumesLanded + 1 }, h => Volumes.Measured += h, h => Volumes.Measured -= h);
        Landing(weak, s => s with { LoftsLanded = s.LoftsLanded + 1 }, h => LoftFound.Landed += h, h => LoftFound.Landed -= h);
        Landing(weak, s => s with { ChecksLanded = s.ChecksLanded + 1 }, h => CloseChecks.Landed += h, h => CloseChecks.Landed -= h);
    }

    private static void Landing(WeakReference<AppStore> weak, Func<AppState, AppState> counted, Action<Action> hear, Action<Action> stop)
    {
        Action? landed = null;
        landed = () =>
        {
            if (!weak.TryGetTarget(out var store))
            {
                stop(landed!);
                return;
            }

            store._post(() => store.Dispatch(counted, results: true));
        };
        hear(landed);
    }

    /// <summary>
    /// Whether what a loft did can be read now, without waiting: asks for it where it can't, and <see cref="AppState.LoftsLanded"/> changes when it
    /// can. <see cref="LoftReading.TooMuch"/> where the app has one thread (the browser's single-threaded build) and would stand still
    /// too long over it.
    /// </summary>
    public LoftReading Read(LoftFound loft)
    {
        if (loft.Ready)
        {
            return loft.TooBig ? LoftReading.TooMuch : LoftReading.Ready;
        }

        loft.Ask(_evaluator.OneThreaded ? OneThreadsWait : null);
        return LoftReading.Working;
    }

    /// <summary>The longest the app may stand still over what a loft did, where it has one thread: long enough for most, and not so long as to
    /// be taken for a hang.</summary>
    public TimeSpan OneThreadsWait { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Whether a shape can be checked closely here (<see cref="CloseChecks"/>): not where the app has one thread, and would stand still for
    /// as long as it took.</summary>
    public bool ChecksClosely => !_evaluator.OneThreaded;

    public Registry Registry { get; }
    public AppState State { get; private set; } = AppState.Empty;

    /// <summary>Raised after every change, with the state before and after.</summary>
    public event Action<AppState, AppState>? Changed;

    /// <summary>Raised, with what to say, when an edit is refused: because it would leave a graph whose file would be refused
    /// on opening, or because the command refused it saying why (<see cref="AppState.Refusal"/>). Nothing changes, and the
    /// app says so.</summary>
    public event Action<string>? Refused;

    /// <summary>
    /// Raised, on the UI thread, with what to say of something the store did without the maker asking that they should
    /// look at: a fill that gave sketches the snapshot they owed (D11, C20; <see cref="SnapshotsFilled"/>), once for each
    /// fill, naming every sketch filled in it, and never twice for the same sketch. The app says it in its message bar;
    /// an assistant's tool call during which it happened adds it to its reply as a NOTE.
    /// </summary>
    public event Action<string>? Noticed;

    /// <summary>
    /// What is said when sketches whose model edges had no place remembered are given their snapshot (D11, C20): the
    /// fill takes the drawing at its word, solved against the model as it is, and with nothing stored there was no way to
    /// know whether the file was written against another model, so the maker is asked to look.
    /// </summary>
    public static string SnapshotsFilled(IReadOnlyList<string> sketches) =>
        $"{Listed(sketches)} had model edges with no remembered place, so where they were when {(sketches.Count == 1 ? "it was" : "they were")} drawn wasn't " +
        // Where the model put them when the sketch was first worked out: the graph the debt appeared in, which an edit made
        // while the answer was on its way may already have changed (so never "as it is").
        $"known: they are remembered now, where the model put them when {(sketches.Count == 1 ? "it was" : "they were")} first worked out, with the drawing as " +
        $"it solved there. Look at where what is held to them landed: a change to the model from then on is followed.";

    private static string Listed(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

    /// <summary>
    /// Raised, on the UI thread, when a fault in Swarf's own code is caught at the store's boundary: a command that threw
    /// (nothing changed), something that threw just after a change, or the store's own work between commands. The app
    /// says it to the maker and writes it to its log (C23); a workspace on a file keeps it and throws it to the tool that
    /// called. A store that isn't strict must have a listener: with none, the fault is thrown, never swallowed.
    /// </summary>
    public event Action<SwarfFault>? Faulted;

    /// <summary>
    /// Whether a store throws, rather than refusing and saying so, on an edit that would leave a graph that can't be
    /// saved, and on a fault in Swarf's own code (a command that throws): set by the tests, so that every test that edits
    /// through a store is also a test that no edit can do either, and fails loudly where one does, as before the net.
    /// </summary>
    public static bool StrictByDefault { get; set; }

    /// <summary>Whether this store throws on such an edit or fault (<see cref="StrictByDefault"/>), or refuses the edit
    /// and raises <see cref="Refused"/>, and catches the fault and raises <see cref="Faulted"/>, as the app's does.</summary>
    public bool Strict { get; init; } = StrictByDefault;

    /// <summary>Finishes when the latest evaluation has finished (for tests and for saving thumbnails later).</summary>
    public Task Idle => _idle.Task;

    /// <summary>
    /// A graph worked out beside the state and never put in it: what a handle being dragged shows before it is let go
    /// (the roadmap's phase 3). It shares the evaluator's cache, so only what the dragged value reaches is worked out again,
    /// and a computation another run needs carries on when this one is cancelled. Nothing here holds the store: its own
    /// runs, edits and fills go on as ever, and the caller drops what this gives if the document has changed meanwhile.
    /// Each node's result is told as it arrives (off the UI thread where the evaluator schedules work off it).
    /// </summary>
    /// <param name="graph">The graph to work out.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <param name="onResult">Told each node's result.</param>
    /// <param name="onSelection">Told each selector's selection.</param>
    /// <param name="upTo">The node the preview is for (the one dragged). Where the evaluator has one thread (the browser's
    /// single-threaded build), only it and what comes before it at the top of the graph is worked out, as the whole would
    /// run on the UI thread each figure: what follows stays unworked (stale) until the drag is let go
    /// (<see cref="PreviewsWhole"/>).</param>
    public Task<IReadOnlyDictionary<NodeId, Value>> Preview(Graph graph, CancellationToken cancellationToken, Action<NodeResult>? onResult = null,
                                                           Action<SelectorResult>? onSelection = null, NodeId? upTo = null)
    {
        if (!PreviewsWhole && upTo is { } node && graph.Find(node) is { } place)
        {
            var top = place.Owners.Count > 0 ? place.Owners[0].Owner.Id : node;
            var index = graph.Nodes.ToList().FindIndex(n => n.Id == top);
            if (index >= 0)
            {
                graph = graph with { Nodes = graph.Nodes.Take(index + 1).ToSchematiqList() };
            }
        }

        return _evaluator.Evaluate(graph, cancellationToken, onResult, onSelection: onSelection);
    }

    /// <summary>Whether a preview works out the whole graph (true, with threads), or only up to the node it is for (the
    /// browser's single-threaded build, where the rest would hold up the page).</summary>
    public bool PreviewsWhole => !_evaluator.OneThreaded;

    /// <summary>
    /// Runs a command. One that returns the same state changes nothing and raises nothing. This is the boundary for
    /// faults in Swarf's own code (C23): a command that throws leaves the state exactly as it was (the same object, no
    /// undo step), and the fault is raised as <see cref="Faulted"/> and returned, never thrown (unless the store is
    /// <see cref="Strict"/>, or nothing listens to <see cref="Faulted"/>, when it would otherwise go unsaid). A caller that answers someone else (an assistant's tool) reads what is returned; the rest
    /// can ignore it, as the fault has been said.
    /// </summary>
    /// <returns>The fault, if the command or what followed it threw; null otherwise.</returns>
    public SwarfFault? Dispatch(Func<AppState, AppState> command) => Dispatch(command, results: false);

    /// <summary>
    /// Works the graph out again, trying afresh everything that ran out of time (<see cref="ErrorValue.RanOutOfTime"/>), such
    /// as a loft Kerf couldn't prove in time while the computer was busy. All else is served from the evaluator's cache. No
    /// edit: the graph, the undo steps and what was saved stay as they are. It may be asked for at any time; one asked for
    /// while a run goes takes that run's place, as an edit does.
    /// </summary>
    public SwarfFault? TryAgain() => Guarded(FaultDuring.Results, () =>
    {
        _evaluator.ForgetRanOut();
        var before = State;
        var after = Commands.WithResults(before, before.Graph, new Dictionary<NodeId, Value>(), evaluating: true, new Dictionary<SelectorPlace, Value>());
        State = after;
        Evaluate(after.Graph, after.Editing, after.PreviewWith, null, null);
        Changed?.Invoke(before, after);
    });

    /// <summary>
    /// The search for the rule a choice's picks make in the view, found at the pick itself (<see cref="Choose.Click"/>):
    /// <see cref="Core.Selection.SelectorSearch.Suggest"/>, but for a test that makes it fail or gives an answer of its own.
    /// Every way of picking in the app passes this one.
    /// </summary>
    public Choose.Search Search { get; init; } = Choose.Suggest;

    // A fault is worded by what was being done: the store's own putting of results in the state is said as results, and
    // every other dispatch as the change it is, even one made from a handler of that work's Changed (a real edit).
    private SwarfFault? Dispatch(Func<AppState, AppState> command, bool results)
    {
        var before = State;
        AppState after;
        try
        {
            // Everything that can be worked out before the state changes is, so that a throw anywhere in it changes nothing.
            if (Next(before, command) is not { } next)
            {
                return null;
            }

            after = next;
        }
        catch (Exception e) when (Catches(e))
        {
            return Fault(e, results ? FaultDuring.Results : FaultDuring.Command);
        }

        return Guarded(results ? FaultDuring.Results : FaultDuring.AfterChange, () => Commit(before, after));
    }

    // Whether the store catches a throw: never in a strict store (the tests'), where it must fail what caused it; never
    // cancellation, which is its caller's to handle; never a fault that leaves nothing sound to carry on with.
    private bool Catches(Exception e) => !Strict && e is not OperationCanceledException && !SwarfFault.Fatal(e);

    // Runs the store's own work, catching a fault in it (see Dispatch).
    private SwarfFault? Guarded(FaultDuring during, Action work)
    {
        try
        {
            work();
            return null;
        }
        catch (Exception e) when (Catches(e))
        {
            try
            {
                // Said first: whoever waits on Idle (an assistant's call) must find the fault already raised when it
                // wakes, or it would reply as if nothing had gone wrong.
                return Fault(e, during);
            }
            finally
            {
                // Nothing may then wait for ever on what didn't finish: an assistant's call waiting for the results, say.
                // If the run that shows results has finished, what it was owed is given up on (each selector still owed
                // warns that nothing is remembered, as when patience runs out), and Idle finishes.
                if (_finished)
                {
                    (_patience, _patient) = (Stop(_patience), null);
                    _idle.TrySetResult();
                }
            }
        }
    }

    private SwarfFault Fault(Exception e, FaultDuring during)
    {
        var fault = new SwarfFault(e, during, _time.GetUtcNow());
        // A store that catches a fault and tells no one would turn a loud failure into a quiet one, which is the whole
        // danger of a net: so a store nobody listens to throws it instead. Forgetting to listen is then loud too.
        var faulted = Faulted ?? throw new InvalidOperationException(
            $"Swarf met a fault in its own code, and nothing was listening for it (AppStore.Faulted), so it couldn't be said: {e.GetType().FullName}: {e.Message}", e);
        faulted(fault);
        return fault;
    }

    // The next state, and nothing else changed: null if the command changes nothing (or the edit is refused).
    private AppState? Next(AppState before, Func<AppState, AppState> command)
    {
        // Whatever the command, the selected node stays in sight: a node selected inside a collapsed block, or moved
        // into one, expands what holds it (C8, folding).
        var commanded = command(before);
        // A command that refused saying why: said, and the words not kept. Refused and nothing else changed, it changes nothing.
        if (commanded.Refusal is { } refusal)
        {
            Refused?.Invoke(refusal);
            commanded = commanded with { Refusal = null };
            if (Equals(commanded, before))
            {
                return null;
            }
        }

        var after = Commands.Reveal(commanded);
        if (ReferenceEquals(before, after))
        {
            return null;
        }

        var edited = !ReferenceEquals(before.Graph, after.Graph);
        if (edited)
        {
            // A graph that turns up holding a selector whose debt was paid since (a node pasted from before the fill, a
            // drag begun before it and dropped after) is given what was paid, here, before it is anything's graph: a
            // paid debt is never owed again, to be paid by a later and different graph.
            var filled = Paid(after.Graph);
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
        // that an edit never turns a graph that saves into one that doesn't. It is what reading checks, and the depths,
        // counted by the walk that writes the file (GraphFile.Problem), so what saves is what opens. Nesting deeper than a
        // file holds, or blocks deeper than Swarf works out, is the one refusal that isn't a fault: a maker can build it,
        // and is told what to do instead. It is cheap enough for a drag's many edits on the largest example
        // (EditCheckTests); a selector's cases for each pass and call are checked again only where they, or the calls and
        // loops round them, changed (GraphCheck.Cases).
        if (!IsEdit(before, after) && edited && after.History.Undo.Count == 0 && Core.Files.GraphFile.AlreadyTooDeep(after.Graph, Registry) is { } deep)
        {
            // A graph put in whole (a file opened) that nests more deeply than Swarf works out: it opens, as nothing in it
            // is lost, and says so once, here; the node where it is too deep says so too, once.
            Noticed?.Invoke($"This model can't all be worked out as it is. {deep}");
        }

        if (IsEdit(before, after))
        {
            if (Core.Files.GraphFile.Problem(after.Graph, Registry) is not { } fault)
            {
                _good = after.Graph;
            }
            else if (ReferenceEquals(_good, before.Graph) || Core.Files.GraphFile.Fault(before.Graph, Registry) is null)
            {
                if (fault.IsLimit)
                {
                    // A limit of the file's that a maker can reach (nested too deeply to save): not a fault, so refused and
                    // said plainly, with what to do.
                    Refused?.Invoke($"Swarf didn't make that change: {fault.Message}");
                    return null;
                }

                var said = $"Swarf didn't make that change: it would have left a graph it couldn't save. {fault.Message} This is a fault in Swarf; please report it. ({Core.Values.FaultCodes.UnsaveableChange})";
                if (Strict)
                {
                    throw new InvalidOperationException(said);
                }

                Refused?.Invoke(said);
                return null;
            }
        }

        if (edited)
        {
            return Commands.WithResults(after, after.Graph, new Dictionary<NodeId, Value>(), evaluating: true, new Dictionary<SelectorPlace, Value>());
        }

        // The same graph, previewed another way: the graph's results stay while the previews are worked out again.
        return before.Editing != after.Editing || before.PreviewWith != after.PreviewWith
            ? Commands.WithResults(after, after.Graph, after.Results, evaluating: true, stale: true)
            : after;
    }

    // The next state made the state, and what follows from it started and said.
    private void Commit(AppState before, AppState after)
    {
        var edited = !ReferenceEquals(before.Graph, after.Graph);
        if (edited)
        {
            State = after;
            if (!ReferenceEquals(before.Document, after.Document))
            {
                Forget(); // another document: nothing owed to the one before is wanted
            }

            Owe(after.Graph);
            Evaluate(after.Graph, after.Editing, after.PreviewWith, null, null);
        }
        else if (before.Editing != after.Editing || before.PreviewWith != after.PreviewWith || before.Showing != after.Showing)
        {
            State = after;
            Evaluate(after.Graph, after.Editing, after.PreviewWith, after.Results, after.Selections, stale: true);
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
    //   A selector that remembers nothing is paid what it selects by the graph in which its debt first appeared, from
    //   that graph's own evaluation, whatever has been dispatched since: so an edit made before the results arrive can
    //   never get in ahead and have a changed selection remembered as the right one. A debt that graph couldn't pay
    //   (the shape failed there, the rule selects nothing, nothing reaches it) floats: it is paid by the first shown
    //   evaluation to finish with a good selection for it. There was no right answer for a later edit to overtake,
    //   and the states a maker drags through on the way to mending it are not states they settled on.
    //
    // A debt is a selector's Owed at a place where it is written (a node and the way through its arguments): a copy
    // and its original share an Owed, and are each paid their own selection where both are in the graph that pays.
    // A place first seen while the debt is still waited for, or already paid, at an earlier place, and holding the same
    // selector there (the same shape, by the same reference, and the same steps), is the same selection: a copy, or a
    // node cut and pasted, before the answer arrived. It waits for that earlier answer and is given its payment, and
    // warns, as any selector does, if it selects otherwise in its own graph; were it owed by its own graph instead, a
    // copy made after an edit and before the answer would remember the edit's selection in silence. A copy whose shape
    // was followed to another (a group duplicated with its solid inside, a paste onto another solid) is another
    // selection, and is owed by its own graph.
    //
    // How: when a graph becomes the shown one, each debt in it that no earlier shown graph held is new, and the graph
    // is queued (_owing) for one evaluation of its own, whole, that no later edit cancels (the evaluator shares its
    // work with the run that shows results, so this costs what the edit changed and no more). The queue is bounded by
    // new debts, not by edits: a drag, or any run of edits that makes no new debt, queues nothing. The head of the
    // queue is evaluated, one at a time; what it pays goes into the ledger (_debts), and the ledger is applied to every
    // graph the state holds: the shown one, the saved one, each undo and redo step. What it couldn't pay floats, and
    // each shown run that finishes pays what floats and it selects well (Paying).
    //
    // An evaluation that fails with an exception (the evaluator itself, not the graph) has not shown that its graph
    // couldn't pay, so its debts don't float, to be paid in silence by a later and perhaps edited graph. They stay
    // owed and unpaid where they are: each warns that nothing is remembered, with Remember this selection beside it,
    // and the failure is said on the node as the evaluator's failures are (swarf.evaluator-failed). Nothing is
    // remembered there until the maker or an assistant remembers it; the evaluation has answered, so nothing waits.
    //
    // What ends a queued evaluation besides its answer:
    //
    //   - Another document. The queue is dropped when AppState.Document changes, and what is running is cancelled.
    //   - Nothing needing it. One whose debts no graph the state still holds carries (shown, saved, undo, redo) is
    //     cancelled and dropped (Abandon): a graph that brings such a debt back is owed anew.
    //   - Patience. Nothing waits for ever on an evaluation of a graph the maker has left. Once the shown graph has
    //     settled, the evaluation at the head of the queue is waited for at most Patience more; then it is set aside
    //     (GiveUp). It goes on running, and what it pays when it answers is paid then, as a fill: it is still the only
    //     evaluation that may pay its debts, so a slow answer is never overtaken. But nothing waits for it any longer:
    //     the queue moves on to the next, Idle finishes (so an assistant's tool call returns), and the results held
    //     back while the answer was on its way are shown, each selector still owed warning that nothing is remembered
    //     (swarf.selection-not-remembered), with Remember this selection beside it. That is what the maker and the
    //     assistant are told: what is so. If the answer comes, the warning goes, or becomes that the selection changed.
    //
    // Paying is a fill, not an edit: no undo step, the document no more changed than it was (AppState.Dirty), the
    // count of edits untouched (AppState.Edits), and what the last edit said left exactly as it was.

    /// <summary>How long, once the shown graph has settled, the store waits for an evaluation owed to a graph from
    /// before (the answer to what a selector selected when it was made) before it stops holding anything back for it.
    /// The evaluation goes on, and pays when it answers; see the store's notes on what is owed.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>How many graphs are queued for an evaluation of their own, waiting or running: one for each graph
    /// that brought a new debt, never one for each edit (for the tests, and anything that wants to know).</summary>
    public int Queued => _owing.Count;

    /// <summary>How many such evaluations were set aside, patience being out, and still run on: what they pay is paid
    /// when they answer, but nothing waits for them.</summary>
    public int SetAside => _setAside.Count;

    // Each debt, by its identity. Weak, so a selector long gone takes its entry with it.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Owed, Debt> _debts = new();

    // What each graph holds that is owed, by its debt and place: worked out once for each graph, which is immutable.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, HashSet<(Owed, SelectorPlace)>> _holds = new();

    // The graphs owed an evaluation, oldest first; and those set aside, still running, whose answer is still wanted.
    private readonly List<Owing> _owing = [];
    private readonly List<Owing> _setAside = [];

    // The shown graph's debts, each with the place it is held at; and whether it holds any at all.
    private List<(Debt Debt, SelectorPlace Place)> _shownDebts = [];

    // Whether something was paid that the state hasn't been given yet.
    private bool _toFill;

    // The timer for the evaluation now waited on, once the shown graph has settled.
    private ITimer? _patience;
    private Owing? _patient;

    // A debt: at each place it has been seen in a shown graph, the evaluation it waits on (null once that answered
    // without paying it: it floats), and what each place was paid; the selector each place has been seen holding, to
    // know a place that turns up later holding the same one; and for such a place, the place it is paid as.
    private sealed class Debt
    {
        public Dictionary<SelectorPlace, Owing?> Waits { get; } = [];
        public Dictionary<SelectorPlace, Core.Selection.Expectation> Paid { get; } = [];
        public Dictionary<SelectorPlace, List<Same>> Seen { get; } = [];
        public Dictionary<SelectorPlace, SelectorPlace> Leaders { get; } = [];

        public bool Knows(SelectorPlace place) => Waits.ContainsKey(place) || Paid.ContainsKey(place);

        public void See(SelectorPlace place, Same same)
        {
            if (!Seen.TryGetValue(place, out var seen))
            {
                Seen[place] = seen = [];
            }

            if (!seen.Any(s => s.Is(same)))
            {
                seen.Add(same);
            }
        }

        // The places still known to the ledger that have held this same selector: the paid ones first.
        public IEnumerable<SelectorPlace> Like(Same same) =>
            Seen.Where(e => Knows(e.Key) && e.Value.Any(s => s.Is(same))).Select(e => e.Key).OrderBy(p => Paid.ContainsKey(p) ? 0 : 1);

        public bool Pending(SelectorPlace place) =>
            !Paid.ContainsKey(place) && Waits.TryGetValue(place, out var owing) && owing is { GivenUp: false, Failure: null };

        // Why the evaluation a place waits on failed, where it did: the place is then owed, unpaid, until the maker or
        // an assistant remembers what it selects.
        public Exception? Failed(SelectorPlace place) =>
            !Paid.ContainsKey(place) && Waits.TryGetValue(place, out var owing) ? owing?.Failure : null;

        public bool WaitsOn(SelectorPlace place, Owing owing) =>
            !Paid.ContainsKey(place) && Waits.TryGetValue(place, out var waits) && ReferenceEquals(waits, owing);

        public bool Floats(SelectorPlace place) => !Paid.ContainsKey(place) && Waits.TryGetValue(place, out var owing) && owing is null;
    }

    // What makes two places that share a debt the same selection: the shape it is of, by the same reference, its steps,
    // and the function whose body it is in (an input's name means that function's input, and no other's).
    private readonly record struct Same(Argument Of, Core.Selection.SelectorSteps? Steps, string? Function)
    {
        public static Same At(Graph graph, SelectorPlace place, Selector selector) =>
            new(selector.Of, selector.Steps, Tree.FunctionOf(graph, place.Node)?.Id);

        public bool Is(Same other) => Literals.Same(Of, other.Of) && Equals(Steps, other.Steps) && Function == other.Function;
    }

    private sealed class Owing(Graph graph)
    {
        public Graph Graph { get; } = graph;
        public List<(Owed Owed, Debt Debt, SelectorPlace Place)> Debts { get; } = [];
        public List<Drawing> Drawings { get; } = [];
        public CancellationTokenSource Cancel { get; } = new();
        public bool Running { get; set; }
        public bool GivenUp { get; set; }
        public bool Answered { get; set; }
        public Exception? Failure { get; set; }

        /// <summary>Whether a call or a loop in it may owe what no earlier graph did (Selectors.MayOwe): it is worth a run of
        /// its own, which pays what it reaches (C14).</summary>
        public bool ForCases { get; set; }
    }

    // The calls and loops each selector was already seen to maybe owe for (Selectors.MayOwe): a run of its own is queued
    // only for one not seen, so a drag or a count raised queues nothing (C12).
    private readonly HashSet<(Owed, string)> _mayOweSeen = [];

    // What the ledger pays a selector owed at a place: what that place was paid; or, at a place no shown graph has held
    // it at, what was paid at a place that held the same selector (see the notes above). Nothing for a place still
    // waiting, or floating: it is paid as it is there; nor for another selection, which its own graph pays.
    private Core.Selection.Expectation? PaidAt(Graph graph, SelectorPlace place, Selector selector)
    {
        if (!_debts.TryGetValue(selector.Owed, out var debt))
        {
            return null;
        }

        if (debt.Paid.TryGetValue(place, out var paid))
        {
            return paid;
        }

        return debt.Waits.ContainsKey(place) ? null
            : debt.Like(Same.At(graph, place, selector)).Where(debt.Paid.ContainsKey).Select(like => debt.Paid[like]).FirstOrDefault();
    }

    /// <summary>
    /// A graph with what this store has paid given to the selectors in it that are still owed it: for a graph made
    /// from an older state (a drag's preview, begun before a fill arrived) that is about to be compared with the one
    /// shown. <see cref="Dispatch"/> does the same to every graph it is given.
    /// </summary>
    public Graph Filled(Graph graph) => Paid(graph);

    // A graph with everything this store has paid given to it: what selectors are owed, and what sketches are. Never
    // deeper than a file holds (GraphFile.Fits), as no edit may be: where all of it would be, each is given alone where
    // it fits, and the rest is left owed (said as any memory not yet given is), so nothing the store does can make a
    // document it couldn't save. A graph already too deep (put in whole) is given all of it, as it makes nothing worse.
    private Graph Paid(Graph graph)
    {
        var kept = _dropping is { } dropping && ReferenceEquals(dropping.Graph, graph) ? Selectors.Dropped(graph, dropping.Drops) : graph;
        var all = Core.Sketching.Snapshot.Filled(Selectors.FilledCases(Selectors.Filled(kept, PaidAt), _casesPaid.Values), SnapshotAt);
        if (ReferenceEquals(all, graph) || Core.Files.GraphFile.Fits(all, Registry) || !Core.Files.GraphFile.Fits(graph, Registry))
        {
            return all;
        }

        var paid = graph;
        foreach (var (place, _) in Selectors.All(graph).Where(s => Selectors.Outside(graph, s.Place, s.Selector)).ToList())
        {
            var one = Selectors.Filled(paid, (g, at, selector) => at == place ? PaidAt(g, at, selector) : null);
            if (!ReferenceEquals(one, paid) && Core.Files.GraphFile.Fits(one, Registry))
            {
                paid = one;
            }
        }

        foreach (var sketch in Core.Sketching.Snapshot.Owing(graph).Select(k => k.Id).ToList())
        {
            var one = Core.Sketching.Snapshot.Filled(paid, n => n.Id == sketch ? SnapshotAt(n) : null);
            if (!ReferenceEquals(one, paid) && Core.Files.GraphFile.Fits(one, Registry))
            {
                paid = one;
            }
        }

        return paid;
    }

    // ----- What sketches are owed: their snapshots (D11, C20; Core.Sketching.Snapshot)
    //
    // A sketch whose model edges have no place stored owes its snapshot, and is paid it exactly as a selector is paid what
    // it selects, by the same queue and under the same rules (see the notes above): by the graph in which its debt first
    // appeared, from that graph's own evaluation, which no later edit cancels, so a change to the model made before the
    // answer arrives is followed from the moment the debt appeared and never gets in ahead; where that graph couldn't pay
    // it (the sketch doesn't solve there, or the model above it fails), it floats, paid by the first shown evaluation in
    // which the sketch solves; a failed evaluation leaves it owed and unpaid, said; patience, abandonment and another
    // document end a queued evaluation as they do for selectors; and paying is a fill, given to every graph the state holds.
    //
    // Where it differs: a debt has no identity of its own in memory (a sketch is a node, and nodes carry nothing the file
    // doesn't), so it is the sketch's, by its id, with the drawing it held when its debt appeared. That is enough, because
    // every edit that writes a position into a sketch with model edges stores every model edge's place (SketchCommands.
    // Redrawn, and InStep under every edit), ending the debt: a sketch that still owes holds the drawing it held, but for
    // nodes taken away (Snapshot.Fits). A sketch whose drawing no longer fits (a graph put in whole) is owed anew, by its
    // own graph. A copy or a paste is another sketch, with ids of its own, owed by its own graph: unlike a selector's copy,
    // it doesn't wait for its original's answer, as it is not the same node.
    private sealed class Drawing(Node drawn, Owing? waits, Drawing? leader = null)
    {
        public Node Drawn { get; } = drawn;
        public Owing? Waits { get; set; } = waits;
        public Node? Paid { get; set; }

        // For a copy made before its original was paid (a duplicate, a paste, the same drawing of the same model edges):
        // the original's debt, whose answer it takes, as a selector's copy does.
        public Drawing? Leader { get; } = leader;

        // What it is given: what it was paid, or its original's payment, carried onto its own nodes.
        public Node? Given => Paid ?? (Leader?.Given is { } led ? Core.Sketching.Snapshot.Translated(led, Leader.Drawn, Drawn) : null);

        public bool Pending => Given is null && (Leader is { } l ? l.Pending : Waits is { GivenUp: false, Failure: null });

        public Exception? Failed => Given is null ? Leader is { } l ? l.Failed : Waits?.Failure : null;

        public bool Floats => Given is null && Leader is null && Waits is null;
    }

    // Each sketch's debt, by its id: of this document (dropped with it).
    private readonly Dictionary<NodeId, Drawing> _drawings = [];

    // The sketches whose fill has been said, so none is said twice (of this document).
    private readonly HashSet<NodeId> _toldFilled = [];

    // The shown graph's sketches that owe their snapshot, each with its debt.
    private List<Drawing> _shownDrawings = [];

    // What the ledger pays a sketch that owes its snapshot: what it was paid, where its drawing fits the one paid for.
    private Node? SnapshotAt(Node sketch) =>
        _drawings.TryGetValue(sketch.Id, out var debt) && debt.Given is { } paid && Core.Sketching.Snapshot.Fits(debt.Drawn, sketch) ? paid : null;

    // A graph that has just become the shown one: each sketch in it that owes its snapshot and that no debt is known for
    // (or whose drawing no longer fits the one known) is owed this graph's evaluation.
    private void OweSnapshots(Graph graph, Owing owing)
    {
        _shownDrawings = [];
        foreach (var sketch in Core.Sketching.Snapshot.Owing(graph))
        {
            if (!_drawings.TryGetValue(sketch.Id, out var debt) || !Core.Sketching.Snapshot.Fits(debt.Drawn, sketch))
            {
                // A copy of a sketch whose debt is known (waiting or paid): it takes that answer. Else owed by this graph.
                if (_drawings.Values.FirstOrDefault(d => d.Leader is null && d.Drawn.Id != sketch.Id && Core.Sketching.Snapshot.Copies(d.Drawn, sketch)) is { } original)
                {
                    _drawings[sketch.Id] = debt = new Drawing(sketch, null, original);
                }
                else
                {
                    _drawings[sketch.Id] = debt = new Drawing(sketch, owing);
                    owing.Drawings.Add(debt);
                }
            }

            _shownDrawings.Add(debt);
        }
    }

    // A graph that has just become the shown one: each debt in it that no earlier shown graph held is owed this
    // graph's evaluation, and the graph is queued for it; but a place holding the same selector as one the debt is
    // known at waits for that one's answer, or is given its payment (see the notes above). (What the store has paid
    // was given to it on its way in, so what it still owes is unpaid.)
    private void Owe(Graph graph)
    {
        _shownDebts = [];
        var owing = new Owing(graph);
        var owed = Selectors.All(graph).Where(found => Selectors.Outside(graph, found.Place, found.Selector))
            .Select(found => (found.Place, found.Selector.Owed, Debt: _debts.GetValue(found.Selector.Owed, _ => new Debt()), Same: Same.At(graph, found.Place, found.Selector)))
            .ToList();

        // What each known place holds now, first: an edit that moved the original's shape and copied it at once makes
        // a copy of the selector as it now is.
        foreach (var (place, _, debt, same) in owed.Where(o => o.Debt.Knows(o.Place)))
        {
            debt.See(place, same);
        }

        foreach (var (place, owedBy, debt, same) in owed)
        {
            _shownDebts.Add((debt, place));
            if (debt.Knows(place))
            {
                continue;
            }

            if (debt.Like(same).Cast<SelectorPlace?>().FirstOrDefault() is { } like)
            {
                Follow(owedBy, debt, place, like);
            }
            else
            {
                debt.Waits[place] = owing;
                debt.Leaders.Remove(place); // owed anew, by this graph: no longer paid as another place
                owing.Debts.Add((owedBy, debt, place));
            }

            debt.See(place, same);
        }

        OweSnapshots(graph, owing);
        foreach (var maybe in Selectors.MayOwe(graph))
        {
            owing.ForCases |= _mayOweSeen.Add(maybe);
        }

        if (owing.Debts.Count > 0 || owing.Drawings.Count > 0 || owing.ForCases)
        {
            _owing.Add(owing);
        }
    }

    // A place holding the same selector as one the debt is known at: given what that was paid, or waiting with it for
    // the same answer (floating with it, where that answer couldn't pay), and paid then as the place that answer is of.
    private void Follow(Owed owed, Debt debt, SelectorPlace place, SelectorPlace like)
    {
        if (debt.Paid.TryGetValue(like, out var paid))
        {
            Pay(debt, place, paid);
            return;
        }

        var waits = debt.Waits[like];
        debt.Waits[place] = waits;
        debt.Leaders[place] = debt.Leaders.GetValueOrDefault(like, like);
        if (waits is { Answered: false })
        {
            waits.Debts.Add((owed, debt, place));
        }
    }

    // Another document: nothing owed to the one before is wanted.
    private void Forget()
    {
        foreach (var owing in _owing.Concat(_setAside).ToList())
        {
            Drop(owing);
        }

        _owing.Clear();
        _setAside.Clear();
        _drawings.Clear();
        _shownDrawings = [];
        _toldFilled.Clear();
        _casesPaid.Clear();
        _mayOweSeen.Clear();
    }

    // An evaluation no longer wanted: cancelled, and its debts' places no longer waiting on it, so a graph that brings
    // one back is owed anew.
    private void Drop(Owing owing)
    {
        owing.Cancel.Cancel();
        foreach (var (_, debt, place) in owing.Debts)
        {
            if (debt.Waits.TryGetValue(place, out var waits) && ReferenceEquals(waits, owing))
            {
                debt.Waits.Remove(place);
            }
        }

        // A sketch's debt waiting on it is forgotten, so a graph that brings the sketch back owes anew.
        foreach (var drawing in owing.Drawings.Where(d => d.Paid is null && ReferenceEquals(d.Waits, owing)))
        {
            // It, and every copy waiting with it.
            foreach (var (id, known) in _drawings.Where(kv => ReferenceEquals(kv.Value, drawing) || ReferenceEquals(kv.Value.Leader, drawing)).ToList())
            {
                _drawings.Remove(id);
            }
        }
    }

    // Drops each queued or set-aside evaluation whose debts no graph the state holds still carries.
    private void Abandon()
    {
        if (_owing.Count == 0 && _setAside.Count == 0)
        {
            return;
        }

        var s = State;
        var graphs = new HashSet<Graph>(ReferenceEqualityComparer.Instance) { s.Graph, s.Saved, s.ResultsOf };
        graphs.UnionWith(s.History.Undo.Select(step => step.Graph));
        graphs.UnionWith(s.History.Redo.Select(step => step.Graph));
        var held = graphs.Select(Held).ToList();
        var owingSketches = graphs.SelectMany(g => Core.Sketching.Snapshot.Owing(g).Select(k => k.Id)).ToHashSet();
        bool Needed(Owing owing) => (owing.ForCases && graphs.Contains(owing.Graph)) || owing.Debts.Any(d => d.Debt.WaitsOn(d.Place, owing) && held.Any(h => h.Contains((d.Owed, d.Place)))) ||
                                    owing.Drawings.Any(d => d.Paid is null && ReferenceEquals(d.Waits, owing) &&
                                        (owingSketches.Contains(d.Drawn.Id) || _drawings.Values.Any(c => ReferenceEquals(c.Leader, d) && owingSketches.Contains(c.Drawn.Id))));
        foreach (var owing in _owing.Concat(_setAside).Where(o => !Needed(o)).ToList())
        {
            Drop(owing);
            _owing.Remove(owing);
            _setAside.Remove(owing);
        }
    }

    private HashSet<(Owed, SelectorPlace)> Held(Graph graph) =>
        _holds.GetValue(graph, g => [.. Selectors.All(g).Where(found => Selectors.Outside(g, found.Place, found.Selector)).Select(found => (found.Selector.Owed, found.Place))]);

    // Settles the queue as far as it can be: the head paid from its evaluation once that is in, or its evaluation
    // started; what floats paid from the shown graph's finished run; then whatever was paid applied to the state.
    // Whether results were held back before is given by a caller that changed what is waited for itself.
    private void Pump(bool waited = false)
    {
        waited |= Waiting;
        Abandon();
        ForgetCaseDebts();
        while (_owing.Count > 0)
        {
            var head = _owing[0];
            if (!head.Answered && (head.Debts.Any(d => d.Debt.Pending(d.Place)) || head.Drawings.Any(d => d.Pending && ReferenceEquals(d.Waits, head)) ||
                                   (head.ForCases && !head.GivenUp)))
            {
                if (!head.Running)
                {
                    head.Running = true;
                    Settle(head);
                }

                break;
            }

            _owing.RemoveAt(0);
        }

        if (_shown is { } shown && ReferenceEquals(shown.Graph, State.Graph))
        {
            Paying(shown.Graph, shown.Selections);
            PayingCases(shown.Graph, shown.Reached, shown.Ended);
            PayingSnapshots(shown.Graph, shown.Snapshots, shown.RootDrawn);
        }

        Wait();
        if (_toFill)
        {
            _toFill = false;
            Fill();
        }
        else if (waited && !Waiting && _shown is { } settled && ReferenceEquals(settled.Graph, State.Graph))
        {
            // The shown graph has settled and nothing it holds is waited for any longer: its results, held back while
            // the answer was on its way, are shown as they are, warning where nothing is remembered.
            Dispatch(s => AxisWays.Known(Commands.WithResults(s, settled.Graph, Said(settled.Results), evaluating: false, settled.Selections), Registry), results: true);
        }

        Idled();
    }

    // An evaluation's answer: each of its debts' places still waiting on it is paid its own selection there (a place
    // that holds the same selector as one in that graph, that one's), or floats.
    private void Answer(Owing owing, Selectors.Evaluation evaluation)
    {
        owing.Answered = true;
        var payments = Selectors.Payments(owing.Graph, evaluation.Selections.GetValueOrDefault).ToDictionary(p => p.Place, p => p.Expect);
        // What a run of its own reached inside loops and functions, paid from it too: queued only where a call or a loop may
        // owe what no earlier graph did (Selectors.MayOwe).
        PayingCases(owing.Graph, evaluation.Selections.Where(p => p.Key.Way is not null).ToDictionary(p => p.Key, p => p.Value));
        foreach (var (_, debt, place) in owing.Debts)
        {
            if (!debt.Waits.TryGetValue(place, out var waits) || !ReferenceEquals(waits, owing) || debt.Paid.ContainsKey(place))
            {
                continue;
            }

            debt.Waits[place] = null;
            if (payments.TryGetValue(debt.Leaders.GetValueOrDefault(place, place), out var expect))
            {
                Pay(debt, place, expect);
            }
        }

        // Each sketch whose snapshot waits on it: paid what the evaluation gave, or floating where it gave none.
        foreach (var drawing in owing.Drawings.Where(d => d.Paid is null && ReferenceEquals(d.Waits, owing)))
        {
            drawing.Waits = null;
            if (evaluation.Snapshots.TryGetValue(drawing.Drawn.Id, out var snapshot))
            {
                (drawing.Paid, _toFill) = (snapshot, true);
            }
        }
    }

    // A sketch's snapshot in a function's body is one drawing for every call (C14, M6 of the review of 3 December 2026):
    // paid from the function's root case (Tree.RootWay), which the run works out beside the preview where it is another,
    // whichever call the maker looks at.
    private void PayingSnapshots(Graph graph, IReadOnlyDictionary<NodeId, Node> snapshots, IReadOnlyDictionary<NodeId, Node> rootDrawn)
    {
        foreach (var (sketch, snapshot) in snapshots.Where(p => Tree.FunctionOf(graph, p.Key) is null).Concat(rootDrawn))
        {
            if (_drawings.TryGetValue(sketch, out var drawing) && drawing.Floats && graph.Find(sketch) is { Node: var now } && Core.Sketching.Snapshot.Owes(now) &&
                Core.Sketching.Snapshot.Fits(drawing.Drawn, now))
            {
                (drawing.Paid, _toFill) = (snapshot, true);
            }
        }
    }

    // What every pass and call this run reached owes, paid from it (C14; the second review's MUST 2: the graph it first
    // appears in, D6), the lowest ways first, up to the most a selector keeps; and, from a run that settled, the passes beyond
    // the end of a loop that ran to its end let go from that very graph, a fill, not an edit, which the save checks as it
    // checks any graph; never what a failure, a branch not taken or an input that failed left unreached. Said as not
    // checked yet, as a call or pass made since, or come back.
    private void PayingCases(Graph graph, IReadOnlyDictionary<SelectorPlace, Value> reached, IReadOnlyDictionary<string, int>? ended = null)
    {
        var change = Selectors.CaseChanges(graph, reached, asMade: true, ended);
        foreach (var drop in change.Drops)
        {
            _casesPaid.Remove((drop.Owed, drop.Place));
        }

        if (change.Drops.Count > 0)
        {
            if (_dropping is not { } same || !ReferenceEquals(same.Graph, graph))
            {
                _dropping = new Dropping(graph, []);
            }

            _dropping.Drops.AddRange(change.Drops);
            _toFill = true;
        }

        foreach (var payment in change.Payments)
        {
            if (_casesPaid.TryAdd((payment.Owed, payment.Place), payment))
            {
                _toFill = true;
            }
        }
    }

    // The cases paid in this document, by the debt and the place with its way: given to every graph the state holds that
    // still owes them (Selectors.FilledCases), so undo and redo never bring one back owed.
    private readonly Dictionary<(Owed, SelectorPlace), Selectors.CasePayment> _casesPaid = [];

    // What a settled run let go, from the very graph it ran (and nowhere else: an undo step's graph ran with other passes).
    private sealed record Dropping(Graph Graph, List<Selectors.CaseDrop> Drops);

    private Dropping? _dropping;

    // The debts of selectors inside loops and functions any graph the state holds still has: what is paid, or was seen to
    // maybe owe, for any other is let go (a rule changed renews the debt; a document's history moves on).
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, HashSet<Owed>> _caseDebts = new();

    private void ForgetCaseDebts()
    {
        if (_casesPaid.Count == 0 && _mayOweSeen.Count == 0)
        {
            return;
        }

        var s = State;
        var held = new HashSet<Owed>(ReferenceEqualityComparer.Instance);
        foreach (var graph in new[] { s.Graph, s.Saved, s.ResultsOf }.Concat(s.History.Undo.Select(u => u.Graph)).Concat(s.History.Redo.Select(r => r.Graph))
                     .Distinct(ReferenceEqualityComparer.Instance).Cast<Graph>())
        {
            held.UnionWith(_caseDebts.GetValue(graph, g => [.. Selectors.All(g).Where(f => f.Selector.Steps is not null && Ways.Container(g, f.Place.Node) is not null)
                                                                                .Select(f => f.Selector.Owed)]));
        }

        foreach (var key in _casesPaid.Keys.Where(k => !held.Contains(k.Item1)).ToList())
        {
            _casesPaid.Remove(key);
        }

        _mayOweSeen.RemoveWhere(m => !held.Contains(m.Item1));
    }

    private void Pay(Debt debt, SelectorPlace place, Core.Selection.Expectation expect)
    {
        debt.Paid[place] = expect;
        _toFill = true;
    }

    // What floats, paid from a shown run that has finished: each debt the graph holds whose own graph couldn't pay it,
    // where the run gave a good selection for it. A function's body only where the run previewed it with its reference
    // case (D6; Selectors.Evaluated's choice), so that which call the maker is looking at never decides.
    private void Paying(Graph graph, IReadOnlyDictionary<SelectorPlace, Value> selections)
    {
        foreach (var (place, owed, expect) in Selectors.Payments(graph, selections.GetValueOrDefault))
        {
            if (_debts.TryGetValue(owed, out var debt) && debt.Floats(place))
            {
                Pay(debt, place, expect);
            }
        }
    }

    // Evaluates a queued graph whole, off the UI thread, and comes back with what it gave. Never cancelled by an edit:
    // that is the point of it. Cancelled only when it is no longer wanted (another document, or no graph holds its
    // debts).
    private void Settle(Owing owing)
    {
        // Not awaited, and needn't be: it catches everything it meets and posts its answer, failure included, to the UI
        // thread, where the store's boundary says any fault in what follows (C23).
        _ = Task.Run(async () =>
        {
            Selectors.Evaluation? evaluation = null;
            Exception? failure = null;
            try
            {
                evaluation = await Selectors.Evaluated(owing.Graph, _evaluator, owing.Cancel.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (owing.Cancel.IsCancellationRequested)
            {
                return; // dropped: nothing waits for it
            }
            catch (Exception e)
            {
                // The evaluator itself failed: that says nothing of what this graph's selectors select, so nothing is
                // paid and nothing floats (see the notes above). The run that shows results is of another graph, which
                // may well succeed, so the failure is kept here, to be said where the debts are.
                failure = e;
            }

            _post(() =>
            {
                if (owing.Cancel.IsCancellationRequested)
                {
                    return;
                }

                // Whether results were held back is asked before the answer, which may end the wait. A failure is to be
                // said on results already shown, too (patience out), so they are shown again.
                var waited = Waiting || failure is not null;
                if (failure is not null)
                {
                    (owing.Answered, owing.Failure) = (true, failure);
                }
                else
                {
                    Answer(owing, evaluation!);
                }

                _setAside.Remove(owing);
                Pump(waited);
            });
        });
    }

    // Once the shown graph has settled, the evaluation it waits on is given Patience to answer, and no more.
    private void Wait()
    {
        var head = _owing.Count > 0 && _owing[0] is { Running: true, Answered: false } running ? running : null;
        if (head is null || !_finished)
        {
            if (head is null)
            {
                (_patience, _patient) = (Stop(_patience), null);
            }

            return;
        }

        if (!ReferenceEquals(_patient, head))
        {
            Stop(_patience);
            _patient = head;
            _patience = _time.CreateTimer(_ => _post(() => GiveUp(head)), null, Patience, Timeout.InfiniteTimeSpan);
        }
    }

    private static ITimer? Stop(ITimer? timer)
    {
        timer?.Dispose();
        return null;
    }

    // Patience is out: the evaluation is set aside, still running and still the one to pay its debts, but waited for
    // no longer (see the notes above).
    private void GiveUp(Owing owing)
    {
        if (!ReferenceEquals(_patient, owing))
        {
            return;
        }

        (_patience, _patient) = (Stop(_patience), null);
        if (owing.Answered || !_owing.Remove(owing))
        {
            return;
        }

        var waited = Waiting;
        owing.GivenUp = true;
        _setAside.Add(owing);
        Pump(waited);
    }

    // What was paid, given to every graph the state holds. Where the shown graph is one of them it is worked out
    // again, which costs next to nothing (a selection is cached by its shape and its rule, and neither changed) and
    // brings back the nodes that were held back, now with nothing to warn of.
    private void Fill()
    {
        var before = State;
        var after = Selectors.Filled(before, Paid);
        _dropping = null; // let go from the graph it ran, once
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

        // The sketches the shown graph now holds filled that it held owing: said once, naming each (D11, C20).
        var filled = Core.Sketching.Snapshot.Owing(before.Graph).Select(k => k.Id)
            .Where(id => after.Graph.Find(id) is { Node: var now } && !Core.Sketching.Snapshot.Owes(now) && _toldFilled.Add(id))
            .Select(id => Telling.Name(after.Graph, id)).ToList();

        // Still stale where the results it starts from were (a preview being worked out when the fill came).
        after = Commands.WithResults(after, after.Graph, Withheld(after.Results), evaluating: true, stale: before.Stale);
        State = after;
        Evaluate(after.Graph, after.Editing, after.PreviewWith, after.Results, after.Selections, stale: before.Stale);
        Changed?.Invoke(before, after);
        if (filled.Count > 0)
        {
            Noticed?.Invoke(SnapshotsFilled(filled));
        }
    }

    // No warning while the answer is on its way: while the shown graph holds a debt whose own graph's evaluation is
    // still waited for, a node whose result warns that a selector remembers nothing is shown as being worked out, like
    // any stale result. Once that has answered (or patience is out), what still remembers nothing says so.
    private bool Waiting => _shownDebts.Any(d => d.Debt.Pending(d.Place)) || _shownDrawings.Any(d => d.Pending);

    // Whether the shown graph holds anything owed at all: while its run is still going, a debt that floats may yet be
    // paid by it, so that is held back too.
    private bool Owes => _shownDebts.Any(d => !d.Debt.Paid.ContainsKey(d.Place)) || _shownDrawings.Any(d => d.Given is null);

    private static IReadOnlyDictionary<NodeId, Value> Withheld(IReadOnlyDictionary<NodeId, Value> results) =>
        results.Any(r => NotRemembered(r.Value))
            ? results.Where(r => !NotRemembered(r.Value)).ToDictionary(r => r.Key, r => r.Value)
            : results;

    // Results with the failure of each evaluation owed to the shown graph's debts that failed said on the node that
    // holds the debt, as the evaluator's own failures are said: so a fault in Swarf is reported, not lost.
    private IReadOnlyDictionary<NodeId, Value> Said(IReadOnlyDictionary<NodeId, Value> results)
    {
        Dictionary<NodeId, Value>? said = null;
        foreach (var (debt, place) in _shownDebts)
        {
            if (debt.Failed(place) is { } failure && results.TryGetValue(place.Node, out var value) && !value.Warnings.Any(w => w.Code == EvaluatorFailed))
            {
                said ??= new Dictionary<NodeId, Value>(results);
                said[place.Node] = value with
                {
                    Warnings = [.. value.Warnings, new Notice(EvaluatorFailed, "Swarf couldn't work out what this selected in the graph it was made in, so nothing is remembered.")
                    {
                        Try = "This is a fault in Swarf: please report it, with the file. Then check the selection, and remember it.",
                        Detail = InWords.NotKerfs(failure.Message),
                    }],
                };
            }
        }

        foreach (var drawing in _shownDrawings)
        {
            if (drawing.Failed is { } failure && results.TryGetValue(drawing.Drawn.Id, out var value) && !value.Warnings.Any(w => w.Code == EvaluatorFailed))
            {
                said ??= new Dictionary<NodeId, Value>(results);
                said[drawing.Drawn.Id] = value with
                {
                    Warnings = [.. value.Warnings, new Notice(EvaluatorFailed, "Swarf couldn't work this sketch out in the graph it was owed by, so where its model edges are isn't remembered.")
                    {
                        Try = "This is a fault in Swarf: please report it, with the file. Then open the sketch and draw, add or delete something, which stores where its model edges are.",
                        Detail = InWords.NotKerfs(failure.Message),
                    }],
                };
            }
        }

        return said ?? results;
    }

    private const string EvaluatorFailed = Core.Values.FaultCodes.EvaluatorFailed;

    /// <summary>What a function's body says previewed with a call the graph's run doesn't reach (C14).</summary>
    public const string CallNotReached = "swarf.call-not-reached";

    private static bool NotRemembered(Value value) => value.Warnings.Any(w => w.Code is BuiltIn.NotRemembered or Core.Sketching.Snapshot.NotRemembered);

    // The last results a finished run gave for the shown graph, whole, with how its functions were previewed: what is
    // shown once nothing is held back, and what pays what floats.
    private (Graph Graph, IReadOnlyDictionary<NodeId, Value> Results, IReadOnlyDictionary<SelectorPlace, Value> Selections, string? Editing, NodeId? PreviewWith,
             IReadOnlyDictionary<NodeId, Node> Snapshots, IReadOnlyDictionary<SelectorPlace, Value> Reached, IReadOnlyDictionary<string, string> Instances,
             IReadOnlyDictionary<NodeId, Node> RootDrawn, IReadOnlyDictionary<string, int> Ended)? _shown;

    // Idle: the run that shows results has finished, and nothing is waited for (a queued evaluation; not one set aside).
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

    /// <summary>
    /// Whether a state is an edit of the one before, which the store checks leaves a graph that saves: its graph changed
    /// and the graph before is its last undo step (or, for a node added with picks made before it, the one before that);
    /// or it is a choice's later change, replacing the choice's own one undo step.
    /// </summary>
    public static bool IsEdit(AppState before, AppState after) =>
        !ReferenceEquals(before.Graph, after.Graph) &&
        ((after.History.Undo.Count > 0 && ReferenceEquals(after.History.Undo[^1].Graph, before.Graph)) ||
         // A node added with picks made before it, their rule found as it is added (Choose.Added), is two steps in one
         // command: the add's, then the choice's.
         (after.History.Undo.Count > 1 && ReferenceEquals(after.History.Undo[^2].Graph, before.Graph)) ||
         // A later change while choosing in the view replaces the choice's one undo step rather than pushing another
         // (Choose.Rule): an edit all the same. Only that: a fill (Selectors.Filled) leaves the history as it was too,
         // but never the choice, and changes more than the choosing node's selector.
         (ReferenceEquals(after.History.Undo, before.History.Undo) && Choose.Replaces(before, after)));

    /// <summary>
    /// Watches work of the store's own that nothing awaits (the cancelling of the run before an edit): a fault in it is
    /// thrown again through <paramref name="post"/>, which for the store is its own boundary, so it is said as a fault in
    /// Swarf (<see cref="Faulted"/>), or thrown in a strict store, as loud as it was when the work was done in place. Left
    /// alone, it would be met only when the task was collected, or never. Cancellation is not a fault.
    /// </summary>
    public static void Watch(Task task, Action<Action> post)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(post);
        _ = task.ContinueWith(done =>
        {
            var e = done.Exception!.InnerExceptions.Count == 1 ? done.Exception.InnerExceptions[0] : done.Exception;
            post(() => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(e));
        }, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    // Stale: the results it starts from are those of before the change it works out (another preview), so what it
    // publishes is stale until it has finished (AppState.Stale).
    private void Evaluate(Graph graph, string? editing, NodeId? previewWith, IReadOnlyDictionary<NodeId, Value>? start,
                          IReadOnlyDictionary<SelectorPlace, Value>? startSelections, bool stale = false)
    {
        // The run before is cancelled at once (what it would publish is dropped, by its token), but what it was waiting on
        // unwinds on the thread pool, not here: cancelled here, every node still waiting in a large graph unwound on the
        // thread that made the edit, before the edit was shown. A fault in that unwinding is said as the store says its own.
        // Its work is let be until the new run has asked for what it wants of it (Evaluator.Handover), so an edit elsewhere
        // neither stops a slow step nor begins another copy of it.
        var handover = _evaluator.Handover();
        if (_run?.CancelAsync() is { } cancelling)
        {
            Watch(cancelling, _post);
        }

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
        // The snapshot each sketch that owes one gave in this run (as worked out for the graph's own results, and for a
        // function's body previewed with its reference case): what pays a sketch's snapshot that floats.
        var snapshots = new Dictionary<NodeId, Node>();
        // What this run reached inside loops and functions, by way: what it pays (C14), never what an earlier run left here;
        // the instance of each block the maker sees; and each function's root case, which pays a snapshot in its body.
        var reached = new Dictionary<SelectorPlace, Value>();
        var instances = new Dictionary<string, string>(StringComparer.Ordinal);
        var rootDrawn = new Dictionary<NodeId, Node>();
        var passes = new Dictionary<NodeId, int>();
        var ends = new Dictionary<string, int>(StringComparer.Ordinal);
        var showing = State.Showing;
        var gate = new object();
        // One partial publish waiting at a time: it takes the results as they are when it runs, so results that come faster
        // than the UI thread shows them are shown together, never each one copied and shown in turn (a sketch of two
        // thousand curves reports each of its nodes, and the views were drawn again thousands of times as it was worked
        // out: the review of Make editable, 23 November 2026). The last, finished, is always published.
        var waitingToPublish = 0;
        void Publish(bool finished)
        {
            if (!finished && Interlocked.Exchange(ref waitingToPublish, 1) == 1)
            {
                return;
            }

            _post(() =>
            {
                if (!finished)
                {
                    Interlocked.Exchange(ref waitingToPublish, 0);
                }

                if (run.IsCancellationRequested)
                {
                    return;
                }

                Dictionary<NodeId, Value> copy;
                Dictionary<SelectorPlace, Value> selected;
                Dictionary<NodeId, Node> drawn;
                Dictionary<SelectorPlace, Value> got;
                Dictionary<string, string> shownNow;
                Dictionary<NodeId, int> counted;
                Dictionary<string, int> ended;
                Dictionary<NodeId, Node> rooted;
                lock (gate)
                {
                    copy = new Dictionary<NodeId, Value>(results);
                    selected = new Dictionary<SelectorPlace, Value>(selections);
                    drawn = new Dictionary<NodeId, Node>(snapshots);
                    got = finished ? new Dictionary<SelectorPlace, Value>(reached) : [];
                    if (finished)
                    {
                        foreach (var (place, value) in reached)
                        {
                            selected[place] = value;
                        }
                    }

                    shownNow = new Dictionary<string, string>(instances, StringComparer.Ordinal);
                    counted = new Dictionary<NodeId, int>(passes);
                    ended = new Dictionary<string, int>(ends, StringComparer.Ordinal);
                    rooted = new Dictionary<NodeId, Node>(rootDrawn);
                }

                // Finished, it pays what floats and it selects well (and then is worked out again, filled).
                var paying = false;
                if (finished)
                {
                    (_finished, _shown) = (true, (graph, copy, selected, editing, previewWith, drawn, got, shownNow, rooted, ended));
                    Paying(graph, selected);
                    PayingCases(graph, got, ended);
                    PayingSnapshots(graph, drawn, rooted);
                    paying = _toFill;
                }

                // While the shown graph waits to be paid, or owes anything and is still being worked out, it hasn't
                // settled: what would warn that nothing is remembered is held back.
                var waiting = Waiting || paying || (!finished && Owes);
                // The way of an edge given for an axis before it was known, written in as soon as it is: the graph is then worked out again.
                Dispatch(s => AxisWays.Known(Commands.WithResults(s, graph, Said(waiting ? Withheld(copy) : copy), evaluating: !finished || waiting, selected, stale: stale && !finished,
                                                                  shown: shownNow, passes: counted), Registry), results: true);
                if (finished)
                {
                    Pump(); // what was paid, given; the wait for what is owed, timed from now; and idle, if so
                }
            });
        }

        // Not awaited, and needn't be: a failure of the evaluator is caught and said on every node, and what it gives is
        // posted to the UI thread, under the store's boundary (C23).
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
                        // Each instance's own kept apart until the run finishes (a loop of thousands of passes would
                        // otherwise be copied at every partial publish), and what the maker sees where it is written now.
                        if (r.Place.Way is null)
                        {
                            selections[r.Place] = r.Value;
                        }
                        else
                        {
                            reached[r.Place] = r.Value;
                            if (r.Shown)
                            {
                                selections[r.Place.Written] = r.Value;
                            }
                        }
                    }
                }

                void OnPasses(NodeId loop, int count)
                {
                    lock (gate)
                    {
                        passes[loop] = count;
                    }
                }

                void OnEnded(string loop, int count)
                {
                    lock (gate)
                    {
                        ends[loop] = count;
                    }
                }

                void OnShown(string way)
                {
                    lock (gate)
                    {
                        if (Ways.ContainerOf(graph, way) is { } container)
                        {
                            instances[container] = way;
                        }
                    }
                }

                void OnSnapshot(SnapshotResult r)
                {
                    lock (gate)
                    {
                        snapshots[r.Sketch] = r.Snapshot;
                    }
                }

                // The graph first, noting each call's inputs by way, every pass and call reached checked against its own case
                // (C14); then a preview of each function's body (C8), so its nodes show results while it is edited: with the
                // instance chosen, else the first call reached, else the defaults, checked against what that instance
                // remembers. Node ids are unique across the graph, so the results merge.
                var calls = new System.Collections.Concurrent.ConcurrentDictionary<string, CallInputs>(StringComparer.Ordinal);
                var evaluating = _evaluator.Evaluate(graph, run.Token, OnResult, c => calls[c.Way] = c, OnSelection, OnSnapshot, OnShown, showing, OnPasses, OnEnded);
                if (!evaluating.IsCompleted)
                {
                    handover.Dispose(); // it has asked for all it can for now; else the previews ask at once, below
                }

                var graphResults = await evaluating.ConfigureAwait(false);
                var previews = graph.Functions.Select(async f =>
                {
                    // A sketch in its body owing its snapshot is paid from the root case, worked out here for its drawings alone
                    // (served from the cache where it is also the one previewed).
                    if (Tree.RootWay(graph, f, calls.Values) is { } root && new Graph(f.Body).AllNodes().Any(Core.Sketching.Snapshot.Owes))
                    {
                        var rootInputs = calls.TryGetValue(root, out var reachedRoot) ? reachedRoot.Inputs : null;
                        await _evaluator.Preview(graph, f, rootInputs, run.Token, null, null, r =>
                        {
                            lock (gate)
                            {
                                rootDrawn[r.Sketch] = r.Snapshot;
                            }
                        }, rootInputs is null ? null : root).ConfigureAwait(false);
                    }

                    var choice = Tree.PreviewWay(graph, f.Id, f.Id == editing ? previewWith : null, calls.Values, showing);
                    if (choice.Unreached is { } unreached)
                    {
                        // A call the graph's run doesn't reach has nothing to show: said on its body's nodes, never shown with
                        // the defaults under its name (C14; the second review of F7).
                        var name = graph.Find(unreached)?.Node.Name ?? Tree.Label(graph, unreached);
                        var none = new ErrorValue(CallNotReached,
                            $"{name} isn't reached by the graph's run (it sits in a branch not taken, or a loop that runs no passes), so its body has nothing to show for it.")
                        {
                            Try = $"Preview {f.Name} with another call, or with its defaults.",
                        };
                        // Nothing of its body is shown: no instance is (so Remember remembers nothing from an earlier preview).
                        lock (gate)
                        {
                            instances[f.Id] = "";
                        }

                        var unshown = new Graph(f.Body).AllNodes().ToDictionary(n => n.Id, _ => (Value)none);
                        foreach (var (id, value) in unshown)
                        {
                            OnResult(new NodeResult(id, value, false, TimeSpan.Zero));
                        }

                        return (IReadOnlyDictionary<NodeId, Value>)unshown;
                    }

                    var given = choice.Way is { } way && calls.TryGetValue(way, out var inputs) ? inputs.Inputs : null;
                    return await _evaluator.Preview(graph, f, given, run.Token, OnResult, OnSelection, OnSnapshot, choice.Way, OnShown, showing, OnPasses, OnEnded).ConfigureAwait(false);
                }).ToList();
                handover.Dispose();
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
                // Loud: the evaluator itself failed, so every node says so rather than showing nothing. Every node, and
                // no selection kept: a run that began from another preview's results (stale) would otherwise leave
                // them standing as if they were this graph's, once it is said to be finished.
                lock (gate)
                {
                    selections.Clear();
                    snapshots.Clear();
                    foreach (var node in graph.AllNodes().Concat(graph.Functions.SelectMany(f => new Graph(f.Body).AllNodes())))
                    {
                        results[node.Id] = new ErrorValue(EvaluatorFailed, "Swarf couldn't work this out.")
                        {
                            Try = "This is a fault in Swarf: please report it, with the file.",
                            Detail = InWords.NotKerfs(e.Message),
                        };
                    }
                }

                // Said before the results are published as finished, which may finish Idle: whoever waits on Idle (an
                // assistant's call) must find the fault already raised when it does.
                // A node begun inside a scope it would inherit, which only the tests' guard throws: a strict store (the
                // tests') throws it on where the store's work is carried out, so it lands on the test that caused it and no
                // test that expects an error on the nodes passes with it. Never so in the app, whose guard never throws.
                if (Strict && e is InheritedScopeException inherited)
                {
                    _post(() => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(inherited));
                    Publish(finished: true);
                    return;
                }

                // And said as the fault it is, through the fault boundary (C23), where it is logged with its stack: a fault
                // in Swarf's own code (a sketch's solve, say) is never only a value on the nodes. Where nothing listens, the
                // nodes still say it.
                if (Faulted is { } faulted)
                {
                    _post(() => faulted(new SwarfFault(e, FaultDuring.Results, _time.GetUtcNow())));
                }

                Publish(finished: true);
            }
            finally
            {
                handover.Dispose(); // cancelled or failed before it had asked for anything: never left open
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

/// <summary>Whether what a loft did is there to be shown (<see cref="AppStore.Read"/>).</summary>
public enum LoftReading
{
    /// <summary>Worked out.</summary>
    Ready,

    /// <summary>Being worked out: said so, and shown when it lands.</summary>
    Working,

    /// <summary>Given up, as the app would have stood still too long over it.</summary>
    TooMuch,
}
