using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;

namespace Kerf.Swarf.State;

/// <summary>
/// What Group these or Ungroup would do to a graph (<see cref="Grouping"/>): the graph after it, or why it can't be done;
/// and what is said or asked about it.
/// </summary>
/// <param name="Graph">The graph after it; null where it is refused.</param>
/// <param name="Refused">Why it can't be done, in the maker's words; null where it can.</param>
public sealed record Grouped(Graph? Graph, string? Refused)
{
    /// <summary>The group made (Group these), or the group taken away (Ungroup).</summary>
    public NodeId? Group { get; init; }

    /// <summary>The nodes wrapped (Group these) or let out (Ungroup), in their order.</summary>
    public IReadOnlyList<NodeId> Nodes { get; init; } = [];

    /// <summary>The nodes given a name on the way, so a path can reach them in the group (Group these), or given another
    /// name, where theirs is taken outside it (Ungroup): their ids, with the name they had (null for none).</summary>
    public IReadOnlyList<(NodeId Node, string? Was)> Named { get; init; } = [];

    /// <summary>Each input written again, so that it reaches what it reached before: the node, the parameter, and the
    /// input before and after.</summary>
    public IReadOnlyList<InputChange> Rewritten { get; init; } = [];

    /// <summary>What is asked before it is made, or null where nothing a maker mightn't expect changes: the graph's last
    /// node wrapped, or let out, so the graph's result is the group, or no longer is.</summary>
    public string? Question { get; init; }

    /// <summary>What the question says, said after it is made where it wasn't asked ("Don't ask again").</summary>
    public string? Unasked { get; init; }

    /// <summary>What is said once it is made: what was wrapped or let out, the inputs written again, any name given.</summary>
    public string? Note { get; init; }
}

/// <summary>
/// Wrapping sibling nodes in a group, and the inverse (the roadmap's phase 3, "Group these"; C15; D2 of
/// docs/format-4.md, "Several selected"). A group is a block of nodes whose named ones are its value, reached from outside
/// by a path (<c>group1.plate</c>), and whose shape is its last node that makes one (<see cref="Flow.ShapeOf(Node, Func{string, Operation?})"/>),
/// which goes wherever a shape goes. So the rule for what refers to a wrapped node from outside, kept by every edit here:
/// <list type="bullet">
/// <item><b>The group hands on its shape.</b> A plain reference to the node that is the group's shape, written where a
/// group goes as its shape (an input that takes a solid, a sketch, a curve or a mesh, never a group or any value; a
/// selector's Of), becomes a reference to the group: <c>cut2: target group1</c>. That is exactly what it was: the
/// evaluator, the view, the exports and the C# all take a group there as its shape.</item>
/// <item><b>Anything else reaches in by a path.</b> A reference to any other wrapped node, to the shape node where a
/// group wouldn't go as its shape (an input of any value, a function's input of a group, a made-by step's maker), or a
/// path into one, becomes a path into the group by the node's name: <c>group1.plate</c>, <c>group1.outline.width</c>.
/// A node such a path needs a name for and hasn't one is named, as a node is named on demand (D1): <c>box1</c>.</item>
/// <item><b>Inside, nothing changes.</b> The wrapped nodes see each other, and everything they saw outside, as before.</item>
/// </list>
/// Ungroup is the inverse: a reference to the group where it goes as its shape becomes a reference to its shape node, and
/// a path into it a reference to what it reaches, so Group these then Ungroup leaves the file as it was, byte for byte,
/// but for any name given on the way. What can't be kept is refused, saying why, never pointed at something else.
/// </summary>
public static class Grouping
{
    /// <summary>The stem a new group is named by: <c>group1</c>, as a new group node is.</summary>
    public const string Stem = "group";

    /// <summary>
    /// The nodes given, siblings side by side, wrapped in a new group in their place (Group these). Refused, saying why,
    /// where they aren't siblings side by side, where they are a sketch's own drawing, where the block's owner gives its
    /// last node and that is among them (an if's branch, a loop's body, a function's), where a List would hold another
    /// value that something uses whole, where one of them that the group would hold by name fails (a group fails with a
    /// named node that does), where every shape among them is off, or where a reference to one couldn't be kept. The
    /// graph's last node among them is asked about first (<see cref="Grouped.Question"/>): the graph's result is then the
    /// group.
    /// </summary>
    /// <param name="graph">The graph.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="ids">The nodes to wrap.</param>
    /// <param name="result">Each node's result where known (none: nothing is known to fail).</param>
    public static Grouped These(Graph graph, Registry registry, IReadOnlyList<NodeId> ids, Func<NodeId, Value?>? result = null)
    {
        if (ids.Count == 0)
        {
            return new(null, "Nothing is selected to group: select the nodes to put in a group first.");
        }

        if (ids.Any(i => graph.Find(i) is null))
        {
            return new(null, "Nothing was grouped: a node selected is no longer in the graph.");
        }

        if (ids.Select(i => Selecting.LevelOf(graph, i)).Distinct().Count() > 1)
        {
            return new(null, "Nothing was grouped: those nodes aren't in one block (or all at the top), and a group wraps nodes side by side.");
        }

        var place = graph.Find(ids[0])!;
        var nodes = place.Nodes;
        var chosen = ids.ToHashSet();
        var at = nodes.Select((n, i) => (n.Id, i)).Where(e => chosen.Contains(e.Id)).Select(e => e.i).ToList();
        var (first, last) = (at.Min(), at.Max());
        var owner = place.Owners.Count > 0 ? place.Owners[^1].Owner : null;
        if (owner?.Operation == Flow.Sketch)
        {
            return new(null, $"A sketch's lines, points, constraints and dimensions are its drawing, solved whole, so they can't be put in a group. Group {Telling.Name(graph, owner.Id)} itself, with the nodes beside it.");
        }

        if (last - first + 1 != at.Count)
        {
            // Gathering them first would move nodes the maker didn't select, and where one between is used by one of them
            // it would have to be wrapped too: a drag gathers them, where it can be seen.
            var between = nodes.Skip(first).Take(last - first + 1).Where(n => !chosen.Contains(n.Id)).Select(n => Telling.Name(graph, n.Id)).ToList();
            return new(null, $"A group wraps nodes side by side, and {Listed(between)} {(between.Count == 1 ? "is" : "are")} between those selected. " +
                             $"Select {(between.Count == 1 ? "it" : "them")} too, or drag the nodes together first (a drag gathers them), then group them.");
        }

        var wrapped = nodes.Skip(first).Take(at.Count).ToList();
        if (wrapped.Where(n => n.IsParameter).Select(n => Telling.Name(graph, n.Id)).ToList() is { Count: > 0 } parameters)
        {
            // Only a top-level Number or Choice can be one of the graph's parameters, the exported method's arguments (C8).
            return new(null, $"{Listed(parameters)} {(parameters.Count == 1 ? "is a parameter" : "are parameters")} of the graph, which only a node at the top can be: " +
                             $"in a group, the exported C# would lose {(parameters.Count == 1 ? "it" : "them")} as its arguments. Leave {(parameters.Count == 1 ? "it" : "them")} out, " +
                             "or untick \"A parameter of the graph\" first.");
        }

        string? question = null, unasked = null;
        var offs = HandingOn.Offs(graph, registry);
        Func<string, Operation?> find = id => Commands.OperationOf(graph, registry, id);
        var probe = new Node(NodeId.New(), null, Flow.Group, registry.Find(Flow.Group)?.Version ?? 1, SchematiqDictionary.Empty<string, Argument>(StringComparer.Ordinal))
            .WithBlock(Flow.BlocksOf(Flow.Group)[0], SchematiqList.Create(wrapped.ToArray()));
        var shape = Flow.ShapeOf(probe, find);
        // The shape as the evaluator takes it: passing over a node off with nothing to hand on.
        var shapeNow = Flow.ShapeOf(probe, find, id => offs.TryGetValue(id, out var off) && !off.Passes);
        if (shape is not null && shapeNow is null)
        {
            return new(null, $"Every node among them that makes a shape is off ({Listed([.. wrapped.Where(n => offs.ContainsKey(n.Id)).Select(n => Telling.Name(graph, n.Id))])}), " +
                             "so the group would have no shape while they are, and what it gives would differ from what they gave. Switch one back on first, or group them with a node that makes a shape.");
        }

        // What their block gives, where it gives its last node, is among them when every node after them hands nothing on
        // (a reference image, a node off with nothing): the last of them that hands something on, or, where none does,
        // what is before them. In a group it would be the group.
        bool Nothing(Node n) => HandsNothing(registry, offs, graph, n);
        if (nodes.Skip(last + 1).All(Nothing))
        {
            var giver = wrapped.LastOrDefault(n => !Nothing(n));
            var named = Telling.Name(graph, (giver ?? wrapped[^1]).Id);
            var gives = giver is null ? $"what is before them, as {Listed([.. wrapped.Select(n => Telling.Name(graph, n.Id))])} hand{(wrapped.Count == 1 ? "s" : "")} nothing on" : named;
            if (owner is not null && Flow.TakesFrom(owner.Operation))
            {
                return new(null, $"{Telling.Name(graph, owner.Id)} gives the last node of its block, {gives}: in a group, it would give the group instead, and what uses it could change. " +
                                 $"Leave {named} out, or group nodes above it.");
            }

            if (owner is null && place.Function is { } function)
            {
                return new(null, $"The function {function.Name} gives its body's last node, {gives}: in a group, it would give the group instead, and every call of it could change. " +
                                 $"Leave {named} out, or group nodes above it.");
            }

            if (owner is null)
            {
                // The graph's result is its last node (D20). As the group's shape, what the view shows and STL, 3MF and STEP
                // export is the same; anything else would change the model, and is refused.
                if (giver is null || shape?.Id != giver.Id || offs.ContainsKey(shape.Id))
                {
                    return new(null, $"The graph's result is its last node, {gives}: in a group, the result would be the group, whose shape is {(shapeNow is null ? "nothing" : Telling.Name(graph, shapeNow.Id))}, " +
                                     $"so the model would change. Leave {named} out, or group nodes above it.");
                }

                unasked = $"The group is the graph's last node now, and so its result: the view and STL, 3MF and STEP exports show its shape, {named}, as before; " +
                          "check names the group, and the exported C#'s Build gives the group's named nodes.";
                question = $"Group {Counted(wrapped.Count)} ({Listed([.. wrapped.Select(n => Telling.Name(graph, n.Id))])})? {named} is the graph's last node: the group will be, " +
                           $"so the graph's result will be the group. The view and STL, 3MF and STEP exports show its shape, {named}, as now; " +
                           "check names the group, and the exported C#'s Build gives the group's named nodes.";
            }
        }

        // What holds them changes too: a List's items, a group's named nodes. Whatever sees it whole must not.
        var holding = Holding(graph, registry, place);
        if (holding.Why is { } whole)
        {
            return new(null, owner?.Operation == Flow.List
                ? $"In a List a group is one item, so {Telling.Name(graph, owner.Id)} would hold {nodes.Count - wrapped.Count + 1} items where it holds {nodes.Count}, and {whole}. " +
                  "Group them outside the List, or group nodes of a List nothing uses whole."
                : $"What {Telling.Name(graph, holding.Holder!.Value)} holds would change, a group in their place, and {whole}. Give that something else first, or group nodes it doesn't hold.");
        }

        if (holding.Ask)
        {
            var holder = Telling.Name(graph, holding.Holder!.Value);
            unasked = $"{holder} is the graph's result, and what it holds is now in the group: the view and STL, 3MF and STEP exports show the same shape as before, and the exported C#'s Build gives {holder}'s named nodes as they now are.";
            question = $"Group {Counted(wrapped.Count)} ({Listed([.. wrapped.Select(n => Telling.Name(graph, n.Id))])})? {holder} is the graph's result, and what it holds will be in the group: " +
                       $"the view and STL, 3MF and STEP exports show the same shape as now, and the exported C#'s Build gives {holder}'s named nodes as they will be.";
        }

        // The group in their place, named as a new group is.
        var group = probe with { Id = NodeId.New() };
        var after = graph.RemoveAll([.. wrapped.Skip(1).Select(n => n.Id)]).InsertAfter(wrapped[0].Id, group).Remove(wrapped[0].Id);
        after = after.EnsureNamed(group.Id, find(Flow.Group)?.NameStem ?? Stem);

        // What moved: the wrapped nodes and all inside them; in a List, the items after them too, whose numbers change.
        var moved = new HashSet<NodeId>(wrapped.SelectMany(Deleting.Inside));
        if (owner?.Operation == Flow.List)
        {
            moved.UnionWith(nodes.Skip(last + 1).SelectMany(Deleting.Inside));
        }

        // The group is written for its shape only where that is a solid or a mesh, as worked out: a list's value through a
        // group leaves out what is off in it otherwise, and the exported C# follows a sketch's plane through a path into a
        // group, not through the group. Not known yet, by the path.
        var handsOn = shape is not null && !offs.ContainsKey(shape.Id) && result?.Invoke(shape.Id) is PartValue or MeshValue ? shape.Id : (NodeId?)null;
        var (written, refused, named2) = Rewrite(graph, after, registry, moved, inside: wrapped.SelectMany(Deleting.Inside).ToHashSet(), forShape: t => t == handsOn ? group.Id : null, toGroup: group.Id);
        if (refused is not null)
        {
            return new(null, refused);
        }

        // A group fails with any node it holds by name that fails (one named on the way too), and with its shape: everything
        // that used one of them would then fail with it. Said and refused, never made to fail.
        if (result is not null)
        {
            foreach (var n in wrapped)
            {
                var member = written.Graph[n.Id].Name is not null && find(n.Operation)?.HandsNothingOn != true;
                if ((member || n.Id == shapeNow?.Id) && OffValue.Shown(result(n.Id)) is ErrorValue { Code: not "swarf.not-taken" } failed)
                {
                    return new(null, $"{Telling.Name(graph, n.Id)} fails ({failed.Message.TrimEnd('.')}): a group fails with any node it holds by name, and with its shape, " +
                                     $"and everything using the group would fail with it. Mend {Telling.Name(graph, n.Id)} first, or leave it out.");
                }
            }
        }

        var rewritten = written.Changes;
        return new(written.Graph, null)
        {
            Group = group.Id,
            Nodes = [.. wrapped.Select(n => n.Id)],
            Named = named2,
            Rewritten = rewritten,
            Question = question,
            Unasked = unasked,
            Note = Note(written.Graph, registry, $"Grouped {Counted(wrapped.Count)} in {written.Graph[group.Id].Name}", rewritten, named2, given: true),
        };
    }

    /// <summary>
    /// A group's nodes let out into its place, and the group taken away (Ungroup): the inverse of <see cref="These"/>.
    /// A reference to the group where it goes as its shape becomes a reference to its shape node; a path into it, a
    /// reference to what it reaches. Refused, saying why, where the group is used as a whole (an input of a group or of any
    /// value, a function's input of a group, a made-by step), as a shape it hasn't got or whose node is off, where it is
    /// suppressed, where its block's owner gives its last node and that is the group, or where a List would hold another
    /// value that something uses whole. A name inside it that is taken outside is given its next free number, and said.
    /// The graph's last node is asked about first, as for <see cref="These"/>.
    /// </summary>
    public static Grouped Ungroup(Graph graph, Registry registry, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return new(null, "Nothing was ungrouped: that node is no longer in the graph.");
        }

        var group = place.Node;
        var name = Telling.Name(graph, id);
        if (group.Operation != Flow.Group)
        {
            return new(null, $"{name} isn't a group, so there is nothing to ungroup: select a group.");
        }

        if (group.Suppressed)
        {
            return new(null, $"{name} is suppressed, so everything in it is off with it: let out, each would be on again. Switch {name} back on first, then ungroup it.");
        }

        var inner = group.Block(Flow.BlocksOf(Flow.Group)[0])?.Nodes ?? SchematiqList.Empty<Node>();
        var nodes = place.Nodes;
        var owner = place.Owners.Count > 0 ? place.Owners[^1].Owner : null;
        Func<string, Operation?> find = op => Commands.OperationOf(graph, registry, op);
        var offs = HandingOn.Offs(graph, registry);
        var shape = Flow.ShapeOf(group, find);
        string? question = null, unasked = null;
        bool Nothing(Node n) => HandsNothing(registry, offs, graph, n);
        if (nodes.Skip(place.Index + 1).All(Nothing))
        {
            var giver = inner.LastOrDefault(n => !Nothing(n));
            var gives = giver is null ? "the node before it" : Telling.Name(graph, giver.Id);
            if (owner is not null && Flow.TakesFrom(owner.Operation))
            {
                return new(null, $"{Telling.Name(graph, owner.Id)} gives the last node of its block, {name}: ungrouped, it would give {gives} instead, " +
                                 "and what uses it could change. Add a step after the group first, or move the nodes out of it one by one.");
            }

            if (owner is null && place.Function is { } function)
            {
                return new(null, $"The function {function.Name} gives its body's last node, {name}: ungrouped, it would give {gives} instead, " +
                                 "and every call of it could change.");
            }

            if (owner is null)
            {
                if (giver is null || shape?.Id != giver.Id || offs.ContainsKey(shape.Id))
                {
                    return new(null, $"{name} is the graph's last node, and so its result, whose shape is {(shape is null ? "nothing" : Telling.Name(graph, shape.Id))}: ungrouped, the result would be " +
                                     $"{gives}, so the model would change. Add a step after the group first, or ungroup a group above the last.");
                }

                unasked = $"{gives} is the graph's last node now, and so its result, not the group: the view and STL, 3MF and STEP exports show the same shape as before; " +
                          "check names it, and the exported C#'s Build gives it in place of the group's named nodes.";
                question = $"Ungroup {name}? It is the graph's last node: {gives} will be, so the graph's result will be {gives} itself, not the group. " +
                           "The view and STL, 3MF and STEP exports show the same shape as now; check names it, and the exported C#'s Build gives it in place of the group's named nodes.";
            }
        }

        var holding = Holding(graph, registry, place);
        if (holding.Why is { } whole)
        {
            return new(null, owner?.Operation == Flow.List
                ? $"In a List a group is one item, so {Telling.Name(graph, owner.Id)} would hold {nodes.Count - 1 + inner.Count} items where it holds {nodes.Count}, and {whole}. " +
                  "Move the nodes out of the group one by one instead."
                : $"What {Telling.Name(graph, holding.Holder!.Value)} holds would change, {name}'s nodes in its place, and {whole}. Give that something else first, or move the nodes out one by one.");
        }

        if (holding.Ask)
        {
            var holder = Telling.Name(graph, holding.Holder!.Value);
            unasked = $"{holder} is the graph's result, and what it holds is now let out of {name}: the view and STL, 3MF and STEP exports show the same shape as before, and the exported C#'s Build gives {holder}'s named nodes as they now are.";
            question = $"Ungroup {name}? {holder} is the graph's result, and what it holds will be let out of {name}: the view and STL, 3MF and STEP exports show the same shape as now, " +
                       $"and the exported C#'s Build gives {holder}'s named nodes as they will be.";
        }

        // The names inside it now live outside it: one taken there is given its next free number, and said.
        var after = graph;
        var renamed = new List<(NodeId, string?)>();
        var outside = graph.NameNeighbours(id).Where(n => n.Id != id).Select(n => n.Name).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var n in graph.EveryNode().Where(n => n.Name is not null && graph.NameScope(n.Id) == id))
        {
            if (outside.Contains(n.Name!))
            {
                var free = Free(n.Name!, outside);
                after = after.Replace(after[n.Id].WithName(free));
                renamed.Add((n.Id, n.Name));
            }

            outside.Add(after[n.Id].Name!);
        }

        after = inner.Count == 0 ? after.Remove(id) : after.InsertAllAfter(id, [.. inner.Select(n => after[n.Id])]).Remove(id);
        var moved = new HashSet<NodeId>(Deleting.Inside(group));
        if (owner?.Operation == Flow.List)
        {
            moved.UnionWith(nodes.Skip(place.Index + 1).SelectMany(Deleting.Inside));
        }

        var handsOn = shape is not null && !(offs.TryGetValue(shape.Id, out var off) && !off.Passes) ? shape.Id : (NodeId?)null;
        var (written, refused, _) = Rewrite(graph, after, registry, moved, inside: new HashSet<NodeId>(), forShape: _ => null, fromGroup: (id, handsOn, shape));
        if (refused is not null)
        {
            return new(null, refused);
        }

        return new(written.Graph, null)
        {
            Group = id,
            Nodes = [.. inner.Select(n => n.Id)],
            Named = renamed,
            Rewritten = written.Changes,
            Question = question,
            Unasked = unasked,
            Note = Note(written.Graph, registry, inner.Count == 0 ? $"Ungrouped {name}, which held nothing" : $"Ungrouped {name}: {Counted(inner.Count)} let out in its place", written.Changes, renamed, given: false),
        };
    }

    // The graph with every reference into what moved written again to reach what it reached before, from where it now is.
    // Group these: toGroup is the new group, forShape gives it for a reference to its shape node where it goes as a shape,
    // and a node a path needs a name for is named. Ungroup: fromGroup is the group taken away, with the node it hands on as
    // its shape (null where it can't), and a reference to it is written as that, or refused.
    private static ((Graph Graph, IReadOnlyList<InputChange> Changes) Written, string? Refused, IReadOnlyList<(NodeId, string?)> Named) Rewrite(
        Graph before, Graph after, Registry registry, IReadOnlySet<NodeId> moved, IReadOnlySet<NodeId> inside, Func<NodeId, NodeId?> forShape,
        NodeId? toGroup = null, (NodeId Group, NodeId? HandsOn, Node? Shape)? fromGroup = null)
    {
        var offs = HandingOn.Offs(before, registry);
        // The nodes a made-by step names: the exported C# checks what a maker made from what it was given, so a maker is
        // given what it was, never the group for its shape.
        var makers = Tree.AllNodes(before).SelectMany(n => Nested.All(n.Arguments.Values)).OfType<Selector>()
            .SelectMany(selector => selector.Steps?.Steps.OfType<Core.Selection.MadeByStep>() ?? [])
            .Select(step => HandingOn.Resolve(before, step.Node)?.Target).OfType<NodeId>().ToHashSet();
        var named = new List<(NodeId, string?)>();
        // Twice: first to find the nodes a path needs a name for, named; then each written with the names it now has.
        for (var pass = 0; pass < 2; pass++)
        {
            var sight = new Tree.Sight(after);
            var changes = new List<InputChange>();
            var graph = after;
            string? refused = null;
            var needs = new List<NodeId>();
            foreach (var node in Tree.AllNodes(after))
            {
                var operation = Commands.OperationOf(after, registry, node.Operation);
                var arguments = node.Arguments;
                foreach (var (parameter, argument) in node.Arguments)
                {
                    var p = operation?.Parameter(parameter);
                    var again = Again(argument, node.Id, p is not null && Takes(p), p is not null && Stands(p));
                    if (!ReferenceEquals(again, argument))
                    {
                        arguments = arguments.SetItem(parameter, again);
                        changes.Add(new InputChange(node.Id, parameter, argument, again));
                    }
                }

                if (!ReferenceEquals(arguments, node.Arguments))
                {
                    graph = graph.Replace(graph[node.Id] with { Arguments = arguments });
                }
            }

            if (refused is not null)
            {
                return ((after, []), refused, named);
            }

            if (needs.Count == 0)
            {
                return ((graph, changes), null, named);
            }

            if (pass == 1)
            {
                break;
            }

            foreach (var id in needs.Distinct())
            {
                if (after[id].Name is null)
                {
                    named.Add((id, null));
                    after = after.EnsureNamed(id, Commands.OperationOf(after, registry, after[id].Operation)?.NameStem ?? "node");
                }
            }

            // A reference written again: to what it reached before, from where its node now is.
            // asShape: a group given there goes as its shape; stands: the group may be written there for it (Stands).
            Argument Again(Argument argument, NodeId from, bool asShape, bool stands = false)
            {
                switch (argument)
                {
                    case NodeReference or PathReference when HandingOn.Resolve(before, argument) is { } reached && moved.Contains(reached.Target) &&
                                                             !References.Holds(before, reached.Target, from):
                    {
                        var target = reached.Target;
                        if (fromGroup is { } taken && target == taken.Group)
                        {
                            // A reference to the group taken away: as a shape, its shape node; a whole use can't be kept.
                            if (reached.Left.Count > 0)
                            {
                                refused ??= $"{Telling.Name(before, from)} reaches into {Telling.Name(before, taken.Group)} by {Expressions.Write(before, from, argument)}, which names nothing in it, so ungrouping can't keep it. Choose its input again first.";
                                return argument;
                            }

                            if (!asShape)
                            {
                                refused ??= $"{Telling.Name(before, from)} takes {Telling.Name(before, taken.Group)} as a whole ({Said(before, from, argument)}), so it can't be ungrouped: that use would have nothing to take. " +
                                            "Give that input something else first.";
                                return argument;
                            }

                            if (taken.HandsOn is not { } handsOn)
                            {
                                refused ??= taken.Shape is null
                                    ? $"{Telling.Name(before, from)} takes {Telling.Name(before, taken.Group)} as a shape, and it has none, so ungrouping can't keep that use. Give that input something else first."
                                    : $"{Telling.Name(before, from)} takes {Telling.Name(before, taken.Group)} as its shape, {Telling.Name(before, taken.Shape.Id)}, which is off with nothing to hand on, so the group gives an earlier shape: " +
                                      $"ungrouped, it would take {Telling.Name(before, taken.Shape.Id)} itself. Switch it back on first.";
                                return argument;
                            }

                            target = handsOn;
                        }

                        // Group these: a reference to the group's shape node, where a group goes as its shape, is the group;
                        // from inside the group, it is the node itself as before. Not from a node that is off, which hands
                        // its base on whole (a group, not its shape); nor where the group would be reached by a list's item
                        // number, which the exported C# doesn't take as the group's shape: both go by the path.
                        var whole = reached.Left.Count == 0 && stands && !inside.Contains(from) && !offs.ContainsKey(from) && !makers.Contains(from) ? forShape(target) : null;
                        if (whole is { } toWhole && References.Express(sight, from, toWhole, []) is PathReference through && through.Steps.Any(step => step is IndexStep))
                        {
                            whole = null;
                        }

                        var written = References.Express(sight, from, whole ?? target, whole is null ? reached.Left : []);
                        if (written is null)
                        {
                            if (pass == 0 && toGroup is not null && Unnamed(after, target, toGroup.Value) is { Count: > 0 } unnamed)
                            {
                                needs.AddRange(unnamed);
                                return argument;
                            }

                            refused ??= $"{Telling.Name(before, from)}'s input {Said(before, from, argument)} couldn't be written from where it now is, so nothing was {(toGroup is null ? "ungrouped" : "grouped")}.";
                            return argument;
                        }

                        return written.Equals(argument) ? argument : written;
                    }

                    case Selector selector:
                    {
                        // Its Of is where a group goes as its shape; whatever its steps hold (a made-by step's maker) isn't.
                        // With a made-by step, the Of goes by the path too: the step's maker must be the Of's own node, as
                        // the exported C# checks it by the node each names.
                        var of = true;
                        var madeBy = selector.Steps?.Steps.Any(step => step is Core.Selection.MadeByStep) == true;
                        return selector.Following(inner =>
                        {
                            var shape = of;
                            of = false;
                            return Again(inner, from, shape, shape && !madeBy);
                        });
                    }

                    case Call call:
                    {
                        var operation = Commands.OperationOf(before, registry, call.Operation);
                        var arguments = call.Arguments;
                        foreach (var (name, inner) in call.Arguments)
                        {
                            var now = Again(inner, from, operation?.Parameter(name) is { } p && Takes(p));
                            if (!ReferenceEquals(now, inner))
                            {
                                arguments = arguments.SetItem(name, now);
                            }
                        }

                        return ReferenceEquals(arguments, call.Arguments) ? call : call with { Arguments = arguments };
                    }

                    case ArgumentList:
                        return Nested.With(argument, inner => Again(inner, from, false));
                    default:
                        return argument;
                }
            }
        }

        return ((after, []), "A reference into the group couldn't be written, even with its nodes named, so nothing was done.", named);
    }

    /// <summary>Whether a group given for a parameter goes as its shape: a parameter of a solid, a sketch, a curve or a
    /// mesh, that takes no group, or value of any kind, as it is. (The evaluator gives a group as its shape to any
    /// parameter that doesn't take a group; these are the ones whose shape this edit writes it for.)</summary>
    public static bool Takes(Parameter parameter) =>
        parameter.Kind is ValueKind.Part or ValueKind.Sketch or ValueKind.Curve or ValueKind.Mesh &&
        !parameter.AlsoAccepts.Any(kind => kind is ValueKind.Group or ValueKind.Any);

    /// <summary>Whether Group these writes the group for its shape node in a parameter (<see cref="Takes"/>, but for a
    /// sketch's: the exported C# follows a sketch's plane, which a Revolve's axis and a plane of a sketch take, through a
    /// path into a group, not through the group itself).</summary>
    private static bool Stands(Parameter parameter) => Takes(parameter) && parameter.Kind != ValueKind.Sketch;

    // Whether a node hands nothing on, as a block's result passes it over: a kind that never does (a reference image), or
    // one off with nothing to hand on.
    private static bool HandsNothing(Registry registry, IReadOnlyDictionary<NodeId, Off> offs, Graph graph, Node node) =>
        Commands.OperationOf(graph, registry, node.Operation)?.HandsNothingOn == true || offs.TryGetValue(node.Id, out var off) && !off.Passes;

    // The nodes a path from outside a group to a node in it needs a name for: the node and each node holding it, up to the
    // group, that a group holds and has none.
    private static List<NodeId> Unnamed(Graph graph, NodeId target, NodeId group)
    {
        var found = new List<NodeId>();
        for (var current = target; current != group && graph.Find(current) is { Owners.Count: > 0 } place; current = place.Owners[^1].Owner.Id)
        {
            if (place.Owners[^1].Owner.Operation == Flow.Group && place.Node.Name is null)
            {
                found.Add(current);
            }
        }

        return found;
    }

    /// <summary>
    /// Whether the groups and lists holding a place can take a change in what they hold (a List's items, a group's named
    /// nodes): <c>Why</c> not, where something sees one of them whole (a List by any reference to it; a group by one where
    /// it doesn't go as its shape, which is unchanged), or one is what a block gives (the last node of a branch, a loop's
    /// body or a function's; a List as the graph's result or a group's shape). A group that is the graph's result is
    /// <c>Ask</c>ed about: what the view and the exports show is the same, but the exported C# gives its named nodes. Walked
    /// out from the place's own block while the blocks are groups' or lists'.
    /// </summary>
    private static (string? Why, bool Ask, NodeId? Holder) Holding(Graph graph, Registry registry, NodePlace place)
    {
        var direct = place.Owners.Count > 0 ? place.Owners[^1].Owner.Id : (NodeId?)null;
        for (var current = place; current.Owners.Count > 0 && current.Owners[^1].Owner.Operation is Flow.Group or Flow.List;)
        {
            var holder = current.Owners[^1].Owner;
            var list = holder.Operation == Flow.List;
            var it = holder.Id == direct ? "it" : Telling.Name(graph, holder.Id);
            foreach (var (user, argument, asShape) in Uses(graph, registry))
            {
                if (HandingOn.Resolve(graph, argument) is { } reached && reached.Target == holder.Id && !References.Holds(graph, holder.Id, user) &&
                    (list || !asShape || reached.Left.Count > 0))
                {
                    return ($"{Telling.Name(graph, user)} uses {it} {(list ? "whole" : "as a whole, not as its shape")}", false, holder.Id);
                }
            }

            var at = graph.Find(holder.Id)!;
            var owner = at.Owners.Count > 0 ? at.Owners[^1].Owner : null;
            var offs = HandingOn.Offs(graph, registry);
            var lastHere = at.Nodes.Skip(at.Index + 1).All(n => HandsNothing(registry, offs, graph, n));
            if (lastHere && owner is null && at.Function is { } function)
            {
                return ($"{it} is what the function {function.Name} gives", false, holder.Id);
            }

            if (lastHere && owner is not null && Flow.TakesFrom(owner.Operation))
            {
                return ($"{it} is what {Telling.Name(graph, owner.Id)} gives", false, holder.Id);
            }

            if (lastHere && owner is null)
            {
                return list ? ($"{it} is the graph's result", false, holder.Id) : (null, true, holder.Id);
            }

            if (list && owner?.Operation == Flow.Group && Flow.ShapeOf(owner, op => Commands.OperationOf(graph, registry, op))?.Id == holder.Id)
            {
                return ($"{it} is {Telling.Name(graph, owner.Id)}'s shape", false, holder.Id);
            }

            current = at;
        }

        return (null, false, null);
    }

    /// <summary>Every reference in the graph and its functions' bodies (at any depth: a selector's Of and steps, a call's
    /// operands, a list of them), with its node and whether a group given there goes as its shape (<see cref="Takes"/>).</summary>
    public static IEnumerable<(NodeId User, Argument Argument, bool AsShape)> Uses(Graph graph, Registry registry)
    {
        foreach (var node in Tree.AllNodes(graph))
        {
            var operation = Commands.OperationOf(graph, registry, node.Operation);
            foreach (var (parameter, argument) in node.Arguments)
            {
                foreach (var (reference, asShape) in Walk(argument, operation?.Parameter(parameter) is { } p && Takes(p)))
                {
                    yield return (node.Id, reference, asShape);
                }
            }
        }

        IEnumerable<(Argument, bool)> Walk(Argument argument, bool asShape)
        {
            switch (argument)
            {
                case NodeReference or PathReference:
                    yield return (argument, asShape);
                    break;
                case Selector selector:
                    // Its Of is where a group goes as its shape; whatever its steps hold isn't.
                    foreach (var r in Walk(selector.Of, true).Concat(selector.Arguments.Skip(1).SelectMany(a => Walk(a, false))))
                    {
                        yield return r;
                    }

                    break;
                case Call call:
                    var operation = Commands.OperationOf(graph, registry, call.Operation);
                    foreach (var (name, inner) in call.Arguments)
                    {
                        foreach (var r in Walk(inner, operation?.Parameter(name) is { } p && Takes(p)))
                        {
                            yield return r;
                        }
                    }

                    break;
                case ArgumentList list:
                    foreach (var r in list.Items.SelectMany(a => Walk(a, false)))
                    {
                        yield return r;
                    }

                    break;
            }
        }
    }

    // What was done, said: the inputs written again and the names given.
    private static string Note(Graph graph, Registry registry, string done, IReadOnlyList<InputChange> rewritten, IReadOnlyList<(NodeId Node, string? Was)> named, bool given)
    {
        var text = new System.Text.StringBuilder(done).Append('.');
        if (rewritten.Count > 0)
        {
            var each = rewritten.Take(4).Select(c =>
            {
                var operation = Commands.OperationOf(graph, registry, graph[c.Node].Operation);
                var parameter = operation?.Parameter(c.Parameter)?.DisplayName.ToLowerInvariant() ?? c.Parameter;
                return $"{Telling.Name(graph, c.Node)}'s {parameter} is {Expressions.Write(graph, c.Node, c.Now!)}";
            });
            text.Append(' ').Append(rewritten.Count == 1 ? "1 input reaches the same node from where it now is: " : $"{rewritten.Count} inputs reach the same nodes from where they now are: ")
                .Append(string.Join("; ", each)).Append(rewritten.Count > 4 ? "; …" : "").Append('.');
        }

        if (named.Count > 0)
        {
            var names = named.Select(n => given ? graph[n.Node].Name! : $"{n.Was} is {graph[n.Node].Name}");
            text.Append(' ').Append(given
                ? $"Named {Listed([.. names])}, so {(named.Count == 1 ? "it" : "they")} can be reached in the group by name."
                : $"Renamed, as {(named.Count == 1 ? "its name was" : "their names were")} taken outside the group: {Listed([.. names])}.");
        }

        return text.ToString();
    }

    private static string Said(Graph graph, NodeId from, Argument argument) => Expressions.Write(graph, from, argument);

    private static string Counted(int count) => Telling.Count(count, "node");

    // A name's next free number among those taken: body2, body3.
    private static string Free(string name, HashSet<string> taken)
    {
        var digits = name.Length;
        while (digits > 0 && char.IsAsciiDigit(name[digits - 1]))
        {
            digits--;
        }

        var stem = digits == 0 ? name : name[..digits];
        var n = digits < name.Length && digits > 0 && int.TryParse(name[digits..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number + 1 : 2;
        while (taken.Contains($"{stem}{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}"))
        {
            n++;
        }

        return $"{stem}{n.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
    }

    private static string Listed(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };
}
