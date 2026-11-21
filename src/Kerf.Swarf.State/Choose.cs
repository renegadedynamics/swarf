using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// The view choosing for a selector (D7 of docs/format-4.md): which node's, which input's, and what the picks so far
/// make of it. The picks themselves are <see cref="AppState.Picked"/>, on the shape the selector is of; what is stored
/// is never the picks but the rule they make (<see cref="Choose.Rule"/>), the one the maker is shown.
/// </summary>
/// <param name="Node">The node the selector is written in.</param>
/// <param name="Parameter">The input it is written into; null for an Edges or a Faces node's own.</param>
/// <param name="Selects">Edges or faces: the only kind a click here picks.</param>
public sealed record Choosing(NodeId Node, string? Parameter, Selects Selects)
{
    /// <summary>Whether choosing has changed the graph since it began, or since the last edit of the node's other
    /// inputs. Its changes are one undo step: the first pushes the graph as it was, the rest replace what the first
    /// made (<see cref="Choose.Rule"/>).</summary>
    public bool Changed { get; init; }

    /// <summary>The picks <see cref="Rule"/> and <see cref="Offered"/> were found for. While it isn't the very set
    /// picked now, a rule for the new picks is still being found (<see cref="Choose.Pending"/>).</summary>
    public IReadOnlySet<ElementRef>? RuleFor { get; init; }

    /// <summary>The rule the picks make, as the selector now holds it: null with nothing picked.</summary>
    public SelectorSteps? Rule { get; init; }

    /// <summary>Every rule that selects exactly the picks, simplest first (C14), the one chosen among them; or, where
    /// none does, the picks by number alone, which warns.</summary>
    public IReadOnlyList<SelectorSteps> Offered { get; init; } = [];

    /// <summary>What the last click, or the start, left out and why, in the maker's words; null if nothing.</summary>
    public string? Said { get; init; }

    /// <summary>The selector as choosing found it: what Esc puts back, and, where it had a rule, what picks unchanged
    /// keep (Enter with the picks it began with changes nothing).</summary>
    public Selector? Was { get; init; }

    /// <summary>The picks choosing began with: what <see cref="Was"/>'s rule selected, where it had one; else none.</summary>
    public IReadOnlySet<ElementRef> Began { get; init; } = new HashSet<ElementRef>();

    /// <summary>The shape the picks are on, as the view showed it when they were made: the rule is found on it, even
    /// while the graph is worked out again after a change and the shape isn't known afresh yet.</summary>
    public ModelShape? On { get; init; }

    /// <summary>Finding the rule failed, unexpectedly (a fault in Swarf): what went wrong, for the bar to say; the picks
    /// are then kept by number, which warns. Null if it didn't.</summary>
    public string? Fault { get; init; }
}

/// <summary>What the search found for a set of picks: every rule that selects exactly them, the one to keep first, with
/// what it selects on the shape picked on; or, where the search failed (a fault in Swarf), the picks by number and what
/// went wrong.</summary>
public sealed record Found(IReadOnlyList<SelectorSteps> Offered, Expectation? Expect, string? Fault)
{
    /// <summary>The rule kept: the first offered.</summary>
    public SelectorSteps Rule => Offered[0];
}

/// <summary>
/// Choosing in the view (D7 of docs/format-4.md, V1 of its work): a node added with a selector that has no rule, or
/// asked to by "Choose in the view", puts the view in picking for that selector. Each click on the shape the selector
/// is of adds an edge or a face, or takes it away again; the rule that selects exactly the picks is found (by the view,
/// off the UI thread: <see cref="SelectorSearch.Suggest"/>) and written into the selector at once, so the node's result
/// follows the choice, and shown beside the picks with the other rules they could be. Enter or Done keeps the rule;
/// <see cref="Cancel"/> puts the selector back as choosing found it. All the choice's changes to the graph are one undo
/// step. What is kept is always the rule the maker saw, and nothing picked is lost without a word.
/// <para>
/// <b>A rule still being found is found on the spot before anything else happens</b> (D7 of docs/format-4.md, settled
/// 21 November 2026). The search runs in the background only so that a pick is shown at once and its rule a moment
/// later. Before any command but the choice's own (<see cref="Own"/>: a pick, the rule arriving, Cancel), the store
/// settles the choice (<see cref="Settle"/>): the same search, there and then, on the picks as they are, its answer
/// kept as the background answer would have been, a transition of its own; then the command runs as if the rule had
/// been in all along. So a choice only ever ends with the rule shown in the graph (or, with <see cref="Cancel"/>, the
/// selector as choosing found it), and nothing about it arrives afterwards: an answer for picks already settled is
/// stale, and let go (<see cref="Arrived"/>).
/// </para>
/// <para>
/// <b>Who a click belongs to.</b> In sketch mode, the sketch's; otherwise, while choosing, the choice's
/// (<see cref="Click"/>); otherwise it picks, and what is picked is measured. Choosing never starts in sketch mode,
/// and entering sketch mode, an edit to another node, undo, redo and selecting another node all end it. An edit to the
/// same node's other inputs (its radius, typed beside the picks) leaves it on.
/// </para>
/// <para>
/// Nothing here chooses a rule the maker hasn't seen, and nothing here is the assistants': their nodes start with
/// nothing chosen, and stay so until someone chooses.
/// </para>
/// </summary>
public static class Choose
{
    private static readonly IReadOnlySet<ElementRef> None = new HashSet<ElementRef>();

    // The picks a Cancel lets go: none, but a set of their own, so that the store knows a choice was cancelled on
    // purpose rather than left (whose rule would be found first). The two leave states otherwise alike when the
    // selector shown is still as choosing found it, so nothing else can tell them apart.
    private static readonly IReadOnlySet<ElementRef> LetGo = new HashSet<ElementRef>();

    /// <summary>
    /// The selector with no rule yet that a node would be chosen for in the view, with the input it is written in (null
    /// for an Edges or a Faces node's own): the operation's lead first (a Fillet's edges, a Shell's openings, an
    /// Extrude's profile given a solid), then any other input in order. Found from what the node holds and the
    /// operation declares, never from a list of operations. Null where there is none, or its shape is missing.
    /// </summary>
    public static (string? Parameter, Selector Selector)? Unchosen(Graph graph, Registry registry, Node node)
    {
        if (Selectors.In(node, null) is { Steps: null } own)
        {
            return own.Of is Missing ? null : (null, own);
        }

        if (Commands.OperationOf(graph, registry, node.Operation) is not { } op)
        {
            return null;
        }

        foreach (var p in op.Parameters.OrderBy(p => p.Lead ? 0 : 1))
        {
            if (Selectors.In(node, p.Name) is { Steps: null } selector && selector.Of is not Missing)
            {
                return (p.Name, selector);
            }
        }

        return null;
    }

    /// <summary>
    /// Why a node's selector can't be chosen for in the view, in the maker's words; null where it can. Not where its
    /// shape is no node's result (a function's input, a loop's running result), since every click there would be
    /// refused: the inspector says so, and offers its rules. Not where its shape is missing, nor in sketch mode.
    /// </summary>
    public static string? CannotStart(AppState s, NodeId node, string? parameter)
    {
        if (s.Graph.Find(node) is not { } place || Selectors.In(place.Node, parameter) is not { } selector || selector.Of is Missing)
        {
            return "There is no shape to pick on.";
        }

        if (s.Sketching is not null)
        {
            return "Sketch mode has the view's clicks: leave it first.";
        }

        var c = new Choosing(node, parameter, selector.Selects);
        if (Source(s, c) is not { } source || s.Graph.Find(source) is null)
        {
            var what = Plural(selector.Selects);
            return $"These {what} are of a shape the node is given, which is no one node's result, so they can't be picked in the view: choose a rule here instead.";
        }

        if (selector.Steps is not null && Shown.Picks(s, place.Node, selector) is null)
        {
            // Begun from what its rule selects now, which must be known to begin from.
            return s.Evaluating
                ? $"What its rule selects is still being worked out: a moment, then pick in the view."
                : $"Its rule selects no {Plural(selector.Selects)} just now, so there are no picks to begin from: choose a rule here, or take the rule away to pick afresh.";
        }

        return null;
    }

    /// <summary>
    /// Starts choosing in the view for a node's selector (<see cref="Unchosen"/>, or the one in
    /// <paramref name="parameter"/>, which may have a rule already), selecting the node. A selector with a rule begins
    /// with what it selects now as the picks; one with none, with the picks given that are on its shape and of its kind
    /// (made before the node was added), and any others are named, with why they were left out. Nothing changes where
    /// there is no such selector, where nothing can be picked (<see cref="CannotStart"/>), in sketch mode, or where a
    /// rule's selection isn't worked out yet.
    /// </summary>
    /// <param name="on">The shape the picks given were made on, as the view showed it: what their rule is found on until
    /// the graph's evaluation gives the selector its shape.</param>
    public static AppState Start(AppState s, Registry registry, NodeId node, string? parameter = null, IReadOnlySet<ElementRef>? picked = null, ModelShape? on = null)
    {
        if (s.Sketching is not null || s.Graph.Find(node) is not { } place)
        {
            return s;
        }

        (string? Parameter, Selector Selector)? found = parameter is null
            ? Unchosen(s.Graph, registry, place.Node)
            : Selectors.In(place.Node, parameter) is { } given && given.Of is not Missing ? (parameter, given) : null;
        if (found is not { } chosen || CannotStart(s, node, chosen.Parameter) is not null ||
            s.Choosing is { } already && already.Node == node && already.Parameter == chosen.Parameter)
        {
            return s; // already choosing for it: begun again, its picks would go unsaid
        }

        // Choosing for another selector ends this choice, keeping the rule shown, as any way out does (the store has
        // found a rule still being found first: Settle).
        var choosing = new Choosing(node, chosen.Parameter, chosen.Selector.Selects) { Was = chosen.Selector, On = Part(s, node, chosen.Selector) ?? on };
        var ended = s with { Choosing = null };
        var selected = Commands.Select(ended, node);
        if (chosen.Selector.Steps is { } rule)
        {
            // What the rule selects now, as picks: a pick added or taken away finds the rule again; none, and it stays.
            if (Shown.Picks(s, place.Node, chosen.Selector) is not { } now)
            {
                return s;
            }

            return selected with
            {
                Choosing = choosing with { Began = now.Picks, RuleFor = now.Picks, Rule = rule, Offered = [rule], On = now.Part },
                Picked = now.Picks,
                Inspecting = null,
            };
        }

        IReadOnlySet<ElementRef> kept = None;
        string? said = null;
        if (picked is { Count: > 0 })
        {
            var fits = picked.Where(p => Refusal(selected, choosing, p) is null).ToHashSet();
            kept = fits;
            said = LeftOut(selected, choosing, [.. picked.Where(p => !fits.Contains(p))]);
        }

        return selected with
        {
            Choosing = choosing with { RuleFor = kept.Count == 0 ? kept : null, Said = said },
            Picked = kept,
            Inspecting = null,
        };
    }

    // Whether a selector is still what choosing found it: the same, or the same with what it selects filled in since.
    private static bool Still(Selector now, Selector held) => Equals(now, held) || Selectors.SameButFilled(now, held);

    /// <summary>After the palette adds a node: choosing for its selector with no rule, if it has one, with the picks
    /// made before it was added kept where they are on that selector's shape. Otherwise as it was added.</summary>
    public static AppState Added(AppState before, AppState added, Registry registry) =>
        added.Selected is { } id && before.Graph.Find(id) is null && !ReferenceEquals(before, added)
            ? Start(added, registry, id, picked: before.Picked, on: PickedOn(before))
            : added;

    // The shape picks made before a node was added are on: the result of the node they name, as the view showed it then
    // (the graph's new evaluation hasn't given the new node's selector its shape yet). Null if they name more than one.
    private static ModelShape? PickedOn(AppState before) =>
        before.Picked.Select(p => p.Item).Distinct().ToList() is [var item] && before.Graph.Find(new NodeId(item)) is not null
            ? Shown.ShapeOf(before.ResultOf(new NodeId(item)))
            : null;

    /// <summary>
    /// The node whose shape the picks are made on: the one the selector is of, as the graph's evaluation gave it
    /// (<see cref="Shown.SolidOf"/>), or, before that is known, the node its reference means. A shape that is no node's
    /// result (a function's input) has an id no node has, and a pick on it is refused. Null where there is none.
    /// </summary>
    public static NodeId? Source(AppState s, Choosing c)
    {
        if (s.Graph.Find(c.Node) is not { } place || Selectors.In(place.Node, c.Parameter) is not { } selector)
        {
            return null;
        }

        if (Shown.SolidOf(s, c.Node, selector) is { } given)
        {
            return given.Node;
        }

        return selector.Of switch
        {
            NodeReference r => Tree.Meant(s.Graph, c.Node, r.Node),
            PathReference path when References.Resolve(s.Graph, path) is { Left.Count: 0 } reached => reached.Target,
            _ => null,
        };
    }

    /// <summary>The shape the choice's picks are on, as the graph's evaluation gave it; else the one the view showed
    /// when they were made; null while neither is known.</summary>
    public static ModelShape? Part(AppState s, Choosing c) =>
        s.Graph.Find(c.Node) is { } place && Selectors.In(place.Node, c.Parameter) is { } selector ? Part(s, c.Node, selector) ?? c.On : c.On;

    private static ModelShape? Part(AppState s, NodeId node, Selector selector) => Shown.SolidOf(s, node, selector)?.Part;

    /// <summary>
    /// A click on the view while choosing: the edge or face clicked is added to the picks, or taken from them if it was
    /// picked already. A click on another shape, or on the wrong kind of element, is refused, and why is said beside the
    /// picks; a click on nothing changes nothing, so a stray click never loses a choice. Picks back to none, or back to
    /// those choosing began with, need no rule found: none is nothing chosen, and the first are the rule it began with.
    /// </summary>
    /// <param name="on">The shape the view showed the click on, where it is the choice's: what the rule is found on.</param>
    public static AppState Click(AppState s, ElementRef? element, ModelShape? on = null)
    {
        if (s.Choosing is not { } c || element is not { } e)
        {
            return s;
        }

        if (Refusal(s, c, e) is { } why)
        {
            return s with { Choosing = c with { Said = why } };
        }

        var picked = new HashSet<ElementRef>(s.Picked);
        if (!picked.Remove(e))
        {
            picked.Add(e);
        }

        var clicked = s with { Picked = picked, Choosing = c with { Said = null, Fault = null, On = on ?? c.On } };
        return Known(clicked, picked);
    }

    /// <summary>A box drawn while choosing: what it holds of the right kind on the shape is added to the picks; if it
    /// holds nothing that can be, that is said.</summary>
    public static AppState Box(AppState s, IReadOnlySet<ElementRef> box, ModelShape? on = null)
    {
        if (s.Choosing is not { } c || box.Count == 0)
        {
            return s;
        }

        var fits = box.Where(e => Refusal(s, c, e) is null).ToList();
        if (fits.Count == 0)
        {
            return s with { Choosing = c with { Said = Refusal(s, c, box.First()) } };
        }

        var picked = s.Picked.Concat(fits).ToHashSet();
        return Known(s with { Picked = picked, Choosing = c with { Said = null, Fault = null, On = on ?? c.On } }, picked);
    }

    // Picks whose rule needs no finding, written at once: none (nothing chosen), or those choosing began with (the rule
    // it began with, as it was).
    private static AppState Known(AppState s, IReadOnlySet<ElementRef> picked)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        if (picked.Count == 0)
        {
            return Rule(s, picked, null, null, []);
        }

        return c.Was is { Steps: { } rule } was && picked.SetEquals(c.Began) ? Rule(s, picked, rule, was.Expect, [rule]) : s;
    }

    /// <summary>
    /// The rule found for a set of picks written into the selector, with what it selects now (<paramref name="expect"/>:
    /// picks are made on the shape, so what they select is known) and the other rules they could be. Nothing changes if
    /// the picks have changed since (the rule is for picks no longer there). No picks is no rule: nothing chosen. Each
    /// change is the same undo step as the first, and one that brings the selector back to what it was before that step
    /// takes the step away: no step where nothing changed. Also another of the rules offered, chosen in the bar.
    /// </summary>
    public static AppState Rule(AppState s, IReadOnlySet<ElementRef> picks, SelectorSteps? rule, Expectation? expect, IReadOnlyList<SelectorSteps> offered)
    {
        if (s.Choosing is not { } c || !ReferenceEquals(s.Picked, picks) || s.Graph.Find(c.Node) is not { } place ||
            Selectors.In(place.Node, c.Parameter) is not { } selector)
        {
            return s;
        }

        // In a function's body previewed with another call: what it selects is remembered from the reference case (D6),
        // so the store pays it from there, not from the shape picked on.
        expect = Remembers(s, c.Node) ? expect : null;
        // A suggestion's faces (an "of" step) are of the shape picked on, which is the selector's own.
        var bound = rule?.Bound(selector.Of);
        var changed = Equals(bound, selector.Steps) && (rule is null || Equals(expect, selector.Expect))
            ? s
            : Edited(s, c.Node, c.Parameter, Selectors.Make(selector.Selects, bound, selector.Of, expect));
        var edited = !ReferenceEquals(changed.Graph, s.Graph);
        var stepped = c.Changed || edited;
        if (edited && c.Changed)
        {
            // The choice's step already holds the graph as it was: this change is part of it.
            changed = changed with { History = s.History };
        }

        if (stepped && changed.History.Undo.Count > 0 && changed.History.Undo[^1].Graph is var before && Holds(before, c, changed.Graph))
        {
            // Back to what the step began with (a pick and then the same unpicked): the step goes, as nothing changed.
            changed = changed with { Graph = before, History = new History(changed.History.Undo.RemoveAt(changed.History.Undo.Count - 1), changed.History.Redo), Told = changed.History.Undo[^1].Told };
            stepped = false;
        }

        return changed with
        {
            Picked = picks,
            Choosing = c with { Changed = stepped, Rule = rule, RuleFor = picks, Offered = offered, Said = c.Said },
        };
    }

    private static AppState Ended(AppState s) => s with { Choosing = null, Picked = None };

    // Whether two graphs are the same but for the choosing node's selector, which is the same too: the choice changed
    // nothing between them.
    private static bool Holds(Graph before, Choosing c, Graph now) =>
        before.Find(c.Node) is { } was && now.Find(c.Node) is { } then && Equals(Selectors.In(was.Node, c.Parameter), Selectors.In(then.Node, c.Parameter)) &&
        was.Node.Operation == then.Node.Operation && SameArguments(was.Node, then.Node) && OnlyNode(before, now, c.Node);

    private static bool SameArguments(Node a, Node b) =>
        a.Arguments.Count == b.Arguments.Count &&
        a.Arguments.All(pair => b.Arguments.TryGetValue(pair.Key, out var other) && (ReferenceEquals(pair.Value, other) || Equals(pair.Value, other)));

    // Whether two graphs differ at most in one node's own inputs: every other node, function, table and setting the very
    // same. An edit keeps what it doesn't change by reference (Graph.Replace), so this is exact, and cheap.
    private static bool OnlyNode(Graph a, Graph b, NodeId id) =>
        Equals(a.Settings, b.Settings) && (ReferenceEquals(a.Tables, b.Tables) || a.Tables.SequenceEqual(b.Tables)) &&
        a.Functions.Count == b.Functions.Count &&
        a.Functions.Zip(b.Functions).All(p => ReferenceEquals(p.First, p.Second) || (Equals(p.First with { Body = p.Second.Body }, p.Second) && OnlyNode(p.First.Body, p.Second.Body, id))) &&
        OnlyNode(a.Nodes, b.Nodes, id);

    private static bool OnlyNode(IReadOnlyList<Node> a, IReadOnlyList<Node> b, NodeId id) =>
        a.Count == b.Count && a.Zip(b).All(p => ReferenceEquals(p.First, p.Second) ||
            (p.First.Id == p.Second.Id && (p.First.Id == id || Equals(p.First with { Blocks = p.Second.Blocks }, p.Second)) &&
             p.First.Blocks.Count == p.Second.Blocks.Count &&
             p.First.Blocks.Zip(p.Second.Blocks).All(q => ReferenceEquals(q.First, q.Second) || (q.First.Name == q.Second.Name && OnlyNode(q.First.Nodes, q.Second.Nodes, id)))));

    // The selector written as an edit, made out of choosing (an edit made while choosing would otherwise be taken for
    // one of the node's other inputs, Commands.Edit's AfterEdit); Rule puts choosing back.
    private static AppState Edited(AppState s, NodeId node, string? parameter, Selector selector) =>
        Commands.Edit(s with { Choosing = null }, s.Graph.Replace(Selectors.With(s.Graph[node], parameter, selector)!));

    /// <summary>
    /// Finding the rule for the picks failed, unexpectedly (a fault in Swarf), in the background or on the spot: the
    /// picks are kept by number, which warns, as one ordinary step, the choice's own, so the maker can still finish or
    /// cancel. The bar says so while choosing, with what went wrong, and the message of that step says it once
    /// (<see cref="Told.Kept"/>): no later step inherits it. Nothing changes if the picks have changed since, or their
    /// rule is in already.
    /// </summary>
    public static AppState Failed(AppState s, IReadOnlySet<ElementRef> picks, string fault)
    {
        if (s.Choosing is not { } c || !ReferenceEquals(s.Picked, picks) || !Pending(s))
        {
            return s;
        }

        var numbered = Numbered(picks);
        var kept = Rule(s, picks, numbered, null, [numbered]);
        // A message of its own, never added to the one before: that may have been dismissed, and would come back with it.
        var told = new Told { Kept = new ChoiceKept(c.Node, Telling.Name(s.Graph, c.Node), c.Selects, picks.Count, fault) };
        return kept.Choosing is { } now ? kept with { Choosing = now with { Fault = fault }, Told = told } : kept;
    }

    private static SelectorSteps Numbered(IReadOnlySet<ElementRef> picks) => SelectorSteps.Numbered(Numbers(picks));

    /// <summary>The picks by number, in order: what the search is given.</summary>
    public static int[] Numbers(IReadOnlySet<ElementRef> picks) => [.. picks.Select(p => p.Index).Order()];

    /// <summary>Whether a rule for the picks is still being found: the one shown is for picks made before.</summary>
    public static bool Pending(AppState s) => s.Choosing is { } c && !ReferenceEquals(c.RuleFor, s.Picked);

    /// <summary>Enter, or Done: the rule shown is kept, and the view shows the node's result again. One still
    /// being found has been found first, by the store (<see cref="Settle"/>).</summary>
    public static AppState Finish(AppState s) => s.Choosing is null ? s : Ended(s);

    /// <summary>Leaves choosing: what doing something else does (M). The rule shown is kept, as by <see cref="Finish"/>.</summary>
    public static AppState Leave(AppState s) => Finish(s);

    /// <summary>
    /// What an edit leaves of choosing: an edit of the same node's other inputs (its radius, typed beside the picks)
    /// leaves it on, the picks kept, as a step of its own, after which the choice's next change is a step again;
    /// anything else ends it, keeping the rule in (one still being found was found first: <see cref="Settle"/>).
    /// </summary>
    public static Choosing? AfterEdit(AppState s, Graph graph) =>
        s.Choosing is { } c && OthersOnly(s, c, graph) ? c with { Changed = false } : null;

    // Whether an edit changes only the choosing node's other inputs: its operation and the selector the same.
    private static bool OthersOnly(AppState s, Choosing c, Graph graph) =>
        s.Graph.Find(c.Node) is { } was && graph.Find(c.Node) is { } now && was.Node.Operation == now.Node.Operation &&
        Equals(Selectors.In(was.Node, c.Parameter), Selectors.In(now.Node, c.Parameter)) && OnlyNode(s.Graph, graph, c.Node);

    /// <summary>
    /// What the search found, made into an answer: every rule that selects exactly the picks (or, where none does, their
    /// numbers, the last resort, which always warns: C14), with what the first selects on the shape picked on. The same
    /// for the background search (<c>RuleFinder</c>) and the one on the spot (<see cref="Settle"/>).
    /// </summary>
    public static Found Answer(ModelShape part, Selects selects, int[] numbers, IReadOnlyList<SelectorSteps> rules)
    {
        IReadOnlyList<SelectorSteps> offered = rules.Count > 0 ? rules : [SelectorSteps.Numbered(numbers)];
        return new Found(offered, Selectors.Picked(part, selects, offered[0]), null);
    }

    /// <summary>The search failing, however it failed: the picks by number, and what went wrong, to be said.</summary>
    public static Found Faulted(int[] numbers, Exception e) => new([SelectorSteps.Numbered(numbers)], null, $"{e.GetType().Name}: {e.Message}");

    /// <summary>
    /// Settles a choice whose rule is still being found: the search, here and now, on the picks as they are and the shape
    /// they were picked on, and its answer kept exactly as the background answer would be (<see cref="Arrived"/>). What
    /// the store does before any command but the choice's own (<see cref="Own"/>), and before a caller acts on the
    /// document outside it (a save). The search runs on the thread the store runs on: on a very large solid the app
    /// pauses while it does (3 to 25 ms on the largest examples; D7). If it fails, the picks are kept by number, saying
    /// so (<see cref="Failed"/>); so they are too in the one case it can't be run, where the shape they were picked on
    /// isn't known (every way of picking records it, so that would be a fault in Swarf). Nothing changes where no rule
    /// is being found.
    /// </summary>
    /// <param name="suggest">The search itself (<see cref="SelectorSearch.Suggest"/>, but for tests).</param>
    public static AppState Settle(AppState s, Func<ModelShape, Selects, int[], IReadOnlyList<SelectorSteps>> suggest)
    {
        if (s.Choosing is not { } c || !Pending(s))
        {
            return s;
        }

        var picks = s.Picked;
        var numbers = Numbers(picks);
        Found found;
        if (Part(s, c) is not { } part)
        {
            found = new Found([SelectorSteps.Numbered(numbers)], null, "the shape they were picked on wasn't known, so their rule couldn't be found");
        }
        else
        {
            try
            {
                found = Answer(part, c.Selects, numbers, suggest(part, c.Selects, numbers));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                found = Faulted(numbers, e); // as the background search's failure: kept by number, and said
            }
        }

        return Arrived(s, picks, found);
    }

    /// <summary>
    /// Whether a command's result, from a state whose rule is still being found, is the choice's own business, so that
    /// the store need not find the rule first (<see cref="Settle"/>): the view turned and nothing else; a pick added or
    /// taken away, or a click refused, the same choice going on (the picks' rule is then found afresh in the background);
    /// a rule written for the picks (the background answer, or picks back to none); or the choice cancelled, which lets
    /// the picks go on purpose. Anything else (leaving in any way, any other edit, undo, redo, a save, another document)
    /// is not, and the rule is found first.
    /// </summary>
    public static bool Own(AppState before, AppState after)
    {
        if (before.Choosing is not { } c || ReferenceEquals(before, after))
        {
            return true;
        }

        if (after.Choosing is not { } now)
        {
            return ReferenceEquals(after.Picked, LetGo);
        }

        return now.Node == c.Node && now.Parameter == c.Parameter &&
               (ReferenceEquals(now.RuleFor, after.Picked) || Equals(after, before with { View = after.View, Picked = after.Picked, Choosing = now }));
    }

    /// <summary>
    /// The rule found for a set of picks, arrived: written into the choice under way if these are still its picks and
    /// their rule is still being found (<see cref="Rule"/>, or <see cref="Failed"/> where the search failed). Otherwise it
    /// is stale, and nothing: the picks have changed since, the choice has ended, or their rule was found on the spot
    /// first (<see cref="Settle"/>).
    /// </summary>
    public static AppState Arrived(AppState s, IReadOnlySet<ElementRef> picks, Found found) =>
        !Pending(s) || !ReferenceEquals(s.Picked, picks) ? s
        : found.Fault is { } fault ? Failed(s, picks, fault)
        : Rule(s, picks, found.Rule, found.Expect, found.Offered);

    /// <summary>
    /// Escape, or Cancel: leaves choosing with the selector as choosing found it (<see cref="Choosing.Was"/>), always,
    /// with no search, even while a rule is being found. Where the choice's step is the last and began with that
    /// selector, it is taken back as undo takes it back, so redo brings back the rule last shown (never picks whose rule
    /// was still being found, which were never kept): Esc is a reflex, and a reflex can be taken back. Otherwise (an edit
    /// of the node's other inputs came between, its radius typed, and the steps of the choice before and after it stay in
    /// the history) the selector is put back by an edit of its own, which undo takes back, to the rule last shown, and
    /// redo makes again; what was typed stays. A rule still being found is then stale, and says nothing when it arrives.
    /// </summary>
    public static AppState Cancel(AppState s)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        var left = s with { Choosing = null, Picked = LetGo };
        if (c.Was is not { } was || s.Graph.Find(c.Node) is not { } place || Selectors.In(place.Node, c.Parameter) is not { } now || Still(now, was))
        {
            return left;
        }

        if (c.Changed && s.CanUndo && s.History.Undo[^1] is var before && before.Graph.Find(c.Node) is { } then &&
            Selectors.In(then.Node, c.Parameter) is { } held && Still(held, was))
        {
            return left with
            {
                Graph = before.Graph,
                History = new History(s.History.Undo.RemoveAt(s.History.Undo.Count - 1), s.History.Redo.Push(new Step(s.Graph, s.Told))),
                Told = before.Told,
            };
        }

        return Commands.Edit(left, s.Graph.Replace(Selectors.With(place.Node, c.Parameter, was)!)) with { Picked = LetGo };
    }

    /// <summary>Whether what a node's selector selects is remembered from the shape it is picked on: everywhere but a
    /// function's body previewed with another call than its reference case, where it is the reference case's (D6).</summary>
    public static bool Remembers(AppState s, NodeId node) =>
        Tree.FunctionOf(s.Graph, node) is not { } function || Tree.PreviewsReference(s.Graph, function.Id, s.Editing, s.PreviewWith);

    /// <summary>Where a choice's rule is remembered from another case than the one shown (D6), the words that say so,
    /// as the inspector's Remember says it; null where it is remembered from what is shown.</summary>
    public static string? RememberedFrom(AppState s, Choosing c) =>
        Remembers(s, c.Node) || Tree.FunctionOf(s.Graph, c.Node) is not { } function
            ? null
            : $"What the rule selects is remembered {Lower(Selectors.ReferenceCase(s.Graph, function))}, the function's reference case, whichever call is previewed.";

    /// <summary>
    /// What the maker is asked to do, in a line, in the operation's own words (<see cref="Parameter.Picking"/>, else its
    /// <see cref="Parameter.Verb"/>): "Click the edges to round." Shift is never needed: each click adds or takes away.
    /// </summary>
    public static string Prompt(Graph graph, Registry registry, Choosing c)
    {
        var what = Plural(c.Selects);
        var parameter = c.Parameter is { } name && graph.Find(c.Node) is { } place ? Commands.OperationOf(graph, registry, place.Node.Operation)?.Parameter(name) : null;
        var why = parameter switch
        {
            { Picking: { } picking } => picking,
            { Verb: { } verb } => $"to {verb}",
            null => "to select",
            _ => $"for {parameter.DisplayName}",
        };
        return $"Click the {what} {why}.";
    }

    /// <summary>"edges" or "faces".</summary>
    public static string Plural(Selects selects) => selects == Selects.Edges ? "edges" : "faces";

    private static ElementKind KindOf(Selects selects) => selects == Selects.Edges ? ElementKind.Edge : ElementKind.Face;

    // A node as messages name it: its name, or its place.
    private static string Name(Graph graph, NodeId id) => graph.Find(id)?.Node.Name ?? Tree.Label(graph, id);

    private static string One(ElementKind kind) => kind switch
    {
        ElementKind.Edge => "an edge",
        ElementKind.Face => "a face",
        _ => "a corner",
    };

    private static string Noun(ElementKind kind, int count) => (kind, count == 1) switch
    {
        (ElementKind.Edge, true) => "edge",
        (ElementKind.Edge, false) => "edges",
        (ElementKind.Face, true) => "face",
        (ElementKind.Face, false) => "faces",
        (_, true) => "corner",
        _ => "corners",
    };

    // Picks made before the node was added that can't be its picks, named with why: the rest are kept, never all let go
    // for one that doesn't fit.
    private static string? LeftOut(AppState s, Choosing c, IReadOnlyList<ElementRef> refused)
    {
        if (refused.Count == 0)
        {
            return null;
        }

        var name = Name(s.Graph, c.Node);
        var what = Plural(c.Selects);
        var source = Source(s, c);
        var parts = new List<string>();
        foreach (var kind in refused.Where(r => r.Kind != KindOf(c.Selects)).GroupBy(r => r.Kind).OrderBy(g => g.Key))
        {
            parts.Add($"{kind.Count()} {Noun(kind.Key, kind.Count())}, as {name} takes {what}");
        }

        foreach (var item in refused.Where(r => r.Kind == KindOf(c.Selects)).GroupBy(r => r.Item).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var on = s.Graph.Find(new NodeId(item.Key)) is not null ? Name(s.Graph, new NodeId(item.Key)) : "another shape";
            var of = source is { } id ? $"{name}'s {what} are of {Name(s.Graph, id)}" : $"{name}'s {what} have no shape yet";
            parts.Add($"{item.Count()} {Noun(KindOf(c.Selects), item.Count())} on {on}, as {of}");
        }

        return $"Left out of what was picked before: {string.Join("; ", parts)}.";
    }

    /// <summary>Why a click can't be one of the picks, in the maker's words; null if it can.</summary>
    private static string? Refusal(AppState s, Choosing c, ElementRef e)
    {
        var name = Name(s.Graph, c.Node);
        var what = Plural(c.Selects);
        if (e.Kind != KindOf(c.Selects))
        {
            return $"{Capital(name)} takes {what}: click {One(KindOf(c.Selects))}, not {One(e.Kind)}.";
        }

        if (Source(s, c) is not { } source)
        {
            return $"{Capital(name)}'s {what} have no shape to be of yet, so there is nothing to pick on.";
        }

        if (s.Graph.Find(source) is null)
        {
            return $"{Capital(name)}'s {what} are of a shape it was given, which is no one node's result, so it can't be picked on. Choose a rule in the inspector instead.";
        }

        if (e.Item != source.Value)
        {
            var on = s.Graph.Find(new NodeId(e.Item)) is not null ? Name(s.Graph, new NodeId(e.Item)) : "another shape";
            return $"That {(e.Kind == ElementKind.Edge ? "edge" : "face")} is on {on}; {name}'s {what} are of {Name(s.Graph, source)}. Click one of {Name(s.Graph, source)}'s {what}.";
        }

        return null;
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string Lower(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];
}
