using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.State;

/// <summary>Whether a problem is a failure or a warning.</summary>
public enum ProblemKind
{
    Error,
    Warning,

    /// <summary>Something to look at that is not known to be wrong (<see cref="Notice.Note"/>): never counted as a warning.</summary>
    Note,
}

/// <summary>
/// One problem in the model (D17 of docs/format-4.md): a node's own failure, or one of its warnings, with what to try,
/// where, Kerf's words, and for a failure the nodes that wait on it: those not run because of it, and those (a loop, an
/// if, a group, a function's call) that failed only because a node inside them did.
/// </summary>
public sealed record Problem(NodeId Node, ProblemKind Kind, string Code, string Message)
{
    public string? Try { get; init; }
    public IReadOnlyList<Place> Where { get; init; } = [];
    public string? Detail { get; init; }

    /// <summary>Whether Kerf's words number a fillet's edges among those it was given (<see cref="ErrorValue.DetailCountsGiven"/>).</summary>
    public bool DetailCountsGiven { get; init; }

    /// <summary>How many times a warning was raised.</summary>
    public int Count { get; init; } = 1;

    /// <summary>Whether a warning is as serious as an error (<see cref="Notice.Grave"/>): shown as an error is, though the node
    /// kept its result.</summary>
    public bool Grave { get; init; }

    /// <summary>Whether it is shown as an error is: an error, or a grave warning.</summary>
    public bool Serious => Kind == ProblemKind.Error || Grave;

    /// <summary>Whether it is a fault, Swarf's own or a bug in Kerf, to be reported (<see cref="Core.Values.FaultCodes"/>):
    /// never a refusal, nor a "not run".</summary>
    public bool Fault { get; init; }

    /// <summary>The nodes waiting on this failure, in reading order: not run, or failed because a node inside them did. For a
    /// warning raised to travel (<see cref="Notice.RaisedAt"/>), the nodes that carry it: made from what it was raised at.</summary>
    public IReadOnlyList<NodeId> Waiting { get; init; } = [];

    /// <summary>For a warning raised to travel, the node it was raised at (<see cref="Notice.RaisedAt"/>).</summary>
    public NodeId? From { get; init; }

    /// <summary>A warning's words as first said, before any name of where it came from was put before them
    /// (<see cref="Notice.Own"/>), so a carried warning is matched with the one raised by them, never by reading the message.</summary>
    public string? Own { get; init; }

    /// <summary>A warning's code as first said, where a carried form says it under another (<see cref="Notice.OwnCode"/>):
    /// matched with <see cref="Own"/>.</summary>
    public string? OwnCode { get; init; }

    /// <summary>For a warning raised inside a loop or a function, the instance it was raised in, its passes taken out
    /// (<see cref="Notice.RaisedIn"/>).</summary>
    public string? In { get; init; }

    /// <summary>For a warning raised in a function's body, each call it was raised in (<see cref="In"/>), where more than
    /// one: one line for them all, "in 25 calls", opened to list each (C14). For a note on a call's or a loop's node, each
    /// instance not checked yet.</summary>
    public IReadOnlyList<string> Instances { get; init; } = [];

    /// <summary>The instance it speaks of (a way, passes and all, <see cref="Notice.Way"/>): where the problems list takes
    /// the maker to see it, and what Remember there remembers.</summary>
    public string? Way { get; init; }

    /// <summary>A "not run" whose failure can't be found (a cause the graph no longer has): listed on its own rather than
    /// hidden, since something is wrong and nothing else says so.</summary>
    public bool Orphan { get; init; }
}

/// <summary>Every problem in the model, root causes first, and what <c>check</c> says beside them.</summary>
/// <param name="Items">Errors first, each a root cause with what waits on it; then warnings; each in reading order.</param>
/// <param name="Working">Whether some nodes are still being worked out, so more may come.</param>
/// <param name="Result">What the graph's result is, as <c>check</c> says it ("a solid, 8,000 mm³"); null with no nodes.</param>
/// <param name="Marked">How many nodes are an assistant's, not yet looked over (C21).</param>
public sealed record ProblemList(IReadOnlyList<Problem> Items, bool Working, string? Result, int Marked)
{
    public static ProblemList None { get; } = new([], false, null, 0);

    /// <summary>The node whose result <see cref="Result"/> is: the graph's result (<see cref="GraphResult"/>).</summary>
    public NodeId? ResultNode { get; init; }

    /// <summary>The model, as an export takes it with nothing selected (<see cref="ModelTaken"/>: its end, as the view shows
    /// it), where it isn't the graph's result; null where it is.</summary>
    public NodeId? Model { get; init; }

    /// <summary>What <see cref="Model"/> is, as <see cref="Result"/> says the graph's result; null where there is none.</summary>
    public string? ModelResult { get; init; }

    /// <summary>Which node was taken as the model, where it isn't the graph's result (<see cref="ModelTaken.Said"/>): said
    /// after the graph's result, as <c>check</c> says it.</summary>
    public Notice? Taken { get; init; }

    /// <summary>The nodes suppressed (D2, "Suppress"), in the graph's order: never a problem, but always said, beside
    /// the problems, so a model with steps off is never taken for the whole of it.</summary>
    public IReadOnlyList<NodeId> Suppressed { get; init; } = [];

    /// <summary>The nodes off with a suppressed one, in the graph's order.</summary>
    public IReadOnlyList<NodeId> OffWith { get; init; } = [];

    /// <summary>"2 nodes suppressed, 3 off with them", "1 node suppressed"; null when none is.</summary>
    public string? Off => Suppressed.Count == 0 ? null
        : $"{Plural(Suppressed.Count, "node")} suppressed" + (OffWith.Count == 0 ? "" : $", {OffWith.Count} off with {(Suppressed.Count == 1 ? "it" : "them")}");

    public int Errors => Items.Count(p => p.Kind == ProblemKind.Error);

    /// <summary>How many warnings are as serious as an error (<see cref="Problem.Grave"/>), shown as errors are.</summary>
    public int Grave => Items.Count(p => p.Grave);
    public int Warnings => Items.Count(p => p.Kind == ProblemKind.Warning);

    /// <summary>How many notes: what was remembered as a call or a pass was made and not yet looked at (C14). Never counted
    /// as warnings.</summary>
    public int Notes => Items.Count(p => p.Kind == ProblemKind.Note);

    /// <summary>"2 errors and 1 warning", "1 warning", "no problems"; and how many warnings are as serious as an error,
    /// said of the warnings alone, so it can't be read of the errors: "2 errors, and 1 warning as serious as an error",
    /// "3 warnings (1 as serious as an error)".</summary>
    public string Counted
    {
        get
        {
            var warned = Grave == 0 ? Plural(Warnings, "warning")
                : Grave == Warnings ? $"{Plural(Warnings, "warning")} as serious as an error"
                : $"{Plural(Warnings, "warning")} ({Grave} as serious as an error)";
            return (Errors, Warnings) switch
            {
                (0, 0) => "no problems",
                (var e, 0) => Plural(e, "error"),
                (0, _) => warned,
                (var e, _) => Grave == 0 ? $"{Plural(e, "error")} and {warned}" : $"{Plural(e, "error")}, and {warned}",
            };
        }
    }

    private static string Plural(int n, string what) => n == 1 ? $"1 {what}" : $"{n} {what}s";
}

/// <summary>
/// The model's problems as one list (the roadmap's "Legible failure"): every error and warning, with the root cause of
/// each failure first and the nodes waiting on it under it, so one failure reads as one problem however many nodes it
/// stops. It reads only the results of the graph as it is now (<see cref="AppState.ResultOf"/>), so a problem that has
/// been fixed is gone from it at once, and one still being worked out isn't in it yet. It covers what the assistants'
/// <c>check</c> covers: the graph's nodes and its functions' previews.
/// </summary>
public static class Problems
{
    /// <summary>The model's problems now.</summary>
    public static ProblemList Of(AppState s)
    {
        var nodes = Tree.AllNodes(s.Graph);
        var errors = new List<Problem>();
        var warnings = new List<Problem>();
        var waiting = new Dictionary<NodeId, List<NodeId>>();
        var orphans = new List<Problem>();
        var working = s.Evaluating;
        foreach (var node in nodes)
        {
            var value = s.ResultOf(node.Id);
            switch (value)
            {
                case null:
                    working = true;
                    break;
                case ErrorValue { Code: "swarf.not-taken" }:
                    break;
                case ErrorValue when RootOf(s, node.Id) is { } root && root != node.Id:
                    // Not run, or failed only because a node inside it did: under the failure that is its root.
                    (waiting.TryGetValue(root, out var list) ? list : waiting[root] = []).Add(node.Id);
                    break;
                case ErrorValue { IsNotRun: true } e:
                    // Waiting on a failure that can't be found: said, never hidden.
                    orphans.Add(new Problem(node.Id, ProblemKind.Error, e.Code, e.Message)
                    {
                        Try = "Its input failed, but the failure can't be found: change the input, or select the node before it.", Orphan = true,
                    });
                    break;
                case ErrorValue e:
                    errors.Add(new Problem(node.Id, ProblemKind.Error, e.Code, e.Message)
                    {
                        Try = e.Try, Where = e.Where, Detail = e.Detail, DetailCountsGiven = e.DetailCountsGiven, Fault = Core.Values.FaultCodes.Of(e),
                    });
                    warnings.AddRange(Warned(node.Id, e)); // what Kerf warned before it failed
                    break;
                default:
                    warnings.AddRange(Warned(node.Id, value));
                    break;
            }
        }

        // Nodes waiting on a root that isn't listed (worked out after them, or since gone) are listed on their own, so
        // nothing that failed is hidden behind a failure the list doesn't show.
        var listed = errors.Select(p => p.Node).ToHashSet();
        foreach (var stuck in waiting.Where(p => !listed.Contains(p.Key)).Select(p => p.Value))
        {
            orphans.AddRange(stuck.Select(id => s.ResultOf(id) is ErrorValue e
                ? new Problem(id, ProblemKind.Error, e.Code, e.Message) { Try = e.Try, Where = e.Where, Detail = e.Detail, Orphan = e.IsNotRun, Fault = Core.Values.FaultCodes.Of(e) }
                : null).OfType<Problem>());
        }

        var items = errors.Select(p => waiting.TryGetValue(p.Node, out var w) ? p with { Waiting = w } : p)
                          .Concat(orphans).Concat(Travelled(s, warnings)).ToList();
        Unshown(s, items);
        // As check says it: the last node's value, or that it failed or didn't run; passing over the nodes that are off,
        // as the model does (D2, "Suppress").
        var last = GraphResult.Of(s);
        string? Said(Node node) => OffValue.Shown(s.ResultOf(node.Id)) switch
        {
            null when s.ResultOf(node.Id) is OffValue => "nothing: every node is off",
            null => null,
            ErrorValue { Code: "swarf.not-run" or "swarf.not-taken" } e => e.Message,
            ErrorValue e => $"a failure: {e.Message}",
            var v => s.Graph.Settings.Show(v),
        };
        // The model an export takes with nothing selected, its end as the view shows it, where that isn't the last: said too.
        var model = ModelTaken.Of(s);
        var taken = model is null ? null : ModelTaken.Said(s, model.Id);
        return new ProblemList(items, working, last is null ? null : Said(last), Marks.Marked(s.Graph).Count)
        {
            ResultNode = last?.Id,
            Model = taken is null ? null : model?.Id, ModelResult = taken is null || model is null ? null : Said(model), Taken = taken,
            Suppressed = Suppressing.Suppressed(s.Graph), OffWith = Suppressing.OffWith(s.Graph),
        };
    }

    private static IEnumerable<Problem> Warned(NodeId node, Value value) =>
        value.Warnings.Select(w => new Problem(node, w.Note ? ProblemKind.Note : ProblemKind.Warning, w.Code, w.Message)
        {
            Try = w.Try, Where = w.Where, Detail = w.Detail, Count = w.Count, From = w.RaisedAt, Own = w.Own ?? w.Message, OwnCode = w.OwnCode ?? w.Code, Grave = w.Grave,
            Fault = Core.Values.FaultCodes.Of(w),
            In = w.RaisedIn, Way = w.Way, Instances = w.Instances,
        });

    // A warning raised to travel (a model edge's changed selection: Notice.RaisedAt) is said once, where it was raised, with
    // the nodes carrying it under it, as a failure is with what waits on it (C24). Where the node it was raised at doesn't
    // say it (worked out since, or gone), each carrying it says it: never hidden.
    private static IEnumerable<Problem> Travelled(AppState s, List<Problem> warnings)
    {
        bool Raised(Problem p) => p.From is { } from && from == p.Node;
        // Raised inside a loop or a function, a warning is matched by where and in which instance (C14); anywhere else by
        // its own words too, as two raised at one step in different words are two.
        bool Same(Problem root, Problem p) => root.From == p.From && root.OwnCode == p.OwnCode && (p.In is null ? p.Own == root.Own : p.In == root.In);
        Problem? RootOf(Problem p) => warnings.FirstOrDefault(r => Raised(r) && Same(r, p));
        var carried = warnings.Where(p => p.From is not null && !Raised(p) && RootOf(p) is not null).ToList();

        // Raised in a function's body for a call not previewed (its node's row shows the previewed call's): one line at the
        // body node for each thing said, for every call it was said in, "in 25 calls", never a line a call (the second
        // review of 3 December 2026); the body node's own row joins it where it says the same.
        var unrooted = warnings.Where(p => p.From is { } from && !Raised(p) && p.In is not null && RootOf(p) is null && s.Graph.Find(from) is not null)
            .GroupBy(p => (p.From!.Value, p.OwnCode)).ToList();
        var joined = new HashSet<Problem>(ReferenceEqualityComparer.Instance);
        var made = new List<Problem>();
        foreach (var group in unrooted)
        {
            var own = warnings.FirstOrDefault(r => Raised(r) && r.From == group.Key.Value && r.OwnCode == group.Key.OwnCode);
            var instances = group.Select(p => p.In!).Concat(own?.In is { } i ? [i] : []).Distinct(StringComparer.Ordinal)
                .OrderBy(w => w, Core.Selection.CaseMap.WayOrder.Instance).ToList();
            var first = group.First();
            var waiting = carried.Where(c => own is not null && RootOf(c) == own).Select(c => c.Node).Concat(group.Select(p => p.Node)).Distinct().ToList();
            var line = (own ?? new Problem(group.Key.Value, ProblemKind.Warning, first.OwnCode ?? first.Code, first.Own ?? first.Message)
            {
                From = group.Key.Value, Own = first.Own, OwnCode = first.OwnCode, In = first.In, Grave = first.Grave, Way = first.Way, Fault = first.Fault,
            }) with
            {
                Instances = instances,
                Message = (own?.Message ?? first.Own ?? first.Message) + (instances.Count > 1 ? $" (in {instances.Count} calls)"
                    : first.Way is { } way ? $" ({Ways.Named(s.Graph, way)})" : ""),
                Waiting = waiting,
            };
            if (own is not null)
            {
                joined.Add(own);
            }

            made.Add(line);
            foreach (var p in group)
            {
                joined.Add(p);
            }
        }

        foreach (var p in warnings)
        {
            if (carried.Contains(p) || joined.Contains(p))
            {
                if (made.FirstOrDefault(m => ReferenceEquals(warnings.FirstOrDefault(r => Raised(r) && r.From == m.From && r.OwnCode == m.OwnCode), p)) is { } replaced)
                {
                    yield return replaced;
                    made.Remove(replaced);
                }

                continue;
            }

            yield return Raised(p) ? p with { Waiting = [.. carried.Where(c => RootOf(c) == p).Select(c => c.Node).Distinct()] } : p;
        }

        foreach (var line in made)
        {
            yield return line;
        }
    }

    /// <summary>
    /// Every instance of a loop's or a function's body that says its selection changed, or can't be checked, though it isn't
    /// the one shown (C14, the code review's MUST 1): a pass not shown, a call not previewed, and nothing made from it that
    /// the maker sees. Each is said, folded with what is already listed of that node and code into one line, "(in 3
    /// passes)", which opens the first and lists each; never left to a pass the maker happens to look at.
    /// </summary>
    private static void Unshown(AppState s, List<Problem> items)
    {
        if (!ReferenceEquals(s.ResultsOf, s.Graph))
        {
            return;
        }

        var selections = s.Selections.Select(k => KeyValuePair.Create(k.Key, InWords.In(k.Value, s.Graph.Settings.Length))).ToList();
        var unshown = selections.Where(k => k.Key.Way is { } way && s.ShownWay(k.Key.Node) != way)
            .SelectMany(k => k.Value.Warnings.Where(w => w.Code is BuiltIn.SelectionChanged or BuiltIn.CasesFull && !w.IsCarried).Select(w => (k.Key, Warning: w)))
            .GroupBy(x => (x.Key.Node, x.Warning.Code, Rule: x.Key.Path == SelectorPlace.Taken)).ToList();
        // What a node's own rule took and what its selectors selected are two things to say, in one code: a line of the one says
        // nothing of the other, so each has its own.
        bool OfRule(Problem p) => selections.Any(k => k.Key.Node == (p.From ?? p.Node) && k.Key.Path == SelectorPlace.Taken &&
                                                        k.Value.Warnings.Any(w => w.Code == (p.OwnCode ?? p.Code) && (p.Own ?? p.Message).StartsWith(w.Message, StringComparison.Ordinal)));
        foreach (var group in unshown)
        {
            var ways = group.Select(x => x.Key.Way!).Distinct(StringComparer.Ordinal).Order(Core.Selection.CaseMap.WayOrder.Instance).ToList();
            var i = items.FindIndex(p => p.Kind == ProblemKind.Warning && (p.From ?? p.Node) == group.Key.Node && (p.OwnCode ?? p.Code) == group.Key.Code && OfRule(p) == group.Key.Rule);
            var first = group.First().Warning;
            var all = (i >= 0 ? items[i].Instances.Concat(items[i].Way is { } w ? [w] : []) : []).Concat(ways).Distinct(StringComparer.Ordinal)
                .Order(Core.Selection.CaseMap.WayOrder.Instance).ToList();
            var count = $" (in {all.Count} {(all.All(w => Ways.AsPass(Ways.Segments(w)[^1]) is not null) ? "passes" : "places")})";
            if (i >= 0)
            {
                items[i] = items[i] with { Instances = all, Way = items[i].Way ?? all[0], Message = all.Count > 1 && !items[i].Message.EndsWith(')') ? items[i].Message + count : items[i].Message };
            }
            else
            {
                items.Add(new Problem(group.Key.Node, ProblemKind.Warning, group.Key.Code, all.Count > 1 ? first.Message + count : $"{first.Message} ({Ways.Named(s.Graph, all[0])})")
                {
                    Try = first.Try, From = group.Key.Node, Own = first.Own ?? first.Message, OwnCode = first.Code, Way = all[0], Instances = all, Grave = first.Grave,
                    Fault = Core.Values.FaultCodes.Of(first),
                });
            }
        }
    }

    /// <summary>
    /// The node whose failure is the root of a node's: the node itself if it failed on its own account, else the cause
    /// followed until it reaches one (a loop's error names the node inside that failed, and a node after the loop waits
    /// on that). Null if the node hasn't failed, or its cause can't be found in the graph.
    /// </summary>
    public static NodeId? RootOf(AppState s, NodeId id)
    {
        // The last node along the chain that failed on its own account (not a "not run"): a chain that runs into a node
        // with no failure, or a cause the graph hasn't got, ends at the last real failure before it, if there was one.
        var seen = new HashSet<NodeId>();
        NodeId? root = null;
        var at = id;
        while (seen.Add(at) && s.ResultOf(at) is ErrorValue { Code: not "swarf.not-taken" } e)
        {
            if (!e.IsNotRun)
            {
                root = at;
            }

            if (e.Cause is not { } cause || cause == at || s.Graph.Find(cause) is null)
            {
                break;
            }

            at = cause;
        }

        return root;
    }

    /// <summary>
    /// The places a node's result's problems concern, in the one order both the view and the inspector use: its failure's,
    /// then each warning's, and within each, Kerf's named places before those only given (<see cref="Ordered"/>, as the
    /// inspector lists them under their headings); with whether each is a warning's. The view's marks and the inspector's
    /// rows are both numbered by their place in this list, so a mark and its mention are the same place even where an
    /// error's places are a mixture of named and given. None for a node that didn't run, or hasn't been worked out.
    /// </summary>
    public static IReadOnlyList<(Place Place, ProblemKind Kind)> PlacesOf(Value? value) => value switch
    {
        null or ErrorValue { Code: "swarf.not-run" or "swarf.not-taken" } => [],
        ErrorValue e => [.. Ordered(e.Where).Select(p => (p, ProblemKind.Error)), .. e.Warnings.SelectMany(w => Ordered(w.Where)).Select(p => (p, ProblemKind.Warning))],
        _ => [.. value.Warnings.SelectMany(w => Ordered(w.Where)).Select(p => (p, ProblemKind.Warning))],
    };

    /// <summary>One problem's places as they're listed: those Kerf named, then those only given, each in the order given.</summary>
    public static IReadOnlyList<Place> Ordered(IReadOnlyList<Place> where) => [.. where.OrderBy(p => p.Source)];

    /// <summary>A place as the message names it, for its label in the view: "edge 9", "the tool's face 2"; null where it
    /// has no number.</summary>
    public static string? Short(Place place) =>
        place.Number is not { } n ? null
        : place.Kind is "edge" or "face" ? $"{(place.Input is { } input ? $"{input}'s " : "")}{place.Kind} {n}"
        : place.Kind == "vertex" ? $"{(place.Input is { } i ? $"{i}'s " : "")}corner {n}"
        : null;

    /// <summary>"waits on this", for a count of nodes: "3 nodes wait on this".</summary>
    public static string WaitingText(int count) => count == 1 ? "1 node waits on this" : $"{count} nodes wait on this";

    /// <summary>What is folded under a problem: what waits on a failure, or what carries a warning ("2 nodes made from it
    /// carry this").</summary>
    public static string WaitingText(Problem problem) =>
        problem.Kind == ProblemKind.Error ? WaitingText(problem.Waiting.Count)
        : problem.Waiting.Count == 1 ? "1 node made with it carries this" : $"{problem.Waiting.Count} nodes made with it carry this";
}
