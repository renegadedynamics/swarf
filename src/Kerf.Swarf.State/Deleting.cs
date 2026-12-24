using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// What deleting a node would do (D2 of docs/format-4.md), worked out before it is done, so the maker can be asked: the
/// graph afterwards; the inputs handed the deleted node's base ("fillet1 will round plate instead"); the inputs left
/// with nothing, each saying what it needs; what the owner of its block would give; and what only it used, which
/// nothing would use.
/// </summary>
public sealed record Deletion(NodeId? Node, string Name, Graph After, Told Told)
{
    /// <summary>Whether the maker is asked first: something uses the node, or the node decides what its block's owner
    /// gives, or what is removed changes what a switch gives. A node nothing uses is deleted at once. A function's
    /// input is asked about only where a call gives it (<see cref="Deleting.PlanInputs"/>).</summary>
    public bool Asks { get; init; } = Told.Changes.Count > 0 || Told.Missing.Count > 0 || Told.Owners.Count > 0 || Told.Case is not null || Told.Said is not null || Told.Unheld.Count > 0;

    /// <summary>The question's first word: "Delete" a node, "Remove" a case or a function's input.</summary>
    public string Verb { get; init; } = "Delete";
}

/// <summary>Deleting a node (D2 of docs/format-4.md): its users are handed its base where it has one and the kind fits;
/// every other use is taken away, and that input says what it needs. A reference to a node that isn't there is never
/// left in the graph.</summary>
public static class Deleting
{
    // Whether a node outside a List is what a step in an item's place moved out (Commands.InItsPlace): named after the
    // step, as drawn (lid_drawn) or, a step put there before, by its operation's stem (lid_rotated), numbered where taken.
    private static bool MovedOut(Registry registry, Node node, string stepName) =>
        node.Name is { } name && (name.StartsWith(stepName + "_drawn", StringComparison.Ordinal) ||
                                  registry.Find(node.Operation)?.NameStem is { } stem && name.StartsWith($"{stepName}_{stem}", StringComparison.Ordinal));

    /// <summary>What deleting a node would do; null if it isn't in the graph.</summary>
    /// <param name="graph">The graph.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="id">The node.</param>
    /// <param name="moving">Whether the node is being taken out to be put in elsewhere (a splice), not deleted: a made-by
    /// step naming it keeps naming it (F14), since it is still in the model, and wherever it lands the step says what is
    /// so of it (a step after it, or a node below, each its own error), never that it was deleted.</param>
    public static Deletion? Plan(Graph graph, Registry registry, NodeId id, bool moving = false) => Plan(graph, registry, [id], moving);

    /// <summary>
    /// What deleting several nodes at once would do (D2, "Several selected"): one plan, one question, one undo step. A
    /// node inside another of them goes with that one. Each use of one of them is handed on or taken away by the one
    /// node's rule, applied to the whole set at once: where a node's base is itself being deleted, what it hands on is
    /// what that one hands on, and so on up, every kind checked on the way (so a user of B, where B works on A and both
    /// go, is handed A's base, never A). The graph afterwards is the one deleting them one at a time from the last up
    /// (each node's users gone before it is, as a switch's case is removed) gives; what is said is of the whole: an
    /// input handed to a node that went too is said as what it was left with, not as two changes. Null if any isn't in
    /// the graph, or none is given.
    /// </summary>
    public static Deletion? Plan(Graph graph, Registry registry, IReadOnlyList<NodeId> ids, bool moving = false)
    {
        if (ids.Count == 0 || ids.Any(i => graph.Find(i) is null))
        {
            return null;
        }

        // The nodes deleted: each given once, none inside another given (it goes with that one), in reading order.
        var given = ids.ToHashSet();
        var tops = given.Select(i => graph.Find(i)!).Where(p => !p.Owners.Any(o => given.Contains(o.Owner.Id))).ToList();
        if (tops.Count > 1)
        {
            var order = Tree.AllNodes(graph).Select((n, k) => (n.Id, k)).Where(e => given.Contains(e.Id)).ToDictionary(e => e.Id, e => e.k);
            tops.Sort((a, b) => Position(a).CompareTo(Position(b)));
            int Position(NodePlace p) => order.TryGetValue(p.Node.Id, out var k) ? k : int.MaxValue;
        }

        var single = tops.Count == 1;
        var place = tops[^1];
        var id = place.Node.Id;
        var deleted = place.Node;
        var topSet = tops.Select(t => t.Node.Id).ToHashSet();
        var rank = tops.Select((t, k) => (t.Node.Id, k)).ToDictionary(e => e.Id, e => e.k);

        // Every node going, with the deleted node it goes with.
        var topOf = new Dictionary<NodeId, NodeId>();
        foreach (var top in tops)
        {
            foreach (var inner in Inside(top.Node))
            {
                topOf.TryAdd(inner, top.Node.Id);
            }
        }

        var gone = topOf.Keys.ToHashSet();
        // What an input left missing says was deleted: the node it used, by name or by its operation.
        var names = tops.ToDictionary(t => t.Node.Id, t => t.Node.Name ?? $"the {Commands.OperationOf(graph, registry, t.Node.Operation)?.DisplayName ?? "node"} it used");
        var name = names[id];
        var removed = single ? graph.Remove(id) : graph.RemoveAll(topSet);
        var bases = tops.ToDictionary(t => t.Node.Id, t =>
        {
            var b = Chains.BaseOf(graph, registry, t.Node)?.Reference;
            return (Base: b, Gives: b is null ? ValueKind.Any : Chains.Gives(graph, registry, t.Node.Id, b));
        });
        var @base = bases[id].Base;
        var handed = new List<InputChange>();
        var missing = new List<InputChange>();
        var after = graph;

        // Where the last use found lost was lost: the deleted node it is said to have used, and what the input was when
        // it was lost there, where a base handed on before that was itself deleted (null: the input as it was).
        var lostAt = id;
        Argument? lostWas = null;
        foreach (var user in Tree.AllNodes(graph).Where(n => !gone.Contains(n.Id)))
        {
            var operation = Commands.OperationOf(graph, registry, user.Operation);
            var arguments = user.Arguments;
            foreach (var (parameterName, argument) in user.Arguments)
            {
                var parameter = operation?.Parameter(parameterName);
                var (now, wasHanded, lost) = Again(user, parameter, argument);
                if (!wasHanded && !lost)
                {
                    continue;
                }

                // Taken away whole: the node says "needs Shape" itself, unless a default or doing without would hide
                // it, where an explicit missing input says what it was (never the default, unseen). A sketch's node
                // always keeps one: a dimension with no value isn't an error, it measures (it is driven), so its value
                // left out would stop driving the sketch in silence; the missing value fails the sketch, naming it.
                now ??= Keeps(user, parameter) ? Gone(user, parameter, argument) : null;
                arguments = now is null ? arguments.Remove(parameterName) : arguments.SetItem(parameterName, now);
                (lost ? missing : handed).Add(new InputChange(user.Id, parameterName, argument, now));
            }

            if (!ReferenceEquals(arguments, user.Arguments))
            {
                after = after.Replace(after[user.Id] with { Arguments = arguments });
            }
        }

        // What only the deleted nodes used, which nothing uses now (and isn't the last of its block, or a list's item).
        var before = new Dependencies(graph);
        var told = new Told
        {
            Deleted = single ? deleted.Name ?? Tree.Label(graph, id) : Listed(graph, tops), DeletedCount = tops.Count, Changes = handed, Missing = missing,
            Base = single ? @base : handed.Select(c => c.Now).Distinct().Count() == 1 ? handed[0].Now : null,
        };

        var withUsers = after;
        after = single ? after.Remove(id) : after.RemoveAll(topSet);
        // What a block's owner gives without them: the one node's, where it decides it; for several, whatever changed.
        told = told with { Owners = single ? Chains.Without(graph, registry, id) is { } owner ? [owner] : [] : Moves.Owners(graph, after, registry) };

        // A step standing in an item's place (Commands.InItsPlace) deleted: the part as drawn, its base, goes back into the
        // slot, as it was, the inverse of taking its place; only where nothing outside the List uses it, which it would
        // then lose sight of. Each such step of several deleted at once does the same, so all at once is one at a time.
        var back = new List<string>();
        foreach (var top in tops)
        {
            var step = top.Node;
            if (Commands.ItemOf(graph, step.Id) is not { } list || bases[step.Id].Base is not NodeReference { Node: var drawn } || gone.Contains(drawn) ||
                step.Name is not { } stepName || after.Find(drawn) is not { } drawnPlace || drawnPlace.Owners.Any(o => o.Owner.Id == list) ||
                !MovedOut(registry, drawnPlace.Node, stepName) ||
                !new Dependencies(after).UsedBy(drawn).All(u => after.Find(u) is { } user && user.Owners.Any(o => o.Owner.Id == list)) ||
                top.Owners is not [.., var (holder, block)])
            {
                continue;
            }

            // Its slot among what is left of its block: after the nodes before it there that stay.
            var slot = top.Nodes.Take(top.Index).Count(n => !gone.Contains(n.Id) && n.Id != drawn);
            after = after.Remove(drawn).InsertInto(holder.Id, block, slot, drawnPlace.Node.WithName(stepName));
            var drawnAs = drawnPlace.Node.Name!.StartsWith(stepName + "_drawn", StringComparison.Ordinal) ? "as it was drawn" : "as it stood before this step";
            back.Add($"{stepName} goes back into {Handles.Called(graph, list)} {drawnAs}.");
        }

        if (back.Count > 0)
        {
            told = told with { Said = string.Join(" ", back) };
        }

        // Deleting a list's item moves the items after it up one: a reference to one of them by its place is written
        // again to reach the item it reached (holes[3] becomes holes[2]), as a move writes it.
        if (tops.Any(t => t.Owners.Count > 0 && t.Owners[^1].Owner.Operation == Flow.List))
        {
            after = References.Rewrite(withUsers, after).Graph;
        }

        // A joint is used by no reference, but the parts it put in their places are held by it, and with nothing to hold one the assembly isn't made.
        told = told with { Unheld = Unheld(graph, after, gone) };

        var uses = new Dependencies(after);
        var unused = (single ? before.Uses(id) : tops.SelectMany(t => before.Uses(t.Node.Id)).Distinct())
            .Where(u => !gone.Contains(u) && before.UsedBy(u).All(gone.Contains) && Unused(after, registry, uses, u)).ToList();
        return new Deletion(id, single ? deleted.Name ?? Tree.Label(graph, id) : $"{tops.Count} nodes ({Listed(graph, tops)})", after, told with { Unused = unused });

        // An argument with every use of what is deleted handed on or taken away: what it is now (null: nothing left of
        // it), whether anything was handed on, and whether anything was lost.
        (Argument? Now, bool Handed, bool Lost) Again(Node user, Parameter? parameter, Argument argument)
        {
            switch (argument)
            {
                case NodeReference or PathReference when Reaches(argument) is var (whole, top):
                    if (whole && HandOn(user, parameter, top) is { } handedOn)
                    {
                        return (handedOn, true, false);
                    }

                    if (!whole)
                    {
                        (lostAt, lostWas) = (top, null);
                    }

                    return (null, false, true);
                case LoopVariable variable when gone.Contains(variable.Loop):
                    (lostAt, lostWas) = (topOf[variable.Loop], null);
                    return (null, false, true);
                case ArgumentList list:
                {
                    // A pattern's or an offset's geometry (C20): each item kept, handed on, or left saying what it was, so
                    // the node names what it lost, never quietly copies less.
                    var (handedAny, lostAny) = (false, false);
                    var followed = Nested.With(list, inner =>
                    {
                        var (now, wasHanded, lost) = Again(user, parameter, inner);
                        (handedAny, lostAny) = (handedAny || wasHanded, lostAny || lost);
                        return wasHanded || lost ? now ?? Gone(user, parameter, inner) : inner;
                    });
                    return handedAny || lostAny ? (followed, handedAny, lostAny) : (argument, false, false);
                }

                case Selector selector:
                {
                    // A selector keeps its steps, and what it selected, when something it refers to goes or is handed
                    // on (D4): its shape, or a number one of its steps takes (D5). Neither is ever left out, so one
                    // that can't be handed on says what it was. It is the same selector, its references followed.
                    var (handedAny, lostAny) = (false, false);
                    // The shape comes first (Following), then each step's arguments: told apart by order as well as by
                    // reference, as one object may stand in both places (a made-by step naming the selector's shape).
                    var first = true;
                    var followed = selector.Following(inner =>
                    {
                        // What the argument is given as: the shape, or by its name in its step (which group, an axis, an
                        // "of" step's faces, a point, how many, the node that made them).
                        var isShape = first && ReferenceEquals(inner, selector.Of);
                        first = false;
                        var takes = isShape ? Selectors.Shape
                            : Core.Selection.SelectorStep.ParameterFor(selector.Steps?.Steps.SelectMany(step => step.Arguments).FirstOrDefault(a => ReferenceEquals(a.Value, inner)).Key ?? "take");
                        // The node a made-by step names (F14) is never handed on: the deleted node's base didn't make
                        // what it made, so the step is left naming nothing, which says what it was (D2's delete).
                        if (ReferenceEquals(takes, Core.Selection.SelectorStep.MakerParameter) && Reaches(inner) is var (_, maker))
                        {
                            if (moving)
                            {
                                return inner;
                            }

                            lostAny = true;
                            (lostAt, lostWas) = (maker, null);
                            return Gone(user, takes, inner);
                        }

                        var (now, wasHanded, lost) = Again(user, takes, inner);
                        (handedAny, lostAny) = (handedAny || wasHanded, lostAny || lost);
                        return wasHanded || lost ? now ?? Gone(user, takes, inner) : inner;
                    });
                    return handedAny || lostAny ? (followed, handedAny, lostAny) : (argument, false, false);
                }

                case Call call when HandingOn.HandsInto(call):
                {
                    // A vector keeps its other numbers.
                    var inner = registry.Find(call.Operation);
                    var arguments = call.Arguments;
                    var (handedAny, lostAny) = (false, false);
                    foreach (var (name, value) in call.Arguments)
                    {
                        var p = inner?.Parameter(name);
                        var (now, wasHanded, lost) = Again(user, p, value);
                        if (!wasHanded && !lost)
                        {
                            continue;
                        }

                        // The edge or the face of an axis written in is what the maker gave the axis: said what it was, not left out.
                        now ??= p is null || p is { HasDefault: false, Optional: false } && BuiltIn.AxisFrom(call.Operation) is null ? null : Gone(user, p, value);
                        arguments = now is null ? arguments.Remove(name) : arguments.SetItem(name, now);
                        (handedAny, lostAny) = (handedAny || wasHanded, lostAny || lost);
                    }

                    return (call with { Arguments = arguments }, handedAny, lostAny);
                }

                // An expression is one input, kept or taken whole: half a sum means nothing.
                case Call call when Uses(call) is { } top:
                    (lostAt, lostWas) = (top, null);
                    return (null, false, true);
                default:
                    return (argument, false, false);
            }
        }

        // Whether a reference reaches what is deleted: null if it doesn't; else whether it reaches one of the deleted
        // nodes itself, whole (plainly, or by a path through a group or list to it), or only into one, or to a node in
        // one; with that deleted node.
        (bool Whole, NodeId Top)? Reaches(Argument reference)
        {
            if (References.Resolve(graph, reference) is not { } reached)
            {
                return null;
            }

            var root = reference switch
            {
                NodeReference r => r.Node,
                PathReference { Root: NodeReference r } => r.Node,
                _ => reached.Target,
            };

            // A path into a sketch from outside it reaches its geometry or a named dimension by name (outline.top.length,
            // outline.size), which a path through a group or a list doesn't follow: that node is what it reaches, so its
            // delete leaves the path missing, saying so, never naming nothing (C7).
            if (!gone.Contains(reached.Target) && reached.Left is [NameStep step, ..] && graph.Find(reached.Target)?.Node is { Operation: Flow.Sketch } sketch &&
                InSketch(sketch, step.Name) is { } named && gone.Contains(named))
            {
                return (topSet.Contains(named) && reached.Left.Count == 1, topOf[named]);
            }

            // On through a part into the assembly it places (left hinge.flap, C36), as a suppress goes: a frame out there on a part deleted in there loses it.
            if (!gone.Contains(reached.Target) && !gone.Contains(root) && reference is PathReference { Steps.Count: var steps } way && AssemblyShapes.Through(graph, way) is var through &&
                through.FirstOrDefault(n => gone.Contains(n.Id)) is { } part)
            {
                return (topSet.Contains(part.Id) && through.Count == steps && through[^1].Id == part.Id, topOf[part.Id]);
            }

            return gone.Contains(reached.Target) ? (topSet.Contains(reached.Target) && reached.Left.Count == 0, topOf[reached.Target])
                : gone.Contains(root) ? (false, topOf[root])
                : null;
        }

        // The deleted node an argument uses, the last of them in reading order where it uses several (as deleting them one
        // at a time from the last up, that is the one it is lost at); null where it uses none.
        NodeId? Uses(Argument argument) => argument switch
        {
            NodeReference or PathReference => Reaches(argument)?.Top,
            LoopVariable v => gone.Contains(v.Loop) ? topOf[v.Loop] : null,
            Call or Selector or ArgumentList => Nested.In(argument).Select(Uses).OfType<NodeId>().Select(t => (NodeId?)t).MaxBy(t => rank[t!.Value]),
            _ => null,
        };

        // What a whole use of a deleted node is handed: its base as the user writes it, where the user's input takes what
        // the base gives; where that base is being deleted too, what that one hands on, and so on up. Null where it is
        // lost, with where (lostAt) and as what (lostWas).
        Argument? HandOn(Node user, Parameter? parameter, NodeId top)
        {
            Argument? was = null;
            for (var at = top; ;)
            {
                if (HandOnFrom(user, parameter, at) is not var (next, onTo))
                {
                    (lostAt, lostWas) = (at, was);
                    return null;
                }

                if (onTo is not { } further)
                {
                    return next;
                }

                // Its base is deleted too: on through it, as deleting that one after would hand it on.
                (was, at) = (new NodeReference(further), further);
            }
        }

        // What one deleted node hands a whole use of it (the one node's rule, HandingOn's): its base, to an input that
        // takes what it gives, written from the user; or, where that base is a whole node also being deleted, that node
        // to go on through (the base can't be written then, from a graph without it). Null where nothing is handed on.
        (Argument? Given, NodeId? OnTo)? HandOnFrom(Node user, Parameter? parameter, NodeId at)
        {
            var (b, gives) = bases[at];
            // The one rule a delete and a suppress share (HandingOn): the base, to an input that takes what it gives.
            if (b is null || !HandingOn.Takes(parameter, gives))
            {
                return null;
            }

            switch (b)
            {
                case Input:
                    return graph.Find(user.Id)?.Function?.Id == graph.Find(at)?.Function?.Id ? (b, null) : null;
                // What the deleted node's own block works on: the same thing, to a user in that block.
                case NodeReference owner when References.Holds(graph, owner.Node, at):
                    return References.Holds(graph, owner.Node, user.Id) ? (b, null) : null;
                default:
                    if (References.Resolve(graph, b) is not { } reached)
                    {
                        return null;
                    }

                    if (reached.Left.Count == 0 && reached.Target != at && topSet.Contains(reached.Target))
                    {
                        return (null, reached.Target);
                    }

                    return References.Express(removed, user.Id, reached.Target, reached.Left) is { } written ? (written, null) : null;
            }
        }

        // What the input was, as its row wrote it. A plain reference to a node with no name was never written (the row
        // was joined to it by the rail), and its place in the list means another node once it has gone: so it reads as
        // what was deleted does. Said of the deleted node it was lost at (lostAt), as it was there.
        Missing Gone(Node user, Parameter? parameter, Argument was)
        {
            var (at, then) = (lostAt, lostWas);
            (lostAt, lostWas) = (id, null);
            was = then ?? was;
            var called = names.GetValueOrDefault(at, name);
            return new(was is NodeReference r && graph.Find(r.Node) is { Node.Name: null } ? called : NodeText.Argument(graph, registry, user.Id, was, parameter), called);
        }
    }

    // The parts of the assemblies the deleted joints and frames were in that joints placed before, and nothing reaches now.
    private static IReadOnlyList<NodeId> Unheld(Graph graph, Graph after, HashSet<NodeId> gone) =>
    [
        .. gone.Select(graph.Find).OfType<NodePlace>().Where(p => p.Node.Operation is Flow.Joint or Flow.JointFrame or Flow.Part && p.Owners is [.., var (owner, _)] && !gone.Contains(owner.Id))
            .Select(p => p.Owners[^1].Owner.Id).Distinct().SelectMany(assembly => AssemblyShapes.Unheld(after, assembly).Except(AssemblyShapes.Unheld(graph, assembly))),
    ];

    // The deleted nodes as a question names them: by name, or by place, the first five and how many more.
    private static string Listed(Graph graph, IReadOnlyList<NodePlace> tops) =>
        string.Join(", ", tops.Take(5).Select(t => t.Node.Name ?? Tree.Label(graph, t.Node.Id))) + (tops.Count > 5 ? $" and {tops.Count - 5} more" : "");

    // The node of a sketch a path's name reaches: a point, line, circle or arc by the name its drawing gives it, or a named
    // dimension or a number in it by its name.
    private static NodeId? InSketch(Node sketch, string name)
    {
        var drawn = Core.Sketching.SketchNodes.Names(sketch);
        return Core.Sketching.SketchNodes.NodesOf(sketch)
            .FirstOrDefault(n => string.Equals(drawn.TryGetValue(n.Id, out var called) ? called : n.Name, name, StringComparison.Ordinal))?.Id;
    }

    /// <summary>
    /// Whether an input taken away whole is kept as an explicit <see cref="Missing"/> input, rather than left out: where
    /// leaving it out would let a default stand in unseen, or the node do without it (an optional input), or (in a
    /// sketch) a dimension measure where it drove. Left out otherwise, where the node says what it needs ("Move needs
    /// Shape"). A selector isn't taken away at all: it keeps its steps, and its shape becomes the missing input.
    /// </summary>
    public static bool Keeps(Node user, Parameter? parameter) =>
        Core.Sketching.SketchNodes.InSketchOnly(user.Operation) || parameter is { HasDefault: true } or { Optional: true };

    /// <summary>
    /// What removing a switch's case would do (D2, as the review of F3b found): its nodes go, as one delete; every
    /// input that used one of them is handed on or left missing, as a delete hands it on or leaves it; and for that
    /// case's value the switch gives its default instead. Always asked first.
    /// </summary>
    public static Deletion? PlanCase(Graph graph, Registry registry, NodeId id, string block)
    {
        if (graph.Find(id)?.Node is not { Operation: Flow.Switch } owner || !block.StartsWith(Flow.CasePrefix, StringComparison.Ordinal) ||
            owner.Block(block) is not { } removed)
        {
            return null;
        }

        var name = $"{Telling.Name(graph, id)}'s case {block[Flow.CasePrefix.Length..]}";
        var gone = removed.Nodes.SelectMany(Inside).ToHashSet();
        var after = graph;
        var changes = new List<InputChange>();
        var missing = new List<InputChange>();
        var unused = new List<NodeId>();
        // Last first, so a node's users inside the case are gone before it is, and each plan sees only what is left.
        foreach (var node in removed.Nodes.Reverse())
        {
            if (Plan(after, registry, node.Id) is not { } plan)
            {
                continue;
            }

            Merge(changes, plan.Told.Changes.Where(c => !gone.Contains(c.Node)));
            Merge(missing, plan.Told.Missing.Where(c => !gone.Contains(c.Node)));
            unused.AddRange(plan.Told.Unused.Where(u => !gone.Contains(u)));
            after = plan.After;
        }

        var left = after[id];
        after = after.Replace(left with { Blocks = left.Blocks.Where(b => b.Name != block).ToSchematiqList() });
        var bases = changes.Select(c => c.Now).Distinct().ToList();
        var told = new Told
        {
            Deleted = name, Gone = "removed", Changes = changes, Missing = missing, Base = bases.Count == 1 ? bases[0] : null,
            Case = Differs(owner, removed) ? new CaseChange(id, block[Flow.CasePrefix.Length..], Added: false) : null, Unused = [.. unused.Distinct().Where(u => Unused(after, registry, u))],
        };
        return new Deletion(id, name, after, told) { Verb = "Remove" };

        // A change made by an earlier plan to the same input is one change: from what it was first to what it is last.
        static void Merge(List<InputChange> into, IEnumerable<InputChange> changes)
        {
            foreach (var change in changes)
            {
                var at = into.FindIndex(c => c.Node == change.Node && c.Parameter == change.Parameter);
                if (at < 0)
                {
                    into.Add(change);
                }
                else
                {
                    into[at] = into[at] with { Now = change.Now };
                }
            }
        }
    }

    /// <summary>Whether a switch gives something else for a case's value with the case there or not: an empty case
    /// gives what the switch is given, as an empty default does, so only an empty case beside an empty default changes
    /// nothing.</summary>
    public static bool Differs(Node @switch, Block @case) => @case.Nodes.Count > 0 || @switch.Block(Flow.Default) is { Nodes.Count: > 0 };

    /// <summary>
    /// The question asked before a delete: the node, each of its users and what becomes of it, and what its block's
    /// owner will give: "Delete cut1? fillet1 will round plate instead." Or before a case or a function's input is
    /// removed: "Remove switch1's case a? fillet1 will round plate instead; for a, switch1 will give its default instead."
    /// </summary>
    public static string Question(Graph graph, Registry registry, Deletion plan) =>
        (Telling.Will(graph, registry, plan.Told, instead: true) is { Count: > 0 } will
            ? $"{plan.Verb} {plan.Name}? {Sentence(graph, plan, string.Join("; ", will))}."
            : $"{plan.Verb} {plan.Name}? Nothing else uses it.") + // asked for another reason: a fold hid what was selected (C15)
        (plan.Told.Said is { } said ? $" {said}" : "");

    // A sentence begun with a sketch's node as it's called ("the length of left") starts with a capital; one begun with a
    // node's own name never changes its case.
    private static string Sentence(Graph graph, Deletion plan, string text) =>
        text.StartsWith("the ", StringComparison.Ordinal) && plan.Told.Changes.Concat(plan.Told.Missing).FirstOrDefault() is { } first &&
        graph.Find(first.Node) is { Node.Name: null } ? "T" + text[1..] : text;

    /// <summary>Whether nothing uses a node, and that is worth saying: it has no users, isn't the last node of its
    /// block (whose result is its owner's, or the graph's), and isn't in a list (every node there is an item), a
    /// sketch (its nodes are its drawing) or a group's shape.</summary>
    public static bool Unused(Graph graph, Registry registry, NodeId id) => Unused(graph, registry, new Dependencies(graph), id);

    internal static bool Unused(Graph graph, Registry registry, Dependencies uses, NodeId id)
    {
        if (graph.Find(id) is not { } place || place.Index == place.Nodes.Count - 1 || uses.UsedBy(id).Count > 0)
        {
            return false;
        }

        return place.Owners.Count == 0 || place.Owners[^1].Owner.Operation switch
        {
            Flow.List or Flow.Sketch or Flow.Assembly => false,
            Flow.Group => Flow.ShapeOf(place.Owners[^1].Owner, registry.Find)?.Id != id,
            _ => true,
        };
    }

    /// <summary>
    /// The nodes an edit left with a result nothing uses, and that it is said of (D2, rule 4, for every edit), with
    /// the steps that the edit made pass any of them over. It is said at the edit, by name; it is not a standing
    /// warning, since a branch left on purpose is legitimate. Two ways a node comes to it:
    /// <list type="bullet">
    /// <item>It <b>lost what used it</b>: an input set to something else, a delete, a step put back. Always said.</item>
    /// <item>A step after it <b>passed it over</b>: that step carries on an earlier version of the same shape. A
    /// fillet of plate added after the hole was drilled gives the plate rounded, with no hole, and nothing else would
    /// say so. This is judged by <b>what the edit did</b>, never by whether the node was in use before it: the step
    /// passes the node over now and didn't before the edit, because the edit made the step, gave it another base, or
    /// put it after the node. So a Join of a new peg to the plate says that the drilled plate is passed over, though
    /// the peg, added a moment before, had left the drilled plate unused already (the third review of F5: that one
    /// was silent).</item>
    /// </list>
    /// What isn't said: a node that is last, or already unused, when what the edit puts after it begins something else
    /// (a Cylinder added after the plate, about to be cut from it; a sketch drawn before the fillet of another solid),
    /// and a branch the edit didn't make (a step that passed the node over before the edit too, and was said when it
    /// first did; one that only followed its base to the step that took the base's place). That is how a model is
    /// built, a step at a time; nothing was taken from the node, and "nothing uses plate" at every new solid would
    /// teach a newcomer to ignore the message.
    /// </summary>
    public static Left LeftUnused(Graph before, Graph after, Registry registry)
    {
        var (was, now) = (new Dependencies(before), new Dependencies(after));
        // What every step works on and every chain runs through, worked out once for each graph and shared by every node
        // asked about: asked node by node, an edit of a graph with many nodes nothing uses cost the cube of its size.
        // And every node asked about is asked at once, so each block's steps are gone through once, in order, for all of
        // them (Passing.Over), not again for each.
        var asked = Tree.AllNodes(after).Where(node => before.Find(node.Id) is not null && Unused(after, registry, now, node.Id)).Select(node => node.Id).ToList();
        var (overBefore, overAfter) = (new Passing(before, registry).Over(asked), new Passing(after, registry).Over(asked));
        var (left, by) = (new List<NodeId>(), new List<NodeId>());
        foreach (var id in asked)
        {
            var old = before.Find(id)!;

            // A step that passes it over now, and didn't before the edit: that is the edit's doing.
            var earlier = overBefore[id].Select(passing => passing.Step).ToHashSet();
            var passed = overAfter[id].Where(passing => !earlier.Contains(passing.Step)).Select(passing => (NodeId?)passing.Step).FirstOrDefault();
            if (passed is { } step)
            {
                by.Add(step);
            }

            // What used it before, but for its block's owner taking it as the block's last node: that is being last,
            // not being used.
            var owner = old.Owners.Count > 0 && old.Index == old.Nodes.Count - 1 ? old.Owners[^1].Owner.Id : (NodeId?)null;
            if (passed is not null || (!Unused(before, registry, was, id) && was.UsedBy(id).Any(user => user != owner)))
            {
                left.Add(id);
            }
        }

        return new Left(left, [.. by.Distinct()]);
    }

    /// <summary>What <see cref="LeftUnused"/> found: the nodes to say nothing uses, and the steps the edit made pass
    /// one of them over (the step a message names as why).</summary>
    public sealed record Left(IReadOnlyList<NodeId> Unused, IReadOnlyList<NodeId> By);

    /// <summary>
    /// The step after a node, in its block, that passes it over, with what that step works on: the first whose base is
    /// an earlier version of the node's own shape (what the node was made from), so that the node, and every step
    /// between, is left out of its result. Null if there is none.
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="id">The node that may be passed over.</param>
    /// <param name="among">The steps to look among (those an edit made pass it over, say); null for any.</param>
    public static (NodeId Step, NodeId WorksOn)? PassedOverBy(Graph graph, Registry registry, NodeId id, IReadOnlyCollection<NodeId>? among = null) =>
        PassingOver(graph, registry, id).Where(passing => among?.Contains(passing.Step) != false).Select(passing => ((NodeId, NodeId)?)passing).FirstOrDefault();

    /// <summary>
    /// <see cref="PassingOver"/> for many nodes of one graph: the same steps in the same order, from what each step works
    /// on and each node's chain (<see cref="Chains.ChainOf"/>) worked out once for the graph, not again for every node.
    /// A chain is still followed node by node, as ChainOf follows it, but each link is looked up, not worked out.
    /// </summary>
    private sealed class Passing(Graph graph, Registry registry)
    {
        // What each step (by the node itself, not its id) works on: its base, followed to a node, with nothing left over.
        private readonly Dictionary<Node, NodeId?> _worksOn = new(ReferenceEqualityComparer.Instance);
        // The next link of a chain from each node (by the node itself), as ChainOf takes it: its base, followed.
        private readonly Dictionary<Node, NodeId?> _next = new(ReferenceEqualityComparer.Instance);
        // A group's shapes, in turn, as ChainOf runs through them: its shape, that one's if it is a group, and so on.
        private readonly Dictionary<Node, IReadOnlyList<Node>> _shapes = new(ReferenceEqualityComparer.Instance);
        // For each list of nodes (a block), the positions of the steps that work on each node.
        private readonly Dictionary<ISchematiqList<Node>, Steps> _blocks = new(ReferenceEqualityComparer.Instance);
        // How many links each node's chain runs before it ends (Depth).
        private readonly Dictionary<NodeId, int> _depths = [];

        private NodePlace? Find(NodeId id) => graph.Find(id);

        // Whether a node's chain is regular all the way (Regular), by the node's id.
        private readonly Dictionary<NodeId, bool> _regular = [];
        // The groups each node is a shape of (by id: a node whose id is held once), as Shapes runs through them.
        private Dictionary<NodeId, List<NodeId>>? _shapeOf;

        /// <summary>
        /// For each node asked about, the steps after it, in its block, that pass it over, in order, as
        /// <see cref="PassingOver"/> gives them. Each block's steps are gone through once, in order, for every node of it
        /// asked about (Sweep), so a block of many nodes costs about its size, not its size again for each node.
        /// </summary>
        public Dictionary<NodeId, IReadOnlyList<(NodeId Step, NodeId WorksOn)>> Over(IReadOnlyList<NodeId> ids)
        {
            var result = new Dictionary<NodeId, IReadOnlyList<(NodeId Step, NodeId WorksOn)>>();
            var byBlock = new Dictionary<ISchematiqList<Node>, List<NodePlace>>(ReferenceEqualityComparer.Instance);
            foreach (var id in ids)
            {
                result[id] = [];
                if (graph.Find(id) is { } place && place.Index + 1 < place.Nodes.Count)
                {
                    (byBlock.TryGetValue(place.Nodes, out var places) ? places : byBlock[place.Nodes] = []).Add(place);
                }
            }

            foreach (var (nodes, places) in byBlock)
            {
                var block = Block(nodes);
                if (block.ByWorksOn.Count == 0)
                {
                    continue;
                }

                places.Sort((a, b) => a.Index.CompareTo(b.Index));
                var sweep = new Sweep(this, nodes, block);
                foreach (var place in places)
                {
                    var id = place.Node.Id;
                    var found = Regular(id) ? sweep.At(place.Index, id) : Walked(id, place, block);
                    // In the block's order, as a walk down the block finds them; each step works on one node, so none is twice.
                    found.Sort();
                    result[id] = [.. found.Select(p => (nodes[p].Id, WorksOn(nodes[p])!.Value))];
                }
            }

            return result;
        }

        /// <summary>
        /// The steps of one block gone through in order, for the nodes of it asked about from the first down: which nodes
        /// a step after the one asked about works on ("marked": a node itself, or a group by one of its shapes), and for
        /// each node asked about its chain's marked links found by jumping over the rest, a jump once made kept (a link
        /// once unmarked stays so, as the steps after only get fewer). So the links between, which no step after works
        /// on, are passed once for the whole block, not once for every node whose chain runs through them.
        /// </summary>
        private sealed class Sweep
        {
            private readonly Passing _passing;
            private readonly ISchematiqList<Node> _nodes;
            private readonly Steps _steps;
            // How many steps after the one asked about work on each node, or on a shape of it where it is a group.
            private readonly Dictionary<NodeId, int> _marks = [];
            // Where a run of unmarked links ends: the next marked link, or null where none is.
            private readonly Dictionary<NodeId, NodeId?> _jumps = [];
            // The last position whose step is no longer counted.
            private int _at = -1;

            public Sweep(Passing passing, ISchematiqList<Node> nodes, Steps steps)
            {
                (_passing, _nodes, _steps) = (passing, nodes, steps);
                for (var p = 0; p < nodes.Count; p++)
                {
                    Count(p, +1);
                }
            }

            private void Count(int position, int by)
            {
                if (_passing.WorksOn(_nodes[position]) is not { } on)
                {
                    return;
                }

                _marks[on] = _marks.GetValueOrDefault(on) + by;
                foreach (var group in _passing.ShapeOf(on))
                {
                    _marks[group] = _marks.GetValueOrDefault(group) + by;
                }
            }

            /// <summary>The positions of the steps after <paramref name="index"/> that pass the node there over, where its
            /// chain is regular all the way (<see cref="Regular"/>); asked in the block's order.</summary>
            public List<int> At(int index, NodeId id)
            {
                for (; _at < index; _at++)
                {
                    Count(_at + 1, -1);
                }

                var found = new List<int>();
                var node = _passing.Find(id)!.Node;
                // The node's own shapes are on its chain; the node itself isn't what passes it over.
                foreach (var shape in _passing.Shapes(node))
                {
                    Add(shape.Id);
                }

                // Its chain as Chain follows it, at most 256 links in all (the node the first), as ChainOf does: each link
                // one shallower (a regular chain), so a link's depth says how far along it is.
                var deepest = _passing.Depth(id);
                for (var link = Marked(_passing.Next(_passing.Last(node))); link is { } reached && deepest - _passing.Depth(reached) < 256;)
                {
                    Add(reached);
                    if (_passing.Find(reached)?.Node is not { } at)
                    {
                        break;
                    }

                    foreach (var shape in _passing.Shapes(at))
                    {
                        Add(shape.Id);
                    }

                    link = Marked(_passing.Next(_passing.Last(at)));
                }

                return found;

                // The steps after the node that work on this one.
                void Add(NodeId on)
                {
                    if (_steps.ByWorksOn.TryGetValue(on, out var positions))
                    {
                        var from = positions.BinarySearch(index + 1);
                        for (var k = from < 0 ? ~from : from; k < positions.Count; k++)
                        {
                            Work.Add(WorkKind.Followed);
                            found.Add(positions[k]);
                        }
                    }
                }
            }

            // The first marked link from this one on, the jumps made on the way kept.
            private NodeId? Marked(NodeId? from)
            {
                var passed = new List<NodeId>();
                var at = from;
                while (at is { } here && _marks.GetValueOrDefault(here) <= 0)
                {
                    Work.Add(WorkKind.Followed);
                    passed.Add(here);
                    at = _jumps.TryGetValue(here, out var jump) ? jump
                        : _passing.Find(here)?.Node is { } node ? _passing.Next(_passing.Last(node)) : null;
                }

                foreach (var here in passed)
                {
                    _jumps[here] = at;
                }

                return at;
            }
        }

        // The groups whose shapes (Shapes) hold a node, by its id: worked out once for the graph.
        private List<NodeId> ShapeOf(NodeId id)
        {
            if (_shapeOf is null)
            {
                _shapeOf = [];
                foreach (var group in graph.EveryNode().Where(n => n.Operation == Flow.Group && ReferenceEquals(graph.Find(n.Id)?.Node, n)))
                {
                    foreach (var shape in Shapes(group))
                    {
                        (_shapeOf.TryGetValue(shape.Id, out var groups) ? groups : _shapeOf[shape.Id] = []).Add(group.Id);
                    }
                }
            }

            return _shapeOf.TryGetValue(id, out var of) ? of : [];
        }

        // Whether a node's chain is regular all the way, so a sweep may follow it (Sweep.At): every link's depth known,
        // each one shallower than the last, and every group's shapes the nodes their ids stand for, each as deep as its
        // group, so no node comes round again. Otherwise the chain is walked as Chain walks it.
        private bool Regular(NodeId id)
        {
            var path = new List<NodeId>();
            var at = (NodeId?)id;
            var regular = true;
            while (at is { } here && !_regular.TryGetValue(here, out regular))
            {
                path.Add(here);
                var depth = Depth(here);
                if (depth < 0)
                {
                    regular = false;
                    break;
                }

                if (graph.Find(here)?.Node is not { } node)
                {
                    regular = true;
                    break;
                }

                if (!Shapes(node).All(shape => ReferenceEquals(graph.Find(shape.Id)?.Node, shape) && Depth(shape.Id) == depth))
                {
                    regular = false;
                    break;
                }

                at = Next(Last(node));
                regular = true; // a chain that ends here is regular
            }

            foreach (var here in path)
            {
                _regular[here] = regular;
            }

            return _regular.GetValueOrDefault(id, regular);
        }

        // The steps after a node that pass it over, by Chain's walk: for a chain that isn't regular.
        private List<int> Walked(NodeId id, NodePlace place, Steps block)
        {
            var found = new List<int>();
            foreach (var on in Chain(id, block.Lowest[place.Index + 1]))
            {
                if (on != id && block.ByWorksOn.TryGetValue(on, out var positions))
                {
                    // In order already: from the first after the node.
                    var from = positions.BinarySearch(place.Index + 1);
                    for (var k = from < 0 ? ~from : from; k < positions.Count; k++)
                    {
                        Work.Add(WorkKind.Followed);
                        found.Add(positions[k]);
                    }
                }
            }

            return found;
        }

        // What the steps of one block work on: the positions of the steps that work on each node; and, from each position
        // on, the lowest depth (Depth) of what any step there or after it works on, or -1 where one's depth is unknown.
        private sealed record Steps(Dictionary<NodeId, List<int>> ByWorksOn, int[] Lowest);

        private Steps Block(ISchematiqList<Node> nodes)
        {
            if (!_blocks.TryGetValue(nodes, out var steps))
            {
                var byWorksOn = new Dictionary<NodeId, List<int>>();
                for (var p = 0; p < nodes.Count; p++)
                {
                    if (WorksOn(nodes[p]) is { } on)
                    {
                        (byWorksOn.TryGetValue(on, out var positions) ? positions : byWorksOn[on] = []).Add(p);
                    }
                }

                var lowest = new int[nodes.Count + 1];
                lowest[nodes.Count] = int.MaxValue;
                for (var p = nodes.Count - 1; p >= 0; p--)
                {
                    lowest[p] = lowest[p + 1];
                    if (WorksOn(nodes[p]) is { } on)
                    {
                        var depth = Depth(on);
                        lowest[p] = depth < 0 || lowest[p] < 0 ? -1 : Math.Min(lowest[p], depth);
                    }
                }

                _blocks[nodes] = steps = new Steps(byWorksOn, lowest);
            }

            return steps;
        }

        private NodeId? WorksOn(Node step)
        {
            if (!_worksOn.TryGetValue(step, out var on))
            {
                _worksOn[step] = on = Chains.BaseOf(graph, registry, step) is var (_, reference) &&
                                      References.Resolve(graph, reference) is { Left.Count: 0, Target: var target } ? target : null;
            }

            return on;
        }

        // Chains.ChainOf(graph, registry, new NodeReference(id)).Nodes, link by link as it goes, each link looked up; but
        // only as far as it can still reach a node shallower than `lowest` (the depth of the shallowest node a later step
        // works on). A chain only ever goes one link shallower at a time (Depth), so past that it can't meet one of them,
        // and what it would hold beyond is never asked about. Where a link isn't the one Depth followed (a group's shapes
        // cut short, as ChainOf cuts them where a node comes round again), or a depth is unknown, it is followed in full.
        private HashSet<NodeId> Chain(NodeId id, int lowest)
        {
            var nodes = new HashSet<NodeId>();
            var regular = lowest >= 0;
            NodeId? next = id;
            for (var guard = 0; guard < 256 && next is { } reached; guard++)
            {
                Work.Add(WorkKind.Followed);
                if (regular && Depth(reached) is var depth && depth >= 0 && depth < lowest)
                {
                    break;
                }

                if (!nodes.Add(reached) || graph.Find(reached)?.Node is not { } node)
                {
                    break;
                }

                var shapes = Shapes(node);
                for (var k = 0; k < shapes.Count; k++)
                {
                    if (!nodes.Add(shapes[k].Id))
                    {
                        regular = false;
                        break;
                    }

                    // A shape is as deep as its group (its chain goes on from the same last shape), unless its id stands
                    // for another node too, which no graph that saves holds: then nothing is assumed, and it is followed.
                    regular &= ReferenceEquals(graph.Find(shapes[k].Id)?.Node, shapes[k]) && Depth(shapes[k].Id) == Depth(reached);
                    node = shapes[k];
                }

                next = Next(node);
            }

            return nodes;
        }

        // How many links a chain runs from a node before it ends, following each node's last shape's base (Next), as
        // ChainOf follows it where nothing comes round again: 0 for a node whose chain ends with it. -1 where it never ends
        // (a chain that comes back on itself, which no graph that saves holds) or the node is part of such a chain.
        private int Depth(NodeId id)
        {
            if (_depths.TryGetValue(id, out var known))
            {
                return known;
            }

            // Followed up to a node whose depth is known, or the end; then each node on the way is one more than the next.
            var path = new List<NodeId>();
            var onPath = new HashSet<NodeId>();
            var at = (NodeId?)id;
            int end;
            while (true)
            {
                if (at is not { } here)
                {
                    end = 0; // the last node on the path ends the chain
                    break;
                }

                if (_depths.TryGetValue(here, out var depth))
                {
                    end = depth < 0 ? -1 : depth + 1;
                    break;
                }

                if (!onPath.Add(here))
                {
                    end = -1; // round again
                    break;
                }

                path.Add(here);
                at = graph.Find(here)?.Node is { } node ? Next(Last(node)) : null;
            }

            // `end` is the depth of the last node on the path; the others count up from it.
            for (var k = path.Count - 1; k >= 0; k--)
            {
                _depths[path[k]] = end < 0 ? -1 : end + (path.Count - 1 - k);
            }

            return _depths[id];
        }

        // A node's last shape, through groups, or the node itself.
        private Node Last(Node node) => Shapes(node) is { Count: > 0 } shapes ? shapes[^1] : node;

        private NodeId? Next(Node node)
        {
            if (!_next.TryGetValue(node, out var next))
            {
                // A base that is a function's input ends the chain there, as does one that isn't a whole node's result.
                _next[node] = next = Chains.BaseOf(graph, registry, node)?.Reference is { } reference and (NodeReference or PathReference) &&
                                     References.Resolve(graph, reference) is { Left.Count: 0, Target: var target } ? target : null;
            }

            return next;
        }

        private IReadOnlyList<Node> Shapes(Node node)
        {
            if (!_shapes.TryGetValue(node, out var shapes))
            {
                var list = new List<Node>();
                var seen = new HashSet<Node>(ReferenceEqualityComparer.Instance) { node };
                for (var at = node; at.Operation == Flow.Group && Flow.ShapeOf(at, registry.Find) is { } made && seen.Add(made); at = made)
                {
                    list.Add(made);
                }

                _shapes[node] = shapes = list;
            }

            return shapes;
        }
    }

    // Every step after a node, in its block, whose base is an earlier version of the node's own shape, in order.
    private static IEnumerable<(NodeId Step, NodeId WorksOn)> PassingOver(Graph graph, Registry registry, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            yield break;
        }

        IReadOnlySet<NodeId>? chain = null;
        foreach (var next in place.Nodes.Skip(place.Index + 1))
        {
            Work.Add(WorkKind.Followed);
            if (Chains.BaseOf(graph, registry, next) is var (_, reference) && References.Resolve(graph, reference) is { Left.Count: 0, Target: var worksOn } &&
                worksOn != id && (chain ??= Chains.ChainOf(graph, registry, new NodeReference(id)).Nodes).Contains(worksOn))
            {
                yield return (next.Id, worksOn);
            }
        }
    }

    /// <summary>A node and every node in its blocks.</summary>
    public static HashSet<NodeId> Inside(Node node)
    {
        var ids = new HashSet<NodeId>();
        Collect(node);
        return ids;

        void Collect(Node n)
        {
            ids.Add(n.Id);
            foreach (var inner in n.Blocks.SelectMany(b => b.Nodes))
            {
                Collect(inner);
            }
        }
    }
}
