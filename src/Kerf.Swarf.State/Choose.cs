using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// The view choosing for a selector with no rule yet (D7 of docs/format-4.md): which node's, which input's, and what
/// the picks so far make of it. The picks themselves are <see cref="AppState.Picked"/>, on the shape the selector is
/// of; what is stored is never the picks but the rule they make (<see cref="Rule"/>), the one the maker is shown.
/// </summary>
/// <param name="Node">The node the selector is written in.</param>
/// <param name="Parameter">The input it is written into; null for an Edges or a Faces node's own.</param>
/// <param name="Selects">Edges or faces: the only kind a click here picks.</param>
public sealed record Choosing(NodeId Node, string? Parameter, Selects Selects)
{
    /// <summary>Whether choosing has changed the graph yet. Its changes are one undo step: the first pushes the graph
    /// as it was, the rest replace what the first made (<see cref="Choose.Rule"/>).</summary>
    public bool Changed { get; init; }

    /// <summary>The picks <see cref="Rule"/> and <see cref="Offered"/> were found for. While it isn't the very set
    /// picked now, a rule for the new picks is still being found (<see cref="Choose.Pending"/>).</summary>
    public IReadOnlySet<ElementRef>? RuleFor { get; init; }

    /// <summary>The rule the picks make, as the selector now holds it: null with nothing picked.</summary>
    public SelectorSteps? Rule { get; init; }

    /// <summary>Every rule that selects exactly the picks, simplest first (C14), the one chosen among them; or, where
    /// none does, the picks by number alone, which warns.</summary>
    public IReadOnlyList<SelectorSteps> Offered { get; init; } = [];

    /// <summary>Why the last click was refused, in the maker's words; null if it wasn't.</summary>
    public string? Said { get; init; }
}

/// <summary>
/// Choosing in the view (D7 of docs/format-4.md, V1 of its work): a node added with a selector that has no rule, or
/// selected with one, or asked to by "Choose in the view", puts the view in picking for that selector. Each click on
/// the shape the selector is of adds an edge or a face, or takes it away again; the rule that selects exactly the picks
/// is found (by the view, off the UI thread: <see cref="SelectorSearch.Suggest"/>) and written into the selector at
/// once, so the node's result follows the choice, and shown beside the picks with the other rules they could be.
/// Finishing keeps the rule; <see cref="Cancel"/> leaves the selector with nothing chosen. All the choice's changes
/// to the graph are one undo step.
/// <para>
/// <b>Who a click belongs to.</b> In sketch mode, the sketch's; otherwise, while choosing, the choice's
/// (<see cref="Click"/>); otherwise it picks, and what is picked is measured. Choosing never starts in sketch mode,
/// and entering sketch mode, any edit but the choice's own, undo, redo and selecting another node all end it.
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
    /// Starts choosing in the view for a node's selector with no rule yet (<see cref="Unchosen"/>, or the one in
    /// <paramref name="parameter"/>), selecting the node. Picks given that are all on the shape the selector is of, and
    /// of its kind, are kept as the first picks (made before the node was added); any others are let go. Nothing
    /// changes where there is no such selector, or in sketch mode, whose clicks are the sketch's.
    /// </summary>
    public static AppState Start(AppState s, Registry registry, NodeId node, string? parameter = null, IReadOnlySet<ElementRef>? picked = null)
    {
        if (s.Sketching is not null || s.Graph.Find(node) is not { } place)
        {
            return s;
        }

        (string? Parameter, Selector Selector)? found = parameter is null
            ? Unchosen(s.Graph, registry, place.Node)
            : Selectors.In(place.Node, parameter) is { Steps: null } given && given.Of is not Missing ? (parameter, given) : null;
        if (found is not { } chosen)
        {
            return s;
        }

        var choosing = new Choosing(node, chosen.Parameter, chosen.Selector.Selects);
        var selected = Commands.Select(s, node);
        var kept = picked is { Count: > 0 } && Source(selected, choosing) is { } source && picked.All(p => p.Item == source.Value && p.Kind == KindOf(choosing.Selects))
            ? picked
            : None;
        return selected with
        {
            Choosing = choosing with { RuleFor = kept.Count == 0 ? kept : null },
            Picked = kept,
            Inspecting = null,
        };
    }

    /// <summary>After the palette adds a node: choosing for its selector with no rule, if it has one, with the picks
    /// made before it was added kept where they are on that selector's shape. Otherwise as it was added.</summary>
    public static AppState Added(AppState before, AppState added, Registry registry) =>
        added.Selected is { } id && before.Graph.Find(id) is null && !ReferenceEquals(before, added)
            ? Start(added, registry, id, picked: before.Picked)
            : added;

    /// <summary>Selects a node as the maker does (the graph, the keys, the problems list), and goes straight to
    /// choosing if it has a selector with no rule yet: a node left with nothing chosen is picked for when it is come
    /// back to.</summary>
    public static AppState Select(AppState s, Registry registry, NodeId? id)
    {
        var selected = Commands.Select(s, id);
        return id is { } node && selected.Choosing?.Node != node && selected.Sketching is null && selected.Graph.Find(node) is { } place &&
               Unchosen(selected.Graph, registry, place.Node) is not null
            ? Start(selected, registry, node)
            : selected;
    }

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

    /// <summary>
    /// A click on the view while choosing: the edge or face clicked is added to the picks, or taken from them if it was
    /// picked already. A click on another shape, or on the wrong kind of element, is refused, and why is said beside the
    /// picks; a click on nothing changes nothing, so a stray click never loses a choice.
    /// </summary>
    public static AppState Click(AppState s, ElementRef? element)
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

        return s with { Picked = picked, Choosing = c with { Said = null } };
    }

    /// <summary>A box drawn while choosing: what it holds of the right kind on the shape is added to the picks; if it
    /// holds nothing that can be, that is said.</summary>
    public static AppState Box(AppState s, IReadOnlySet<ElementRef> box)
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

        return s with { Picked = s.Picked.Concat(fits).ToHashSet(), Choosing = c with { Said = null } };
    }

    /// <summary>
    /// The rule found for a set of picks written into the selector, with what it selects now (<paramref name="expect"/>:
    /// picks are made on the shape, so what they select is known) and the other rules they could be. Nothing changes if
    /// the picks have changed since (the rule is for picks no longer there). No picks is no rule: nothing chosen. Each
    /// change is the same undo step as the first: undoing a finished choice gives back the node as it was added.
    /// </summary>
    public static AppState Rule(AppState s, IReadOnlySet<ElementRef> picks, SelectorSteps? rule, Expectation? expect, IReadOnlyList<SelectorSteps> offered)
    {
        if (s.Choosing is not { } c || !ReferenceEquals(s.Picked, picks) || s.Graph.Find(c.Node) is not { } place ||
            Selectors.In(place.Node, c.Parameter) is not { } selector)
        {
            return s;
        }

        // A suggestion's faces (an "of" step) are of the shape picked on, which is the selector's own.
        var changed = Commands.SetSteps(s, c.Node, c.Parameter, rule?.Bound(selector.Of), rule is null ? null : expect);
        var edited = !ReferenceEquals(changed.Graph, s.Graph);
        if (edited && c.Changed)
        {
            changed = changed with { History = s.History };
        }

        return changed with
        {
            Picked = picks,
            Choosing = c with { Changed = c.Changed || edited, Rule = rule, RuleFor = picks, Offered = offered, Said = null },
        };
    }

    /// <summary>Whether a rule for the picks is still being found: the one shown is for picks made before.</summary>
    public static bool Pending(AppState s) => s.Choosing is { } c && !ReferenceEquals(c.RuleFor, s.Picked);

    /// <summary>
    /// Finishing (Enter, Done): the rule shown is kept, and the view shows the node's result again. While the rule for
    /// the latest picks is still being found, finishing waits, and says so: what is kept is always the rule shown.
    /// </summary>
    public static AppState Finish(AppState s) =>
        s.Choosing is not { } c ? s
        : Pending(s) ? s with { Choosing = c with { Said = StillFinding } }
        : Leave(s);

    /// <summary>What finishing says while the rule for the latest picks is still being found.</summary>
    public const string StillFinding = "Still finding the rule for these picks: a moment, then finish.";

    /// <summary>Leaves choosing, keeping whatever the selector holds now (the rule last shown): what doing something
    /// else does (selecting another node, measuring).</summary>
    public static AppState Leave(AppState s) => s.Choosing is null ? s : s with { Choosing = null, Picked = None };

    /// <summary>
    /// Escape: leaves choosing with nothing chosen, the selector as it was when choosing started; what choosing changed
    /// is taken back without a redo step, as if it hadn't been. (Any other edit ends choosing first, so the step on top
    /// of the undo list is the choice's own.)
    /// </summary>
    public static AppState Cancel(AppState s)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        var left = s with { Choosing = null, Picked = None };
        if (!c.Changed || !s.CanUndo)
        {
            return left;
        }

        var before = s.History.Undo[^1];
        return left with
        {
            Graph = before.Graph,
            History = new History(s.History.Undo.RemoveAt(s.History.Undo.Count - 1), s.History.Redo),
            Told = before.Told,
        };
    }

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
}
