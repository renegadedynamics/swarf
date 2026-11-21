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
    /// keep (finishing with the picks it began with changes nothing).</summary>
    public Selector? Was { get; init; }

    /// <summary>The picks choosing began with: what <see cref="Was"/>'s rule selected, where it had one; else none.</summary>
    public IReadOnlySet<ElementRef> Began { get; init; } = new HashSet<ElementRef>();

    /// <summary>The shape the picks are on, as the view showed it when they were made: the rule is found on it, even
    /// while the graph is worked out again after a change and the shape isn't known afresh yet.</summary>
    public ModelShape? On { get; init; }

    /// <summary>Enter or Done was pressed while the rule for the latest picks was still being found: choosing ends,
    /// keeping it, as soon as it is (<see cref="Choose.Finish"/>).</summary>
    public bool Finishing { get; init; }

    /// <summary>Finding the rule failed, unexpectedly (a fault in Swarf): what went wrong, for the bar to say; the picks
    /// are then kept by number, which warns. Null if it didn't.</summary>
    public string? Fault { get; init; }
}

/// <summary>
/// A choice left while the rule for its last picks was still being found (fault 1 of the review of V1): the picks as
/// they stood, the graph it was left in and what the selector held there. When the rule arrives it is written into the
/// choice's own step and every graph from it up to the one shown, or into none of them (<see cref="Choose.Settle"/>).
/// </summary>
/// <param name="Choice">The choice as it was left.</param>
/// <param name="Picks">The picks the rule is being found for.</param>
/// <param name="At">The graph shown when it was left.</param>
/// <param name="Holding">What the selector held in that graph.</param>
/// <param name="Document">The document it was left in.</param>
/// <param name="Remembers">Whether what the rule selects is remembered from the shape picked on: false in a function's
/// body previewed with another call than its reference case, where it is paid from that case (D6).</param>
public sealed record Unsettled(Choosing Choice, IReadOnlySet<ElementRef> Picks, Graph At, Selector Holding, object Document, bool Remembers)
{
    /// <summary>The rule found for the picks, once it has arrived: it waits here until every choice left before this one
    /// has been written or dropped, so the history never depends on which search answered first.</summary>
    public Found? Answer { get; init; }

    /// <summary>Whether the maker has undone the graph it was left in since: if that graph is then nowhere in the
    /// history, it is because they undid the choice (and edited after), and that is the reason said.</summary>
    public bool Undone { get; init; }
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
/// follows the choice, and shown beside the picks with the other rules they could be. Finishing keeps the rule;
/// <see cref="Cancel"/> puts the selector back as choosing found it. All the choice's changes to the graph are one undo
/// step. What is kept is always the rule the maker saw, and nothing picked is lost without a word: leaving while a rule
/// is still being found keeps the picks, and their rule is written when it arrives (<see cref="Settle"/>).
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

        if (selector.Steps is not null && Left(s, node, parameter) is null && Shown.Picks(s, place.Node, selector) is null)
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
    public static AppState Start(AppState s, Registry registry, NodeId node, string? parameter = null, IReadOnlySet<ElementRef>? picked = null)
    {
        if (s.Sketching is not null || s.Graph.Find(node) is not { } place)
        {
            return s;
        }

        (string? Parameter, Selector Selector)? found = parameter is null
            ? Unchosen(s.Graph, registry, place.Node)
            : Selectors.In(place.Node, parameter) is { } given && given.Of is not Missing ? (parameter, given) : null;
        if (found is not { } chosen || CannotStart(s, node, chosen.Parameter) is not null)
        {
            return s;
        }

        var choosing = new Choosing(node, chosen.Parameter, chosen.Selector.Selects) { Was = chosen.Selector, On = Part(s, node, chosen.Selector) };
        // Choosing for another selector first ends that choice, keeping it (Ending), as any other way out does.
        var ended = s with { Choosing = null, Settling = Ending(s) };
        if (Left(ended, node, chosen.Parameter) is { } left)
        {
            return TakeOver(ended, left);
        }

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

    // The choice left for this selector whose rule is still to be written, where the selector still holds what that
    // choice left in it: choosing again for it takes that choice over (TakeOver).
    private static Unsettled? Left(AppState s, NodeId node, string? parameter) =>
        s.Settling.FirstOrDefault(u => u.Choice.Node == node && u.Choice.Parameter == parameter && ReferenceEquals(u.Document, s.Document) &&
                                       s.Graph.Find(node) is { } place && Selectors.In(place.Node, parameter) is { } now && Still(now, u.Holding));

    // Whether a selector is still what a choice left in it: the same, or the same with what it selects filled in since.
    private static bool Still(Selector now, Selector held) => Equals(now, held) || Selectors.SameButFilled(now, held);

    /// <summary>
    /// Choosing again for a selector whose last choice was left while its rule was still being found (fault 1 of the
    /// second review of V1): the new choice is that one, taken over, exactly as if the maker had never left. Its picks
    /// are shown as picked, its rule as being found (the search under way answers it in the ordinary way), and what Esc
    /// puts back is what the selector held before the first of those picks changed it. The record goes, so nothing is
    /// written behind the bar's back. Its step is still the one the graph shown was made by only where nothing came
    /// between; otherwise the rule, when it arrives, is a step of its own.
    /// </summary>
    private static AppState TakeOver(AppState s, Unsettled u)
    {
        var c = u.Choice with { Said = null, Finishing = false, Fault = null, Changed = u.Choice.Changed && ReferenceEquals(u.At, s.Graph) };
        var selected = Commands.Select(s with { Settling = [.. s.Settling.Where(x => !ReferenceEquals(x, u))] }, c.Node);
        var taken = selected with { Choosing = c, Picked = u.Picks, Inspecting = null };
        return u.Answer switch
        {
            // Its rule had arrived, and was waiting for an earlier choice to be written: it is the choice's now, at once.
            { Fault: { } fault } => Failed(taken, u.Picks, fault),
            { } answer => Rule(taken, u.Picks, answer.Rule, answer.Expect, answer.Offered),
            null => taken,
        };
    }

    /// <summary>After the palette adds a node: choosing for its selector with no rule, if it has one, with the picks
    /// made before it was added kept where they are on that selector's shape. Otherwise as it was added.</summary>
    public static AppState Added(AppState before, AppState added, Registry registry) =>
        added.Selected is { } id && before.Graph.Find(id) is null && !ReferenceEquals(before, added)
            ? Start(added, registry, id, picked: before.Picked)
            : added;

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

        // Another click goes on picking: an Enter waiting for the rule is let go, as the picks it was for have gone.
        var clicked = s with { Picked = picked, Choosing = c with { Said = null, Finishing = false, Fault = null, On = on ?? c.On } };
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
        return Known(s with { Picked = picked, Choosing = c with { Said = null, Finishing = false, Fault = null, On = on ?? c.On } }, picked);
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
    /// takes the step away: no step where nothing changed. Where Enter is waiting for it, choosing then ends.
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

        var after = changed with
        {
            Picked = picks,
            Settling = s.Settling,
            Choosing = c with { Changed = stepped, Rule = rule, RuleFor = picks, Offered = offered, Said = c.Said },
        };
        return c.Finishing ? Leave(after) : after;
    }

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

    // The selector written as an edit: the choice's own, so choosing goes on (Rule sets it).
    private static AppState Edited(AppState s, NodeId node, string? parameter, Selector selector) =>
        Commands.Edit(s, s.Graph.Replace(Selectors.With(s.Graph[node], parameter, selector)!));

    /// <summary>
    /// Finding the rule for the picks failed, unexpectedly (a fault in Swarf): the bar says so, with what went wrong, and
    /// the picks are kept by number, which warns, so the maker can still finish, or cancel. Nothing changes if the
    /// picks have changed since.
    /// </summary>
    public static AppState Failed(AppState s, IReadOnlySet<ElementRef> picks, string fault)
    {
        if (s.Choosing is not { } || !ReferenceEquals(s.Picked, picks))
        {
            return s;
        }

        var numbered = SelectorSteps.Numbered(picks.Select(p => p.Index).Order());
        var kept = Rule(s, picks, numbered, null, [numbered]);
        return kept.Choosing is { } c ? kept with { Choosing = c with { Fault = fault } } : kept;
    }

    /// <summary>Whether a rule for the picks is still being found: the one shown is for picks made before.</summary>
    public static bool Pending(AppState s) => s.Choosing is { } c && !ReferenceEquals(c.RuleFor, s.Picked);

    /// <summary>
    /// Finishing (Enter, Done): the rule shown is kept, and the view shows the node's result again. While the rule for
    /// the latest picks is still being found, it says it is finishing, and finishes as soon as the rule arrives
    /// (<see cref="Rule"/>), with no second press: what is kept is always the rule shown.
    /// </summary>
    public static AppState Finish(AppState s) =>
        s.Choosing is not { } c ? s
        : Pending(s) ? s with { Choosing = c with { Finishing = true } }
        : Leave(s);

    /// <summary>Leaves choosing: what doing something else does (selecting another node, measuring). The rule last shown
    /// is kept; one still being found for the latest picks is written when it arrives (<see cref="Ending"/>).</summary>
    public static AppState Leave(AppState s) => s.Choosing is null ? s : s with { Choosing = null, Picked = None, Settling = Ending(s) };

    /// <summary>
    /// What choosing leaves to be settled when it ends: the choices still waiting, and this one too if the rule for
    /// its latest picks is still being found. Everything that ends choosing keeps it this way, so leaving never loses
    /// picks and never makes the maker wait.
    /// </summary>
    public static IReadOnlyList<Unsettled> Ending(AppState s) =>
        s.Choosing is { } c && Pending(s) && s.Picked.Count > 0 && s.Graph.Find(c.Node) is { } place && Selectors.In(place.Node, c.Parameter) is { } holding
            ? [.. s.Settling, new Unsettled(c with { On = Part(s, c) }, s.Picked, s.Graph, holding, s.Document, Remembers(s, c.Node))]
            : s.Settling;

    /// <summary>
    /// What an edit leaves of choosing: an edit of the same node's other inputs (its radius, typed beside the picks)
    /// leaves it on, the picks kept, as a step of its own, after which the choice's next change is a step again;
    /// anything else ends it, keeping the choice (<see cref="Ending"/>).
    /// </summary>
    public static (Choosing? Choosing, IReadOnlyList<Unsettled> Settling) AfterEdit(AppState s, Graph graph)
    {
        if (s.Choosing is not { } c)
        {
            return (null, s.Settling);
        }

        if (s.Graph.Find(c.Node) is { } was && graph.Find(c.Node) is { } now && was.Node.Operation == now.Node.Operation &&
            Equals(Selectors.In(was.Node, c.Parameter), Selectors.In(now.Node, c.Parameter)) && OnlyNode(s.Graph, graph, c.Node))
        {
            return (c with { Changed = false }, s.Settling);
        }

        return (null, Ending(s));
    }

    /// <summary>
    /// The rule found for a set of picks, arrived: written into the choice under way if these are still its picks
    /// (<see cref="Rule"/>, or <see cref="Failed"/> where the search failed), and kept with every choice left with them,
    /// whose records then settle in the order they were left (<see cref="Settle"/>).
    /// </summary>
    public static AppState Arrived(AppState s, IReadOnlySet<ElementRef> picks, Found found, Registry registry)
    {
        var now = found.Fault is { } fault ? Failed(s, picks, fault) : Rule(s, picks, found.Rule, found.Expect, found.Offered);
        if (!now.Settling.Any(u => ReferenceEquals(u.Picks, picks) && u.Answer is null))
        {
            return now;
        }

        return Settle(now with { Settling = [.. now.Settling.Select(u => ReferenceEquals(u.Picks, picks) && u.Answer is null ? u with { Answer = found } : u)] }, registry);
    }

    /// <summary>
    /// Settles the choices left while their rules were being found, in the order they were left: the first, once its
    /// rule has arrived, is written or dropped, then the next, and so on until one whose rule is still to come. A later
    /// choice's rule that arrives first waits, so that the history never depends on which search answered first.
    /// </summary>
    public static AppState Settle(AppState s, Registry registry)
    {
        while (s.Settling.Count > 0 && s.Settling[0] is { Answer: { } found } first)
        {
            s = Write(s with { Settling = [.. s.Settling.Skip(1)] }, first, found, registry);
        }

        return s;
    }

    /// <summary>
    /// Drops the choices left with these picks, unwritten, saying so: the store wouldn't take their rule (it refused the
    /// change, or a fault in Swarf was met writing it, which has been said). The search is not made again, so this is
    /// the end of them; those left after them settle as their rules arrive.
    /// </summary>
    public static AppState Drop(AppState s, IReadOnlySet<ElementRef> picks, Registry registry)
    {
        var dropped = s.Settling.Where(u => ReferenceEquals(u.Picks, picks)).ToList();
        if (dropped.Count == 0)
        {
            return s;
        }

        var left = s with { Settling = [.. s.Settling.Where(u => !ReferenceEquals(u.Picks, picks))] };
        foreach (var u in dropped)
        {
            left = Unkept(left, u, UnkeptWhy.Failed, null);
        }

        return Settle(left, registry);
    }

    /// <summary>
    /// The history's graphs a choice left while its rule was being found is written into, once the rule arrives (settled
    /// on 21 November 2026 by the session directing V1; D7 of docs/format-4.md, C14, C15): the choice's own step and every
    /// graph from it up to and including the one shown, where each still holds for that node and input what the choice
    /// left there; all of them or none. Never the redo line, which is let go, as an edit lets it go (a rule found at
    /// once would have been an edit, and let it go too). Each graph written is put through the check every edit is (it
    /// must still be one Swarf can save). Where it can't be written whole, nothing is, and the maker is told why, truly
    /// (<see cref="UnkeptWhy"/>). The choices left after it, from the same graphs, are told of the graphs written, so
    /// each is written after it, as the maker made them.
    /// </summary>
    private static AppState Write(AppState s, Unsettled u, Found found, Registry registry)
    {
        if (!ReferenceEquals(s.Document, u.Document))
        {
            return Unkept(s, u, UnkeptWhy.AnotherDocument, null);
        }

        var c = u.Choice;
        var expect = u.Remembers ? found.Expect : null;

        // The undo steps, oldest first, then the graph shown.
        var line = new List<Step>(s.History.Undo) { new(s.Graph, s.Told) };
        var shown = line.Count - 1;
        var at = line.FindIndex(step => ReferenceEquals(step.Graph, u.At));
        if (at < 0)
        {
            // Undone: the graph it was left in is to be redone, or was, until an edit let the redo line go. Otherwise it
            // has gone from the front of the undo history, so much having been done since.
            var undone = u.Undone || s.History.Redo.Any(step => ReferenceEquals(step.Graph, u.At));
            return Unkept(s, u, undone ? UnkeptWhy.Undone : UnkeptWhy.Lost, found.Fault);
        }

        var written = new List<Graph>();
        for (var i = at; i <= shown; i++)
        {
            var graph = line[i].Graph;
            if (graph.Find(c.Node) is not { } place || Selectors.In(place.Node, c.Parameter) is not { } now)
            {
                return Unkept(s, u, UnkeptWhy.Gone, found.Fault);
            }

            if (!Still(now, u.Holding))
            {
                return Unkept(s, u, UnkeptWhy.Changed, found.Fault);
            }

            var given = graph.Replace(Selectors.With(place.Node, c.Parameter, Selectors.Make(now.Selects, found.Rule.Bound(now.Of), now.Of, expect))!);
            if (Core.Files.GraphFile.Fault(given, registry) is not null && Core.Files.GraphFile.Fault(graph, registry) is null)
            {
                return Unkept(s, u, UnkeptWhy.Refused, found.Fault);
            }

            written.Add(given);
        }

        var to = new Dictionary<Graph, Graph>(ReferenceEqualityComparer.Instance);
        for (var i = 0; i < written.Count; i++)
        {
            to[line[at + i].Graph] = written[i];
            line[at + i] = line[at + i] with { Graph = written[i] };
        }

        if (!c.Changed)
        {
            // The choice hadn't changed the graph when it was left: its step is new, straight after the graph it was
            // left in, which stays as the step before it.
            line.Insert(at, new Step(u.At, line[at].Told));
            shown++;
        }

        var undo = line.Take(shown).ToList();
        while (undo.Count > Commands.UndoDepth)
        {
            undo.RemoveAt(0);
        }

        var settled = s with
        {
            Graph = line[shown].Graph,
            Told = line[shown].Told,
            History = new History(SchematiqList.Create(undo.ToArray()), SchematiqList.Empty<Step>()),
            // A choice left after this one from a graph just written was left after this choice was made: it is written
            // into the graphs as written, after this one's step.
            Settling = [.. s.Settling.Select(later => to.TryGetValue(later.At, out var graph) ? later with { At = graph } : later)],
        };
        return found.Fault is { } fault ? Unkept(settled, u, UnkeptWhy.Fault, fault) : settled;
    }

    /// <summary>
    /// The choices of a document left behind for another (opened, or started), whose rules were still being found: they
    /// can't be written into a document no longer open, so the maker is told, in the new document's message, what was
    /// lost and how to get it back. Nothing is lost without a word.
    /// </summary>
    public static AppState LeftBehind(AppState before, AppState after)
    {
        var lost = Ending(before).Where(u => ReferenceEquals(u.Document, before.Document)).ToList();
        var kept = after.Settling.Where(u => ReferenceEquals(u.Document, after.Document)).ToList();
        if (lost.Count == 0 && kept.Count == after.Settling.Count)
        {
            return after;
        }

        var left = after with { Settling = kept };
        foreach (var u in lost)
        {
            left = Unkept(left, u, UnkeptWhy.AnotherDocument, null, before.FileName ?? "Untitled");
        }

        return left;
    }

    /// <summary>The choices left, with those left in the graph being undone marked so: if that graph is then let go
    /// from the history, the reason they weren't written is that the maker undid them.</summary>
    public static IReadOnlyList<Unsettled> Undoing(IReadOnlyList<Unsettled> settling, Graph undone) =>
        settling.Any(u => ReferenceEquals(u.At, undone)) ? [.. settling.Select(u => ReferenceEquals(u.At, undone) ? u with { Undone = true } : u)] : settling;

    // Said in the message after an edit: what of a choice left while its rule was being found couldn't be kept, named as
    // the graph it was left in names it (the node may have gone since).
    private static AppState Unkept(AppState s, Unsettled u, UnkeptWhy why, string? fault, string? document = null)
    {
        var unkept = new ChoiceUnkept(u.Choice.Node, Telling.Name(u.At, u.Choice.Node), u.Choice.Selects, u.Picks.Count, why, fault) { Document = document };
        var told = s.Told ?? new Told();
        return s with { Told = told with { Unkept = [.. told.Unkept, unkept] } };
    }

    /// <summary>
    /// Escape, or Cancel: leaves choosing with the selector as choosing found it (<see cref="Choosing.Was"/>), always.
    /// Where the choice's step is the last and began with that selector, it is taken back as undo takes it back, so redo
    /// brings it back again: Esc is a reflex, and a reflex can be taken back. Otherwise (an edit of the node's other
    /// inputs came between, its radius typed, and the steps of the choice before and after it stay in the history) the
    /// selector is put back by an edit of its own, which undo takes back and redo makes again; what was typed stays. A
    /// cancel leaves no choice to settle: a rule still being found for it is let go, and says nothing when it arrives.
    /// </summary>
    public static AppState Cancel(AppState s)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        var left = s with { Choosing = null, Picked = None };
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

        // Out of choosing first, so the edit is no choice's (Commands.Edit would keep one still being found).
        return Commands.Edit(left, s.Graph.Replace(Selectors.With(place.Node, c.Parameter, was)!));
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
