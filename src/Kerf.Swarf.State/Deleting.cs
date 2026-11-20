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
    public bool Asks { get; init; } = Told.Changes.Count > 0 || Told.Missing.Count > 0 || Told.Owners.Count > 0 || Told.Case is not null;

    /// <summary>The question's first word: "Delete" a node, "Remove" a case or a function's input.</summary>
    public string Verb { get; init; } = "Delete";
}

/// <summary>Deleting a node (D2 of docs/format-4.md): its users are handed its base where it has one and the kind fits;
/// every other use is taken away, and that input says what it needs. A reference to a node that isn't there is never
/// left in the graph.</summary>
public static class Deleting
{
    /// <summary>What deleting a node would do; null if it isn't in the graph.</summary>
    public static Deletion? Plan(Graph graph, Registry registry, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return null;
        }

        var deleted = place.Node;
        var gone = Inside(deleted);
        var name = deleted.Name ?? $"the {Commands.OperationOf(graph, registry, deleted.Operation)?.DisplayName ?? "node"} it used";
        var removed = graph.Remove(id);
        var @base = Chains.BaseOf(graph, registry, deleted)?.Reference;
        var baseGives = @base is null ? ValueKind.Any : Chains.Gives(graph, registry, id, @base);
        var handed = new List<InputChange>();
        var missing = new List<InputChange>();
        var after = graph;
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

        // What only the deleted node used, which nothing uses now (and isn't the last of its block, or a list's item).
        var before = new Dependencies(graph);
        var told = new Told
        {
            Deleted = deleted.Name ?? Tree.Label(graph, id), Changes = handed, Missing = missing, Base = @base,
            Owner = Chains.Without(graph, registry, id),
        };

        var withUsers = after;
        after = after.Remove(id);
        // Deleting a list's item moves the items after it up one: a reference to one of them by its place is written
        // again to reach the item it reached (holes[3] becomes holes[2]), as a move writes it.
        if (place.Owners.Count > 0 && place.Owners[^1].Owner.Operation == Flow.List)
        {
            after = References.Rewrite(withUsers, after).Graph;
        }

        var unused = before.Uses(id).Where(u => !gone.Contains(u) && before.UsedBy(u).All(gone.Contains) && Unused(after, registry, u)).ToList();
        return new Deletion(id, deleted.Name ?? Tree.Label(graph, id), after, told with { Unused = unused });

        // An argument with every use of what is deleted handed on or taken away: what it is now (null: nothing left of
        // it), whether anything was handed on, and whether anything was lost.
        (Argument? Now, bool Handed, bool Lost) Again(Node user, Parameter? parameter, Argument argument)
        {
            switch (argument)
            {
                case NodeReference or PathReference when Reaches(argument) is { } reached:
                    return reached && HandOn(user, parameter) is { } given ? (given, true, false) : (null, false, true);
                case LoopVariable variable when gone.Contains(variable.Loop):
                    return (null, false, true);
                case Selector selector:
                {
                    // A selector keeps its steps, and what it selected, when something it refers to goes or is handed
                    // on (D4): its shape, or a number one of its steps takes (D5). Neither is ever left out, so one
                    // that can't be handed on says what it was. It is the same selector, its references followed.
                    var (handedAny, lostAny) = (false, false);
                    var followed = selector.Following(inner =>
                    {
                        var takes = ReferenceEquals(inner, selector.Of) ? Selectors.Shape : Core.Selection.SelectorStep.TakeParameter;
                        var (now, wasHanded, lost) = Again(user, takes, inner);
                        (handedAny, lostAny) = (handedAny || wasHanded, lostAny || lost);
                        return wasHanded || lost ? now ?? Gone(user, takes, inner) : inner;
                    });
                    return handedAny || lostAny ? (followed, handedAny, lostAny) : (argument, false, false);
                }

                case Call call when Literals.IsVector(call):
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

                        now ??= p is null or { Default: null, Optional: false } ? null : Gone(user, p, value);
                        arguments = now is null ? arguments.Remove(name) : arguments.SetItem(name, now);
                        (handedAny, lostAny) = (handedAny || wasHanded, lostAny || lost);
                    }

                    return (call with { Arguments = arguments }, handedAny, lostAny);
                }

                // An expression is one input, kept or taken whole: half a sum means nothing.
                case Call call when Uses(call):
                    return (null, false, true);
                default:
                    return (argument, false, false);
            }
        }

        // Whether a reference reaches what is deleted: null if it doesn't; true if it reaches the deleted node itself,
        // whole (plainly, or by a path through a group or list to it); false if it reaches into it, or to a node in it.
        bool? Reaches(Argument reference)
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
            return gone.Contains(reached.Target) || gone.Contains(root) ? reached.Target == id && reached.Left.Count == 0 : null;
        }

        bool Uses(Argument argument) => argument switch
        {
            NodeReference or PathReference => Reaches(argument) is not null,
            LoopVariable v => gone.Contains(v.Loop),
            Call or Selector => Nested.In(argument).Any(Uses),
            _ => false,
        };

        // The deleted node's base as a user writes it, where the user's input takes what the base gives.
        Argument? HandOn(Node user, Parameter? parameter)
        {
            if (@base is null || (parameter is not null && parameter.Kind != ValueKind.Any && baseGives != ValueKind.Any && !parameter.Accepts(baseGives)))
            {
                return null;
            }

            switch (@base)
            {
                case Input:
                    return graph.Find(user.Id)?.Function?.Id == place.Function?.Id ? @base : null;
                // What the deleted node's own block works on: the same thing, to a user in that block.
                case NodeReference owner when References.Holds(graph, owner.Node, id):
                    return References.Holds(graph, owner.Node, user.Id) ? @base : null;
                default:
                    return References.Resolve(graph, @base) is { } reached ? References.Express(removed, user.Id, reached.Target, reached.Left) : null;
            }
        }

        // What the input was, as its row wrote it. A plain reference to a node with no name was never written (the row
        // was joined to it by the rail), and its place in the list means another node once it has gone: so it reads as
        // what was deleted does.
        Missing Gone(Node user, Parameter? parameter, Argument was) =>
            new(was is NodeReference r && graph.Find(r.Node) is { Node.Name: null } ? name : NodeText.Argument(graph, registry, user.Id, was, parameter), name);
    }

    /// <summary>
    /// Whether an input taken away whole is kept as an explicit <see cref="Missing"/> input, rather than left out: where
    /// leaving it out would let a default stand in unseen, or the node do without it (an optional input), or (in a
    /// sketch) a dimension measure where it drove. Left out otherwise, where the node says what it needs ("Move needs
    /// Shape"). A selector isn't taken away at all: it keeps its steps, and its shape becomes the missing input.
    /// </summary>
    public static bool Keeps(Node user, Parameter? parameter) =>
        Core.Sketching.SketchNodes.InSketchOnly(user.Operation) || parameter is { Default: not null } or { Optional: true };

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
        $"{plan.Verb} {plan.Name}? {string.Join("; ", Telling.Will(graph, registry, plan.Told, instead: true))}.";

    /// <summary>Whether nothing uses a node, and that is worth saying: it has no users, isn't the last node of its
    /// block (whose result is its owner's, or the graph's), and isn't in a list (every node there is an item), a
    /// sketch (its nodes are its drawing) or a group's shape.</summary>
    public static bool Unused(Graph graph, Registry registry, NodeId id) => Unused(graph, registry, new Dependencies(graph), id);

    private static bool Unused(Graph graph, Registry registry, Dependencies uses, NodeId id)
    {
        if (graph.Find(id) is not { } place || place.Index == place.Nodes.Count - 1 || uses.UsedBy(id).Count > 0)
        {
            return false;
        }

        return place.Owners.Count == 0 || place.Owners[^1].Owner.Operation switch
        {
            Flow.List or Flow.Sketch => false,
            Flow.Group => Flow.ShapeOf(place.Owners[^1].Owner, registry.Find)?.Id != id,
            _ => true,
        };
    }

    /// <summary>
    /// The nodes an edit left with a result nothing uses (D2, rule 4, for every edit): each was used, or was the last
    /// of its block, before the edit, and now is neither. It is said at the edit, by name; it is not a standing
    /// warning, since a branch left on purpose is legitimate. Two ways a node comes to it:
    /// <list type="bullet">
    /// <item>It <b>lost what used it</b>: an input set to something else, a delete, a step put back. Always said.</item>
    /// <item>It was the last of its block, and a step now after it <b>passed it over</b>: that step carries on an
    /// earlier version of the same shape. A fillet of plate added after the hole was drilled gives the plate rounded,
    /// with no hole, and nothing else would say so.</item>
    /// </list>
    /// What isn't said: a node that was last, with nothing using it, when what now follows it begins something else (a
    /// Cylinder added after the plate, about to be cut from it; a sketch drawn before the fillet of another solid).
    /// That is how a model is built, a step at a time; nothing was taken from the node, and "nothing uses plate" at
    /// every new solid would teach a newcomer to ignore the message.
    /// </summary>
    public static IReadOnlyList<NodeId> LeftUnused(Graph before, Graph after, Registry registry)
    {
        var (was, now) = (new Dependencies(before), new Dependencies(after));
        var left = new List<NodeId>();
        foreach (var node in Tree.AllNodes(after))
        {
            if (before.Find(node.Id) is not { } old || !Unused(after, registry, now, node.Id) || Unused(before, registry, was, node.Id))
            {
                continue;
            }

            // What used it before, but for its block's owner taking it as the block's last node: that is being last,
            // not being used.
            var owner = old.Owners.Count > 0 && old.Index == old.Nodes.Count - 1 ? old.Owners[^1].Owner.Id : (NodeId?)null;
            if (was.UsedBy(node.Id).Any(user => user != owner) || PassedOver(after, registry, node.Id))
            {
                left.Add(node.Id);
            }
        }

        return left;
    }

    // Whether a step after a node in its block carries on an earlier version of the node's own shape.
    private static bool PassedOver(Graph graph, Registry registry, NodeId id) => PassedOverBy(graph, registry, id) is not null;

    /// <summary>
    /// The step after a node, in its block, that passes it over, with what that step works on: the first whose base is
    /// an earlier version of the node's own shape (what the node was made from), so that the node, and every step
    /// between, is left out of its result. Null if there is none.
    /// </summary>
    public static (NodeId Step, NodeId WorksOn)? PassedOverBy(Graph graph, Registry registry, NodeId id)
    {
        if (graph.Find(id) is not { } place)
        {
            return null;
        }

        var chain = Chains.ChainOf(graph, registry, new NodeReference(id)).Nodes;
        foreach (var next in place.Nodes.Skip(place.Index + 1))
        {
            if (Chains.BaseOf(graph, registry, next) is var (_, reference) && References.Resolve(graph, reference) is { Left.Count: 0, Target: var worksOn } &&
                worksOn != id && chain.Contains(worksOn))
            {
                return (next.Id, worksOn);
            }
        }

        return null;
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
