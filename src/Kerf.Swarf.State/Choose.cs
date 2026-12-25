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

    /// <summary>The rule the picks make, as the selector now holds it: null with nothing picked. Found with each pick,
    /// as part of it, so it is always the rule for the picks as they are.</summary>
    public SelectorSteps? Rule { get; init; }

    /// <summary>Every rule that selects exactly the picks, simplest first (C14), the one chosen among them; or, where
    /// none does, the picks by number alone, which warns.</summary>
    public IReadOnlyList<SelectorSteps> Offered { get; init; } = [];

    /// <summary>What the last click, or the start, left out and why, in the maker's words; null if nothing.</summary>
    public string? Said { get; init; }

    /// <summary>The selector as choosing found it: what Esc puts back, and, where it had a rule, what picks unchanged
    /// keep (Enter with the picks it began with changes nothing).</summary>
    public Selector? Was { get; init; }

    /// <summary>For an axis taken from an edge or a face: which way it pointed as choosing found it, put back with it.</summary>
    public Argument? Points { get; init; }

    /// <summary>The picks choosing began with: what <see cref="Was"/>'s rule selected, where it had one; else none.</summary>
    public IReadOnlySet<ElementRef> Began { get; init; } = new HashSet<ElementRef>();

    /// <summary>The shape the picks are on, as the view showed it: when choosing began (for a node just added, the shape
    /// its input had in the view before the add, <see cref="Choose.Added"/>; for a selector with a rule, the shape it
    /// selects of), then where each pick was made. It is shown to pick on, and the rule found on it, even while the graph
    /// is worked out again after a change, or straight after adding, when the shape isn't known afresh yet
    /// (<see cref="Choose.Part"/>). Null only where the view had no shape to show either.</summary>
    public ModelShape? On { get; init; }

    /// <summary>Finding the rule failed, unexpectedly: what went wrong, for the bar to say (whose it is,
    /// <see cref="FaultWhose"/>); the picks are then kept by number, which warns. Null if it didn't.</summary>
    public string? Fault { get; init; }

    /// <summary>Whose failure <see cref="Fault"/> is, by Kerf's marks (C10, <see cref="Choose.Whose"/>): Swarf's (or one
    /// whose fault can't be told), a bug in Kerf, or Kerf's refusal.</summary>
    public Core.FaultOf FaultWhose { get; init; } = Core.FaultOf.Swarf;
}

/// <summary>
/// Choosing in the view (D7 of docs/format-4.md, V1 of its work): a node added with a selector that has no rule, or
/// asked to by "Choose in the view", puts the view in picking for that selector. Each click on the shape the selector
/// is of adds an edge or a face, or takes it away again; the rule that selects exactly the picks is found there and
/// then (<see cref="SelectorSearch.Suggest"/>) and written into the selector by the same command, so the node's result
/// follows the choice, and shown beside the picks with the other rules they could be. Enter or Done keeps the rule;
/// <see cref="Cancel"/> puts the selector back as choosing found it. All the choice's changes to the graph are one undo
/// step. What is kept is always the rule the maker saw, and nothing picked is lost without a word.
/// <para>
/// <b>The rule is found at the pick itself</b> (D7 of docs/format-4.md, settled 21 November 2026): a pick and its rule
/// are one command, so between two commands the graph holds exactly what the bar shows, and nothing about a choice is
/// ever still to come. The search takes 3 to 25 ms on the largest examples; on a very large solid a pick takes as long
/// as its search, which is known and accepted.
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
    /// (made before the node was added), their rule found there and then, and any others are named, with why they were
    /// left out. Nothing changes where there is no such selector, where nothing can be picked (<see cref="CannotStart"/>),
    /// in sketch mode, or where a rule's selection isn't worked out yet.
    /// </summary>
    /// <param name="on">The shape the picks given were made on, as the view showed it: what their rule is found on until
    /// the graph's evaluation gives the selector its shape.</param>
    /// <param name="search">The search for the picks' rule (<see cref="SelectorSearch.Suggest"/> if not given; the store's
    /// <see cref="AppStore.Search"/>, which a test can replace).</param>
    public static AppState Start(AppState s, Registry registry, NodeId node, string? parameter = null, IReadOnlySet<ElementRef>? picked = null, ModelShape? on = null,
                                 Search? search = null)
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

        // Choosing for another selector ends this choice, keeping the rule shown, as any way out does.
        var choosing = new Choosing(node, chosen.Parameter, chosen.Selector.Selects) { Was = chosen.Selector, Points = AxisWays.PointsOf(s.Graph[node], chosen.Parameter), On = Answered(s, node, chosen.Selector) ? Part(s, node, chosen.Selector) : on };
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
                Choosing = choosing with { Began = now.Picks, Rule = rule, Offered = [rule], On = now.Part },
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

        var started = selected with { Choosing = choosing with { Said = said }, Picked = kept, Inspecting = null };
        if (kept.Count > 0 && Part(started, started.Choosing!) is null)
        {
            // Picked on a shape shown while it was still being worked out (another preview's, say): what they were picked
            // on can't be known, so they aren't taken, and that is said.
            var what = Plural(chosen.Selector.Selects);
            return started with
            {
                Picked = None,
                Choosing = started.Choosing! with { Said = $"The {kept.Count} {(kept.Count == 1 ? what[..^1] : what)} picked before adding were picked while the shape was still being worked out, so they aren't taken: pick them again once it is shown." },
            };
        }

        return kept.Count == 0 ? started : Found(started, kept, search);
    }

    // Whether a selector is still what choosing found it: the same, or the same with what it selects filled in since.
    private static bool Still(Selector now, Selector held) => Equals(now, held) || Selectors.SameButFilled(now, held);

    /// <summary>After the palette adds a node: choosing for its selector with no rule, if it has one, with the picks
    /// made before it was added kept where they are on that selector's shape, and their rule found there and then: the
    /// add's step, then the choice's. Otherwise as it was added. The shape picked on is, until the graph's evaluation
    /// gives it afresh, the one the node's input had in the view before the add (<see cref="Choosing.On"/>), so it is
    /// shown at once, and a click straight away picks and finds its rule on what the view showed.</summary>
    public static AppState Added(AppState before, AppState added, Registry registry, Search? search = null) =>
        added.Selected is { } id && before.Graph.Find(id) is null && !ReferenceEquals(before, added)
            ? Start(added, registry, id, picked: before.Picked, on: PickedOn(before) ?? InputOn(before, added, registry, id), search: search)
            : added;

    // The shape picks made before a node was added are on: the result of the node they name, as the view showed it then
    // (the graph's new evaluation hasn't given the new node's selector its shape yet). Null if they name more than one,
    // or where the results before the add were stale (another preview's, still being worked out): nothing is carried.
    private static ModelShape? PickedOn(AppState before) =>
        !before.Stale && before.Picked.Select(p => p.Item).Distinct().ToList() is [var item] && before.Graph.Find(new NodeId(item)) is not null
            ? Shown.ShapeOf(OffValue.Shown(before.ResultOf(new NodeId(item))))
            : null;

    // The shape a node just added picks on, as the state before the add had it: the result of the node its selector is of,
    // which the add didn't change (it is above the new node). Null where there is none, or it wasn't worked out, or the
    // results before the add were stale (another preview's, still being worked out): only current results are carried.
    private static ModelShape? InputOn(AppState before, AppState added, Registry registry, NodeId id) =>
        !before.Stale && added.Graph.Find(id) is { } place && Unchosen(added.Graph, registry, place.Node) is { } chosen &&
        Source(added, new Choosing(id, chosen.Parameter, chosen.Selector.Selects)) is { } source && before.Graph.Find(source) is not null
            ? Shown.ShapeOf(OffValue.Shown(before.ResultOf(source)))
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
            PathReference path => References.Whole(s.Graph, path),
            _ => null,
        };
    }

    /// <summary>The shape the choice's picks are on: once the evaluation has answered for the selector (and its results
    /// are current, <see cref="AppState.Stale"/>), its answer, a shape or nothing (an error); until then, the one the view
    /// showed (<see cref="Choosing.On"/>); null while neither is known.</summary>
    public static ModelShape? Part(AppState s, Choosing c) =>
        s.Graph.Find(c.Node) is { } place && Selectors.In(place.Node, c.Parameter) is { } selector
            ? Answered(s, c.Node, selector) ? Part(s, c.Node, selector) : c.On
            : c.On;

    // The evaluation's answer for a selector's shape, from current results only.
    private static ModelShape? Part(AppState s, NodeId node, Selector selector) => s.Stale ? null : Shown.SolidOf(s, node, selector)?.Part;

    // Whether the evaluation has answered for this very selector (a shape, or an error), in results that are current.
    private static bool Answered(AppState s, NodeId node, Selector selector) => Shown.Answered(s, node, selector);

    /// <summary>Why there is nothing to pick on yet, in the maker's words, for the bar and for a click meanwhile; null
    /// where there is a shape.</summary>
    public static string? NoShape(AppState s, Choosing c)
    {
        if (Part(s, c) is not null)
        {
            return null;
        }

        var what = Plural(c.Selects);
        return s.Evaluating
            ? $"The shape to pick on is still being worked out: a moment, then click the {what}."
            : $"There is no shape to pick on: what the {what} are of gave none, so a click picks nothing. Its problem says why; or choose a rule in the inspector.";
    }

    /// <summary>
    /// The evaluation's answer, told to a choice (<see cref="Commands.WithResults"/>): once it has answered for the shape
    /// the selector is of, in current results, that answer is what is picked on from then (<see cref="Choosing.On"/>
    /// follows it). Where picks were made already on another shape (other edges, other numbers; or none now, an error),
    /// choosing ends, keeping the rule, as an edit elsewhere ends it, and that is said (<see cref="Moved"/>). With no
    /// picks yet, choosing goes on with the shape answered.
    /// </summary>
    public static AppState Answer(AppState s)
    {
        if (s.Choosing is not { } c || s.Graph.Find(c.Node) is not { } place || Selectors.In(place.Node, c.Parameter) is not { } selector ||
            !Answered(s, c.Node, selector))
        {
            return s;
        }

        var part = Part(s, c.Node, selector);
        if (ReferenceEquals(part, c.On))
        {
            return s;
        }

        if (s.Picked.Count > 0 && c.On is { } on && (part is null || !SameNumbering(on, part)))
        {
            return Ended(s);
        }

        return s with { Choosing = c with { On = part } };
    }

    /// <summary>Where the evaluation's answer ended a choice (<see cref="Answer"/>: the shape picked on changed under it),
    /// what the maker is told, once; null for any other change.</summary>
    public static string? Moved(AppState before, AppState after)
    {
        if (before.Choosing is not { } c || before.Picked.Count == 0 || after.Choosing is not null || !ReferenceEquals(before.Graph, after.Graph) ||
            ReferenceEquals(before.Results, after.Results))
        {
            return null;
        }

        var name = Name(after.Graph, c.Node);
        var what = Plural(c.Selects);
        return $"The shape {name}'s {what} are of changed while you were picking them (it was worked out again), so choosing ended, keeping the rule " +
               $"the picks made. If it no longer selects the {what} you meant, select {name} and press Choose in the view to pick again.";
    }

    // Whether two shapes number their edges and faces alike: the same counts, each at the same place. Picks are numbers,
    // so a shape worked out again to the same geometry keeps them; any other is another shape for them.
    private static bool SameNumbering(ModelShape a, ModelShape b)
    {
        static bool Near(Kerf.Geometry.Point3D p, Kerf.Geometry.Point3D q) => Math.Abs(p.X - q.X) < 1e-6 && Math.Abs(p.Y - q.Y) < 1e-6 && Math.Abs(p.Z - q.Z) < 1e-6;
        var (ae, be, af, bf) = (a.Edges(), b.Edges(), a.Faces(), b.Faces());
        return ae.Count == be.Count && af.Count == bf.Count &&
               ae.Zip(be).All(p => Near(p.First.Center(), p.Second.Center())) && af.Zip(bf).All(p => Near(p.First.Center(), p.Second.Center()));
    }

    /// <summary>
    /// A click on the view while choosing: the edge or face clicked is added to the picks, or taken from them if it was
    /// picked already, and the rule the picks now make is found and written in, all in this one command. A click on
    /// another shape, or on the wrong kind of element, is refused, and why is said beside the picks; a click on nothing
    /// changes nothing, so a stray click never loses a choice.
    /// </summary>
    /// <param name="on">The shape the view showed the click on, where it is the choice's: what the rule is found on.</param>
    /// <param name="search">The search, as for <see cref="Start"/>.</param>
    public static AppState Click(AppState s, ElementRef? element, ModelShape? on = null, Search? search = null)
    {
        if (s.Choosing is not { } c || element is not { } e)
        {
            return s;
        }

        var corner = e.Kind == ElementKind.Vertex && TakesCorners(s, c);
        if (Refusal(s, c, e, corner) is { } why)
        {
            return s with { Choosing = c with { Said = why } };
        }

        if (corner)
        {
            var seen = c with { On = s.Stale ? c.On : on ?? c.On };
            if (NoShape(s, seen) is not null || Part(s, seen) is not { } part)
            {
                return s; // it waits for the shape, as any click does
            }

            var edges = EdgesAt(s, seen, part, e.Index);
            return edges.Count == 0 ? s with { Choosing = c with { Said = "No edge ends at that corner, so there is none to remember it by." } }
                : Found(s with { Picked = edges, Choosing = seen with { Said = null, Fault = null, FaultWhose = Core.FaultOf.Swarf } }, edges, search);
        }

        // The shape the view showed the click on stands in until the evaluation answers, but never from stale results.
        var shown = c with { On = s.Stale ? c.On : on ?? c.On };
        if (NoShape(s, shown) is not null)
        {
            // A click waits for the shape: the bar's own line says why (ChoosingBar, NoShape), for exactly as long as
            // there is none, so nothing of the wait is left behind once the shape is answered.
            return s;
        }

        var picked = new HashSet<ElementRef>(s.Picked);
        if (!picked.Remove(e))
        {
            picked.Add(e);
        }

        var clicked = s with { Picked = picked, Choosing = shown with { Said = null, Fault = null, FaultWhose = Core.FaultOf.Swarf } };
        return Found(clicked, picked, search);
    }

    /// <summary>Whether what is being chosen says a corner of a curve (<see cref="Parameter.CornerOf"/>), so that the corner itself
    /// can be clicked.</summary>
    public static bool TakesCorners(AppState s, Choosing c) => CurveInput(s, c) is not null;

    private static string? CurveInput(AppState s, Choosing c) => c.Parameter is { } name && s.Graph.Find(c.Node) is { } place
        ? Commands.OperationOf(s.Graph, Registry.Default, place.Node.Operation)?.Parameter(name)?.CornerOf : null;

    // The edges that say a corner clicked. Two that meet there have no rule but their numbers, which an edit may give to others; so
    // one edge that ends there and nowhere else on the curve, where there is one, as a box's upright edge does at its rim's corner.
    private static HashSet<ElementRef> EdgesAt(AppState s, Choosing c, ModelShape part, int vertex)
    {
        var (corners, edges, item) = (part.Vertices(), part.Edges(), Source(s, c)!.Value.Value);
        if (vertex < 0 || vertex >= corners.Count)
        {
            return [];
        }

        var at = corners[vertex].Point;
        bool There(Kerf.Geometry.Point3D p) => p.DistanceTo(at) < 1e-4;
        var ending = Enumerable.Range(0, edges.Count).Where(k => There(edges[k].StartPoint()) || There(edges[k].EndPoint())).ToList();
        object? curve = Guides.Value(s, c.Node, s.Graph.Find(c.Node)?.Node.Arguments.GetValueOrDefault(CurveInput(s, c)!)) switch
        {
            CurveValue made => made.Segments,
            EdgesValue picked => picked.Edges,
            SketchValue sketch => sketch.Sketch,
            _ => null,
        };
        bool Says(int k) => curve is not null && SpaceCurves.StartOf(curve, new List<Kerf.Topology.Edge> { edges[k] }) is { } start && There(start);
        var alone = ending.Where(Says).Take(1).ToList();
        return [.. (alone.Count > 0 ? alone : ending).Select(k => new ElementRef(item, ElementKind.Edge, k))];
    }

    /// <summary>A box drawn while choosing: what it holds of the right kind on the shape goes into the picks as
    /// <paramref name="combine"/> has it (the view's rule by the keys held: replaced, added to or toggled; added to where
    /// none is given); if it holds nothing that can be, that is said and nothing changes. The picks' rule is found as for
    /// a click.</summary>
    public static AppState Box(AppState s, IReadOnlySet<ElementRef> box, ModelShape? on = null, Search? search = null,
                               Func<IReadOnlyCollection<ElementRef>, IReadOnlyList<ElementRef>, IEnumerable<ElementRef>>? combine = null)
    {
        if (s.Choosing is not { } c || box.Count == 0)
        {
            return s;
        }

        var shown = c with { On = s.Stale ? c.On : on ?? c.On };
        if (NoShape(s, shown) is not null)
        {
            return s; // as for a click
        }

        var fits = box.Where(e => Refusal(s, c, e) is null).ToList();
        if (fits.Count == 0)
        {
            // Only the other kind caught (faces, where edges are wanted): said for a box; else why the wanted kind caught
            // can't be picked (another shape's).
            var wanted = KindOf(c.Selects);
            var said = box.All(e => e.Kind != wanted)
                ? $"{Capital(Name(s.Graph, c.Node))} takes {Plural(c.Selects)}: the box caught " +
                  $"{string.Join(" and ", box.GroupBy(e => e.Kind).OrderBy(g => g.Key).Select(g => $"{g.Count()} {Noun(g.Key, g.Count())}"))} " +
                  $"and no {Plural(c.Selects)}. Drag it over {Plural(c.Selects)}, or click them."
                : Refusal(s, c, box.Where(e => e.Kind == wanted).OrderBy(e => e.Item, StringComparer.Ordinal).ThenBy(e => e.Index).First());
            return s with { Choosing = c with { Said = said } };
        }

        var picked = (combine?.Invoke(s.Picked, fits) ?? s.Picked.Concat(fits)).ToHashSet();
        return Found(s with { Picked = picked, Choosing = shown with { Said = null, Fault = null, FaultWhose = Core.FaultOf.Swarf } }, picked, search);
    }

    /// <summary>Picks taken all at once by a command (<see cref="SmoothRuns"/>), their rule found as for a click, with what the command has to say.</summary>
    internal static AppState Taken(AppState s, IReadOnlySet<ElementRef> picked, string? said, Search? search) => s.Choosing is not { } c ? s
        : Found(s with { Picked = picked, Choosing = c with { Said = said, Fault = null, FaultWhose = Core.FaultOf.Swarf } }, picked, search);

    /// <summary>The search for the rule a set of picks makes: every rule that selects exactly them on the shape, simplest
    /// first (<see cref="SelectorSearch.Suggest"/>).</summary>
    public delegate IReadOnlyList<SelectorSteps> Search(ModelShape part, Selects selects, int[] picks);

    /// <summary>The search itself, as every pick makes it but in a test.</summary>
    public static IReadOnlyList<SelectorSteps> Suggest(ModelShape part, Selects selects, int[] picks) => SelectorSearch.Suggest(part, selects, picks);

    /// <summary>
    /// The rule for the picks found and written in, as part of the pick that made them. Picks back to none, or back to
    /// those choosing began with, need no search: none is nothing chosen, and the first are the rule it began with.
    /// Otherwise every rule that selects exactly the picks is offered, the simplest kept; where none does, their numbers,
    /// the last resort, which always warns (C14). If the search fails, or the shape the picks are on isn't known, the
    /// picks are kept by number, saying why (<see cref="Failed"/>). The search runs on the thread the store runs on: on
    /// a very large solid the pick takes as long as it does (D7).
    /// </summary>
    private static AppState Found(AppState s, IReadOnlySet<ElementRef> picked, Search? search)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        if (picked.Count == 0)
        {
            return Rule(s, picked, null, null, []);
        }

        if (c.Was is { Steps: { } began } was && picked.SetEquals(c.Began))
        {
            return Rule(s, picked, began, was.Expect, [began]);
        }

        if (Part(s, c) is not { } part)
        {
            // Every way of picking records the shape picked on, so this is a fault in Swarf.
            return Failed(s, picked, "the shape they were picked on wasn't known, so their rule couldn't be found");
        }

        int[] numbers = [.. picked.Select(p => p.Index).Order()];
        IReadOnlyList<SelectorSteps> rules;
        try
        {
            rules = (search ?? Suggest)(part, c.Selects, numbers);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The search failing, however it fails, has a place to be said: beside the picks, which are kept by number so
            // the maker can still finish or cancel. Whose failure it is goes by Kerf's marks (C10): a bug in Kerf met by
            // the search (a box it read) is said as Kerf's, Kerf's refusal in Swarf's words, and anything else as a fault
            // in Swarf, as before.
            var whose = Whose(e);
            return Failed(s, picked, Detail(e, whose), whose);
        }

        // Picks that are exactly what the shape's own operation made are offered that rule first (F14): it names no place
        // or size, so a change above that moves or resizes them leaves it selecting the same ones. Only of a node, by
        // reference: the step names a node.
        if (s.Graph.Find(c.Node) is { } holder && Selectors.In(holder.Node, c.Parameter) is { Of: NodeReference of } && Source(s, c) == of.Node)
        {
            rules = Selectors.MadeByFirst(s, of.Node, part, c.Selects, numbers, rules);
        }

        rules = SmoothRuns.First(picked, part, c.Selects, numbers, rules);
        IReadOnlyList<SelectorSteps> offered = rules.Count > 0 ? rules : [SelectorSteps.Numbered(numbers)];
        return Rule(s, picked, offered[0], Selectors.Picked(part, c.Selects, offered[0]), offered);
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

        // Inside a loop or a function, what it selects is remembered for the instance shown, the one picked on (C14;
        // Cases.Kept puts it there).
        // A suggestion's faces (an "of" step) are of the shape picked on, which is the selector's own.
        var bound = rule?.Bound(selector.Of);
        var changed = Equals(bound, selector.Steps) && (rule is null || Equals(expect, selector.Expect))
            ? s
            : Edited(s, c.Node, c.Parameter, Selectors.Make(selector.Selects, bound, selector.Of, expect), picks.Count > 0 && picks.SetEquals(c.Began) ? c.Points : null);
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
            Choosing = c with { Changed = stepped, Rule = rule, Offered = offered, Said = c.Said },
        };
    }

    private static AppState Ended(AppState s) => s with { Choosing = null, Picked = None };

    /// <summary>
    /// Whether a state is a choice's later change, which replaces the choice's one undo step (<see cref="Rule"/>) and so
    /// is an edit though it pushes no step (the store's edit check, <see cref="AppStore.IsEdit"/>): choosing for the same
    /// selector before and after, its step made already, the choice itself changed by the command, and the graph changed
    /// in that node alone. Nothing else that leaves the history as it was (a fill, <see cref="Selectors.Filled"/>) is.
    /// </summary>
    public static bool Replaces(AppState before, AppState after) =>
        before.Choosing is { Changed: true } was && after.Choosing is { Changed: true } now && !ReferenceEquals(was, now) &&
        was.Node == now.Node && was.Parameter == now.Parameter && before.Graph.Find(now.Node) is { } then && after.Graph.Find(now.Node) is { } changed &&
        then.Node.Operation == changed.Node.Operation && OnlyNode(before.Graph, after.Graph, now.Node);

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
    // An axis's way is said anew of what is chosen (AxisWays), as any pick of one says it: but for the very edge or face choosing
    // began with, picked back or found by another rule, whose way (`points`) comes back with it, so the part never jumps.
    private static AppState Edited(AppState s, NodeId node, string? parameter, Selector selector, Argument? points) =>
        Commands.Edit(s with { Choosing = null }, s.Graph.Replace(Selectors.With(s.Graph[node], parameter, selector)! is var with && points is not null
            ? AxisWays.Pointing(with, parameter, points) : AxisWays.PickedAnew(with, parameter)));

    /// <summary>
    /// Finding the rule for the picks failed, unexpectedly (a fault in Swarf): the picks are kept by number, which warns,
    /// as one ordinary step, the choice's own, so the maker can still finish or cancel. The bar says so while choosing,
    /// with what went wrong, and the message of that step says it once (<see cref="Told.Kept"/>), beside what the step
    /// said besides: no later step inherits it, and a later pick whose rule is found takes it away.
    /// </summary>
    private static AppState Failed(AppState s, IReadOnlySet<ElementRef> picks, string fault, Core.FaultOf whose = Core.FaultOf.Swarf)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        var numbered = SelectorSteps.Numbered([.. picks.Select(p => p.Index).Order()]);
        var kept = Rule(s, picks, numbered, null, [numbered]);
        // Added to what the step says besides (what the add before the choice said, which the choice's step carries): a
        // failed search is news of its own, never in place of the step's other news.
        var told = (kept.Told ?? new Told()) with { Kept = new ChoiceKept(c.Node, Telling.Name(s.Graph, c.Node), c.Selects, picks.Count, fault, whose) };
        return kept.Choosing is { } now ? kept with { Choosing = now with { Fault = fault, FaultWhose = whose }, Told = told } : kept;
    }

    /// <summary>
    /// Whose a failure of the search for a rule is (C10): Kerf's bug by Kerf's marks or its kind
    /// (<see cref="Core.KerfFaults.Threw(Exception, bool)"/>, at a catch that took everything); Kerf's refusal only where
    /// Kerf marked it so; one thrown inside Kerf that Kerf doesn't mark (a plain <c>InvalidOperationException</c> or
    /// argument exception, which may be a refusal or a bug) whose fault can't be told, to be reported, as the evaluator
    /// says it (<c>Evaluator.Failure</c>); else Swarf's, or one this build can't place.
    /// </summary>
    public static Core.FaultOf Whose(Exception e) => Core.KerfFaults.Threw(e, asWas: true) switch
    {
        Core.KerfThrew.Bug => Core.FaultOf.KerfBug,
        Core.KerfThrew.Refusal => MarkedRefusal(e) ? Core.FaultOf.KerfRefused : Core.FaultOf.Unknown,
        _ => Core.KerfFaults.Whose(e) == Core.FaultOf.Unknown ? Core.FaultOf.Unknown : Core.FaultOf.Swarf,
    };

    // Whether Kerf marked a refusal as its own: Kerf.Modeling's failure, or the kernel's argument error (Core.KerfMarks).
    // One it doesn't mark would read as a fault (kerf.engine-fault), so it is never said as Kerf refusing.
    private static bool MarkedRefusal(Exception e) => e is ModelingException || Core.KerfMarks.Marked(e);

    /// <summary>What the bar and the step's message say of a failed search, after "Swarf couldn't find the rule …": whose
    /// it is, and whether to report it (<see cref="Reported"/>).</summary>
    public static string FaultSaid(Core.FaultOf whose) => whose switch
    {
        Core.FaultOf.KerfBug => "because of a fault in Kerf, the modelling library Swarf is built on (a bug in Kerf), not in your picks; please report it",
        Core.FaultOf.KerfRefused => "as Kerf refused something the search asked of it, so whether a rule selects exactly these isn't known",
        Core.FaultOf.Unknown => "which is a fault in Swarf or in Kerf (Swarf can't tell which here); please report it",
        _ => "which is a fault in Swarf; please report it",
    };

    /// <summary>Whether a failed search is a fault to report (Report a problem… offered where it is said): all but Kerf's
    /// refusal.</summary>
    public static bool Reported(Core.FaultOf whose) => whose != Core.FaultOf.KerfRefused;

    // The failure's detail, in brackets after the words: Kerf's own codes where it is Kerf's (its words are never a message,
    // D17), else the exception's type and words, as before.
    private static string Detail(Exception e, Core.FaultOf whose)
    {
        if (whose is not (Core.FaultOf.KerfBug or Core.FaultOf.KerfRefused))
        {
            return $"{e.GetType().Name}: {e.Message}";
        }

        IReadOnlyList<Kerf.Diagnostic> said = e switch
        {
            Core.KerfFaulted f => f.Faults.Count > 0 ? f.Faults : f.Diagnostics,
            ModelingException m => [.. m.Diagnostics.Where(d => d.IsError)],
            _ => [Core.KerfMarks.DiagnosticOf(e)],
        };
        return string.Join(", ", said.Select(d => d.Code.Value).Distinct(StringComparer.Ordinal));
    }

    /// <summary>Enter, or Done: the rule shown is kept, and the view shows the node's result again.</summary>
    public static AppState Finish(AppState s) => s.Choosing is null ? s : Ended(s);

    /// <summary>Leaves choosing: what doing something else does (pinning a measurement, I). The rule shown is kept, as by <see cref="Finish"/>.</summary>
    public static AppState Leave(AppState s) => Finish(s);

    /// <summary>
    /// What an edit leaves of choosing: an edit of the same node's other inputs (its radius, typed beside the picks)
    /// leaves it on, the picks kept, as a step of its own, after which the choice's next change is a step again;
    /// anything else ends it, keeping the rule in.
    /// </summary>
    public static Choosing? AfterEdit(AppState s, Graph graph) =>
        s.Choosing is { } c && OthersOnly(s, c, graph) ? c with { Changed = false } : null;

    // Whether an edit changes only the choosing node's other inputs: its operation and the selector the same.
    private static bool OthersOnly(AppState s, Choosing c, Graph graph) =>
        s.Graph.Find(c.Node) is { } was && graph.Find(c.Node) is { } now && was.Node.Operation == now.Node.Operation &&
        Equals(Selectors.In(was.Node, c.Parameter), Selectors.In(now.Node, c.Parameter)) && OnlyNode(s.Graph, graph, c.Node);

    /// <summary>
    /// Escape, or Cancel: leaves choosing with the selector as choosing found it (<see cref="Choosing.Was"/>), always.
    /// Where the choice's step is the last and began with that selector, it is taken back as undo takes it back, so redo
    /// brings back the rule last shown: Esc is a reflex, and a reflex can be taken back. Otherwise (an edit of the node's
    /// other inputs came between, its radius typed, and the steps of the choice before and after it stay in the history)
    /// the selector is put back by an edit of its own, which undo takes back, to the rule last shown, and redo makes
    /// again; what was typed stays.
    /// </summary>
    public static AppState Cancel(AppState s)
    {
        if (s.Choosing is not { } c)
        {
            return s;
        }

        var left = Ended(s);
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

        var back = Selectors.With(place.Node, c.Parameter, was)!;
        if (c.Points is { } points)
        {
            return Commands.Edit(left, s.Graph.Replace(AxisWays.Pointing(back, c.Parameter, points)));
        }

        // Found with no way said (a file written by hand): put back so, not given one by a choice that was cancelled.
        var restored = Commands.Edit(left, s.Graph.Replace(AxisWays.PickedAnew(back, c.Parameter)));
        return restored.Graph.Find(c.Node)?.Node is { } filled && AxisWays.PickedAnew(filled, c.Parameter) is var bare && !ReferenceEquals(bare, filled)
            ? restored with { Graph = restored.Graph.Replace(bare), WaysOwed = s.WaysOwed } : restored;
    }

    /// <summary>Inside a loop or a function, the words that say which instance a choice's rule is remembered for, as the
    /// inspector's Remember says it (C14); null outside them.</summary>
    public static string? RememberedFrom(AppState s, Choosing c) =>
        s.ShownWay(c.Node) is { } way
            ? $"What the rule selects is remembered {Ways.Named(s.Graph, way)}; each pass and call remembers its own."
            : null;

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
    /// <param name="corner">Whether it is a corner clicked where one is taken (<see cref="TakesCorners"/>).</param>
    private static string? Refusal(AppState s, Choosing c, ElementRef e, bool corner = false)
    {
        var name = Name(s.Graph, c.Node);
        var what = Plural(c.Selects);
        if (e.Kind != KindOf(c.Selects) && !corner)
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
            return $"That {(corner ? "corner" : e.Kind == ElementKind.Edge ? "edge" : "face")} is on {on}; {name}'s {what} are of {Name(s.Graph, source)}. Click one of {Name(s.Graph, source)}'s {what}.";
        }

        return null;
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string Lower(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];
}
