using Kerf.Swarf.Core.Operations;

namespace Kerf.Swarf.Core.Graphs;

/// <summary>What the parts of an assembly place, as the graph says it: the names a row, a file and a refusal use, and the node a feature picked on
/// a part goes on.</summary>
public static class AssemblyShapes
{
    /// <summary>
    /// What a Part's shape is called, and the node that gives it: a node by its name; one in a group by its path ("design.lid"),
    /// and by its own node where the path reaches one whole; a function's input by the input's name. No name for a shape made in
    /// place by a call, and no node for one no single node gives (an item of a list a loop made).
    /// </summary>
    public static (string? Name, NodeId? Node) Of(Graph graph, Node part)
    {
        switch (part.Arguments.GetValueOrDefault("shape"))
        {
            case NodeReference r:
                return graph.Find(r.Node) is { } made ? (made.Node.Name, r.Node) : (null, null);
            case PathReference p when HandingOn.Resolve(graph, p) is { } reached:
            {
                var root = p.Root is NodeReference from ? graph.Find(from.Node)?.Node.Name : null;
                return (root is null ? null : root + string.Concat(p.Steps.Select(s => s.ToString())), reached.Left.Count == 0 && graph.Find(reached.Target) is not null ? reached.Target : null);
            }

            case Input input:
                return (input.Name, null);
            default:
                return (null, null);
        }
    }

    /// <summary>
    /// The latest step that changed the shape a part places, where no part of its assembly places any that did: the part then shows the
    /// shape as it was before it, which is rarely meant (a lid placed, and the lid with its holes not). A step changes a shape where its
    /// result carries it on (<see cref="HandingOn.BaseOf"/>): a Fillet of it, a Cut from it, a Hole in it. Not one that takes it as a tool,
    /// or reads it to make something else; an If, a Switch or a loop that works on it may change it, and counts; nor a Mirror or a Pattern (<see cref="Operation.Copies"/>) or a call of a function, whose results
    /// are other shapes; nor a step that is off. A Move or a Rotate alone counts only above the assembly, where it may have been meant to put the
    /// part in its place; below it, it is another use of the shape (laid flat to print). Both placed is a choice, so nothing is said.
    /// </summary>
    public static Node? Later(Graph graph, Registry registry, NodeId part)
    {
        if (graph.Find(part) is not { Owners: [.., var (assembly, _)] } place || Of(graph, place.Node).Node is not { } shape)
        {
            return null;
        }

        var steps = Steps.GetValue(graph, g => new Changes(ChangesOf(g, registry))).Of;
        var found = new Dictionary<NodeId, (Node Node, int At, bool Moved)>();
        void Follow(NodeId from, bool moved)
        {
            foreach (var step in steps.GetValueOrDefault(from) ?? [])
            {
                // The If or loop the part is itself in: what it gives is made of the part, not a later one of its shape.
                if (place.Owners.Any(o => o.Owner.Id == step.Node.Id))
                {
                    continue;
                }

                if (!found.TryGetValue(step.Node.Id, out var known) || known.Moved && !(moved && step.Moved))
                {
                    found[step.Node.Id] = step with { Moved = moved && step.Moved };
                    Follow(step.Node.Id, moved && step.Moved);
                }
            }
        }

        Follow(shape, moved: true);
        if (found.Count == 0)
        {
            return null;
        }

        var placed = (assembly.Block(Flow.BlocksOf(Flow.Assembly)[0])?.Nodes ?? []).Where(n => n.Operation == Flow.Part).Select(n => Of(graph, n).Node).OfType<NodeId>().ToHashSet();
        // A group placed is its shape's node placed.
        placed.UnionWith(placed.Select(id => graph.Find(id)?.Node).OfType<Node>().Select(n => Flow.ShapeOf(n, registry.Find)?.Id).OfType<NodeId>().ToList());
        var at = graph.EveryNode().TakeWhile(n => n.Id != assembly.Id).Count();
        return found.Keys.Any(placed.Contains) ? null
            : found.Values.Where(f => f.At < at || !f.Moved).OrderBy(f => f.At).Select(f => f.Node).LastOrDefault();
    }

    // The steps that change each node's shape, each with its place in the graph and whether all it does is move it. Worked out once a graph.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Graph, Changes> Steps = new();

    private sealed record Changes(IReadOnlyDictionary<NodeId, List<(Node Node, int At, bool Moved)>> Of);

    private static Dictionary<NodeId, List<(Node Node, int At, bool Moved)>> ChangesOf(Graph graph, Registry registry)
    {
        var changes = new Dictionary<NodeId, List<(Node, int, bool)>>();
        var off = HandingOn.Offs(graph, registry);
        var at = -1;
        foreach (var node in graph.EveryNode())
        {
            at++;
            // An If, a Switch or a loop works on its From, so what it gives is that shape as its blocks changed it.
            if (off.ContainsKey(node.Id) || registry.Find(node.Operation) is not { Copies: false } operation || Flow.HasBlocks(operation) && !Flow.TakesFrom(operation.Id) ||
                HandingOn.BaseOf(graph, registry, node) is not (_, var @base) || HandingOn.Resolve(graph, @base) is not { Left.Count: 0 } reached)
            {
                continue;
            }

            // Inside such a block its own reference means what the block works on: a step there makes the node's result, never changes it.
            if (graph.Find(reached.Target)?.Node is { } around && Flow.TakesFrom(around.Operation) && graph.Find(node.Id)!.Owners.Any(o => o.Owner.Id == reached.Target))
            {
                continue;
            }

            // Of a group, its shape: what changes the group's shape changes the node that made it.
            foreach (var of in new[] { reached.Target, graph.Find(reached.Target)?.Node is { } n ? Flow.ShapeOf(n, registry.Find)?.Id : null }.OfType<NodeId>().Distinct())
            {
                (changes.TryGetValue(of, out var list) ? list : changes[of] = []).Add((node, at, operation.Id is "op.move" or "op.rotate"));
            }
        }

        return changes;
    }

    /// <summary>
    /// Which part of an assembly stays still, as its nodes say it: the one part whose Grounded is yes; or else the first that is fixed. Where that
    /// one is off nothing is, and <c>Why</c> says so, as the evaluator does; no name and no reason where only running it can
    /// tell (two say so, which is its error, or one's is worked out), or there are no parts.
    /// </summary>
    public static (string? Name, string? Why) Grounded(Node assembly, Func<NodeId, bool> off)
    {
        var block = assembly.Block(Flow.BlocksOf(Flow.Assembly)[0])?.Nodes ?? [];
        var parts = Enumerable.Range(0, block.Count).Where(i => block[i].Operation == Flow.Part && !ByJoints(block[i])).ToList();
        if (parts.Any(i => block[i].Arguments.GetValueOrDefault("grounded") is not (null or Literal) || block[i].Arguments.GetValueOrDefault("placed-by") is not (null or Literal)))
        {
            return (null, null);
        }

        bool Asks(int i) => block[i].Arguments.GetValueOrDefault("grounded") is Literal { Value: Values.BooleanValue { Boolean: true } };
        var asked = parts.Where(Asks).ToList();
        var on = asked.Where(i => !off(block[i].Id)).ToList();
        if (parts.Count == 0 || on.Count > 1)
        {
            return (null, null);
        }

        var at = on.Count == 1 ? on[0] : asked.Count > 0 ? asked[0] : parts[0];
        return !off(block[at].Id) ? (Called(block, at), null) : (null, Off(block, at));
    }

    /// <summary>Whether a part says, as it is written, that joints place it.</summary>
    public static bool ByJoints(Node part) => part.Arguments.GetValueOrDefault("placed-by") is Literal { Value: Values.ChoiceValue { Choice: BuiltIn.JointedPart } };

    /// <summary>One joint of an assembly's block: where it is there, what it is called, the parts it is between, by where they are there (-1 where it says none), and why it is off, where it is.</summary>
    public sealed record Tie(int At, string Name, int Moves, int Against, string? Off);

    /// <summary>The joints of an assembly's block, in order.</summary>
    public static IReadOnlyList<Tie> Ties(Graph graph, IReadOnlyList<Node> block, IReadOnlyDictionary<NodeId, Off> offs)
    {
        int PartOf(Node joint, string input) => JointPart(graph, block, joint, input) is { } part ? block.ToList().FindIndex(n => n.Id == part) : -1;
        return
        [
            .. Enumerable.Range(0, block.Count).Where(i => block[i].Operation == Flow.Joint).Select(i => new Tie(i, Called(block, i), PartOf(block[i], "move"), PartOf(block[i], "against"),
                !offs.TryGetValue(block[i].Id, out var off) ? null
                : off.Root == block[i].Id ? $"{Called(block, i)} is suppressed"
                : $"{Called(block, i)} is off with {(block.ToList().FindIndex(n => n.Id == off.Root) is >= 0 and var at ? Called(block, at) : graph.Find(off.Root)?.Node.Name ?? "a step above")}, which is suppressed")),
        ];
    }

    /// <summary>The parts of an assembly that joints place and no joint reaches from a fixed one, as the graph says it, so it isn't made. A part or a joint that
    /// is off counts as there: it is switched off, not lost.</summary>
    public static IReadOnlyList<NodeId> Unheld(Graph graph, NodeId assembly)
    {
        if (graph.Find(assembly)?.Node is not { Operation: Flow.Assembly } node)
        {
            return [];
        }

        var block = BlockOf(node);
        var ties = Ties(graph, block, new Dictionary<NodeId, Off>());
        var parts = Enumerable.Range(0, block.Count).Where(i => block[i].Operation == Flow.Part).ToList();
        var held = parts.Where(i => !ByJoints(block[i])).ToHashSet();
        for (var more = true; more;)
        {
            more = false;
            foreach (var tie in ties.Where(t => t.Moves >= 0 && t.Against >= 0 && held.Contains(t.Moves) != held.Contains(t.Against)))
            {
                more |= held.Add(tie.Moves) | held.Add(tie.Against);
            }
        }

        return [.. parts.Where(i => !held.Contains(i)).Select(i => block[i].Id)];
    }

    // The part one of a joint's frames is on, where that is a frame of a part of the joint's own assembly.
    private static NodeId? JointPart(Graph graph, IReadOnlyList<Node> block, Node joint, string input) =>
        joint.Arguments.GetValueOrDefault(input) is NodeReference { Node: var frame } && block.FirstOrDefault(n => n.Id == frame) is { Operation: Flow.JointFrame } at ? FramePart(graph, at)?.Node : null;

    /// <summary>Why a Joint can't be, which only the graph can tell: its frames aren't two beside it in its assembly, or are both on one part.
    /// Null where it can, where one isn't given at all (which the joint says as any node does), and for any other operation.</summary>
    public static Values.ErrorValue? JointProblem(Graph graph, Operation operation, Node node)
    {
        if (operation.Id != Flow.Joint)
        {
            return null;
        }

        var block = graph.Find(node.Id) is { Owners: [.., var (assembly, _)] } && assembly.Operation == Flow.Assembly ? assembly.Block(Flow.BlocksOf(Flow.Assembly)[0])?.Nodes : null;
        foreach (var input in new[] { "move", "against" })
        {
            if (node.Arguments.ContainsKey(input) && (block is null || JointPart(graph, block, node, input) is null))
            {
                // One of its parts, or anything else that has no place in an input, is refused as any input refuses it.
                if (node.Arguments[input] is NodeReference { Node: var given } && graph.Find(given)?.Node.Operation == Flow.Part)
                {
                    return new(Parameter.PlacedNotTaken, operation.Parameter(input)!.NoPlaced("a part of an assembly")) { Try = "Pick a face or an edge on the part, add a joint frame there, and give that.", Input = input };
                }

                return new(BuiltIn.JointOfNoFrame, $"Its {operation.Parameter(input)!.DisplayName} isn't a joint frame beside it, on a part of this assembly, so there is no part for it to hold.")
                {
                    Try = "Choose a joint frame of this assembly, or pick a face or an edge on a part and add one there.", Input = input,
                };
            }
        }

        return block is not null && JointPart(graph, block, node, "move") is { } one && one == JointPart(graph, block, node, "against")
            ? new(BuiltIn.JointOfOnePart, $"Its two frames are both on {Called(block, block.ToList().FindIndex(n => n.Id == one))}, and a joint holds one part to another.")
            {
                Try = "Choose a frame on another part for one of them.", Input = "against",
            }
            : null;
    }

    /// <summary>What a Joint frame is taken from.</summary>
    /// <param name="Node">The part beside it in its assembly: what a joint moves.</param>
    /// <param name="Name">What it is called, by its whole way: "left hinge.pin".</param>
    /// <param name="Inside">The way on from the part, by names, where that is an assembly and the frame is on a part in it (C36); else none.</param>
    public sealed record FrameOn(NodeId Node, string Name, IReadOnlyList<string> Inside)
    {
        /// <summary>Whether two are on one shape: the same part, by the same way.</summary>
        public bool Same(FrameOn other) => Node == other.Node && Inside.SequenceEqual(other.Inside);
    }

    /// <summary>The part a Joint frame is taken from, beside it in its assembly, and what it is called; null where it is taken from none.</summary>
    public static FrameOn? FramePart(Graph graph, Node frame, string input = "pick")
    {
        if (frame.Arguments.GetValueOrDefault(input) is not Selector { Of: var of } || graph.Find(frame.Id) is not { Owners: [.., var (assembly, _)] } || assembly.Operation != Flow.Assembly ||
            PartOf(of) is not var (part, inside))
        {
            return null;
        }

        var block = assembly.Block(Flow.BlocksOf(Flow.Assembly)[0])?.Nodes ?? [];
        var at = Enumerable.Range(0, block.Count).Where(i => block[i].Id == part && block[i].Operation == Flow.Part).Take(1).ToList();
        return at.Count == 0 ? null : new(part, string.Join(".", [Called(block, at[0]), .. inside]), inside);
    }

    /// <summary>The node a reference to a part starts at, and the names it goes on by into the assembly that places; null for any other argument.</summary>
    public static (NodeId Node, IReadOnlyList<string> Inside)? PartOf(Argument argument) => argument switch
    {
        NodeReference r => (r.Node, []),
        PathReference { Root: NodeReference r } p when p.Steps.All(s => s is NameStep) => (r.Node, [.. p.Steps.Select(s => ((NameStep)s).Name)]),
        _ => null,
    };

    /// <summary>
    /// The node of an assembly's block that a name in a way into it means ("flap" of <c>left hinge.flap</c>), or why there is none: the one rule by
    /// which every reader of such a way goes a step on (C36), the evaluator, a rename, a delete, a suppress and the exported C# alike. By the name
    /// the node has and no other: what a part with none is called ("part 2") says only where it comes, and would be another's when one before it
    /// went. One of that name, or it is an error; never the first of several, nor the nearest.
    /// </summary>
    public static (Node? Node, Values.ErrorValue? Refused) Step(Node? assembly, string name)
    {
        var block = assembly is { Operation: Flow.Assembly } ? BlockOf(assembly) : [];
        var called = block.Where(n => n.Name == name).ToList();
        if (called.Count == 1)
        {
            return (called[0], null);
        }

        if (called.Count > 1)
        {
            return (null, new(NotThere, $"{called.Count} things in {Said(assembly!)} are named \"{name}\", so the name doesn't say which.") { Try = "Give each a name of its own, and choose the input again." });
        }

        // Named by what a list shows of it.
        if (Enumerable.Range(0, block.Count).Any(i => block[i].Name is null && string.Equals(Called(block, i), name, StringComparison.OrdinalIgnoreCase)))
        {
            return (null, new(NotThere, $"{name} of {Said(assembly!)} has no name: \"{name}\" says only where it comes there, which changes as others come and go.")
            {
                Try = "Give it a name, and use that.",
            });
        }

        return (null, new(NotThere, $"There is nothing named \"{name}\" in the assembly.") { Try = "Choose the input again, by the name it has now." });
    }

    /// <summary>What a name in a way into an assembly means of that assembly as it was made: its part as placed, or what else of it has the name; or why there
    /// is nothing. By the node <see cref="Step(Node, string)"/> says.</summary>
    public static Values.Value Step(Graph graph, Values.AssemblyValue assembly, string name) => On(graph, assembly, name).Value;

    private static (NodeId? Node, Values.Value Value) On(Graph graph, Values.AssemblyValue assembly, string name)
    {
        var (node, refused) = Step(assembly.Node is { } id ? graph.Find(id)?.Node : null, name);
        return node is null ? (null, refused!)
            : (node.Id, node.Operation != Flow.Part && assembly.Named.TryGetValue(name, out var other) ? other
                : assembly.Parts.FirstOrDefault(p => p.Node == node.Id)?.Placed ??
                  (Values.Value)new Values.ErrorValue(NotThere, $"The assembly's part \"{name}\" is suppressed, or its shape is.") { Try = "Switch it back on, or choose the input again." });
    }

    /// <summary>Where a way of names on from a part ends, in what the part places: where each step has it, one in the other. Or why it leads nowhere, which is
    /// never where the part itself is.</summary>
    public static (Kerf.Topology.Placement Within, Values.ErrorValue? Refused) Within(Graph graph, Values.PlacedValue part, string called, IReadOnlyList<string> way)
    {
        var (at, within) = (part, Kerf.Topology.Placement.Identity);
        foreach (var name in way)
        {
            if (at.Inner is not { } inner)
            {
                return (within, NoLonger(called, name));
            }

            switch (Step(graph, inner, name))
            {
                case Values.PlacedValue next:
                    (at, within, called) = (next, within * next.Place, $"{called}.{name}");
                    break;
                case Values.ErrorValue refused:
                    return (within, refused);
                default:
                    return (within, new(NotThere, $"{called}'s \"{name}\" isn't a part.") { Try = "Choose the input again." });
            }
        }

        return (within, null);
    }

    /// <summary>What is said of a way into a part that is one shape: it was written while the part placed an assembly.</summary>
    /// <param name="called">What the part is called.</param>
    /// <param name="name">The name that was in it.</param>
    public static Values.ErrorValue NoLonger(string called, string name) =>
        new(NotThere, $"{called}'s shape is no longer an assembly, so it has no part \"{name}\".") { Try = $"Give {called} an assembly with a part \"{name}\" again, or pick a face or an edge on {called} itself." };

    /// <summary>What a way into an assembly that leads nowhere is, as a way into a group is.</summary>
    private const string NotThere = "swarf.no-property";

    private static string Said(Node assembly) => assembly.Name ?? "the assembly";

    private static IReadOnlyList<Node> BlockOf(Node assembly) => assembly.Block(Flow.BlocksOf(Flow.Assembly)[0])?.Nodes ?? (IReadOnlyList<Node>)[];

    /// <summary>
    /// Why the names in an assembly can't be used, or null where they can: each is one step of a way to one part, so none has a dot, a <c>/</c> or a
    /// bracket, and no two are alike but for capitals. The app lets no name be so; a file changed by hand, and a graph made in code, are held to it
    /// by the file check, the evaluator and the C# export.
    /// </summary>
    public static string? NameProblem(Node assembly)
    {
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in BlockOf(assembly))
        {
            if (node.Name is not { } name)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                return "one of them has a name with nothing in it: leave the name out, or give it one";
            }

            if (name.AsSpan().IndexOfAny("./[]") is >= 0 and var at)
            {
                return $"\"{name}\" has {(name[at] is '.' ? "a dot" : name[at] is '/' ? "a /" : "a bracket")} in it, which reaches into a part (left hinge.flap): give it a name without";
            }

            if (!seen.TryAdd(name.Trim(), name))
            {
                return seen[name.Trim()] == name ? $"two of them are called \"{name}\": give one another name"
                    : $"\"{seen[name.Trim()]}\" and \"{name}\" are one name but for capitals or spaces: give one another name";
            }
        }

        return null;
    }

    /// <summary>The Part nodes a path goes on through from a part beside it, into the assembly that places and those in it (C36): "left hinge.pin"
    /// goes through pin. As far as the graph can tell; none for any other path.</summary>
    public static IReadOnlyList<Node> Through(Graph graph, PathReference path)
    {
        var found = new List<Node>();
        var at = path.Root is NodeReference { Node: var root } ? graph.Find(root)?.Node : null;
        foreach (var step in path.Steps)
        {
            if (step is not NameStep { Name: var name } || at is null || Step(Inner(graph, at), name).Node is not { } next)
            {
                break;
            }

            found.Add(next);
            at = next;
        }

        return found;
    }

    /// <summary>The Assembly node a Part places, itself or as a group's shape; null for a part that is one shape, and where only running it can tell
    /// (one a function gives, or a loop).</summary>
    public static Node? Inner(Graph graph, Node part)
    {
        if (part.Operation != Flow.Part || part.Arguments.GetValueOrDefault("shape") is not { } shape || HandingOn.Resolve(graph, shape) is not { Left.Count: 0 } reached ||
            graph.Find(reached.Target)?.Node is not { } made)
        {
            return null;
        }

        return (made.Operation == Flow.Group ? Flow.ShapeOf(made, Registry.Default.Find) : made) is { Operation: Flow.Assembly } assembly ? assembly : null;
    }

    /// <summary>
    /// Why a Joint frame can't be taken from what it is given, which only the graph can tell: a face or an edge of something that is no
    /// part beside it, so there is nothing for a joint to hold; or its zero from another part than its own. Null where it can, and for
    /// any other operation. The evaluator's and the exporter's one rule.
    /// </summary>
    public static Values.ErrorValue? FrameProblem(Graph graph, Operation operation, Node node)
    {
        if (operation.Id != Flow.JointFrame)
        {
            return null;
        }

        if (FramePart(graph, node) is not { } part)
        {
            return new(BuiltIn.FrameOfNoPart, "Its face or edge isn't picked on a part of this assembly, so there is no part for a joint to hold.")
            {
                Try = "Pick a face or an edge on one of the assembly's parts.", Input = "pick",
            };
        }

        return !operation.Uses(operation.Parameter("zero-pick")!, node.Arguments) ? null
            : FramePart(graph, node, "zero-pick") is not { } zero ? new(BuiltIn.FrameOfNoPart, $"What its zero is from isn't picked on {part.Name}, the part it is on.")
            {
                Try = $"Pick a straight edge or a flat face on {part.Name}.", Input = "zero-pick",
            }
            : zero.Same(part) ? null : new(BuiltIn.FrameOfTwoParts, $"Its zero is from {zero.Name}, and it is on {part.Name}: the two would turn against each other.")
            {
                Try = $"Pick a straight edge or a flat face on {part.Name}.", Input = "zero-pick",
            };
    }

    /// <summary>By which rule a Joint frame's zero is picked, as its memory holds it after "pick": told from another rule, so that
    /// choosing another edge isn't taken for the edge having turned.</summary>
    public static string FrameZero(Node node) => node.Arguments.GetValueOrDefault("zero-pick") is Selector { Steps: { } steps } zero ? $" {(zero.Selects == Selection.Selects.Edges ? "edges" : "faces")}{steps}" : "";

    /// <summary>Why a part of an assembly is off, as a reason: "base is suppressed".</summary>
    public static string Off(IReadOnlyList<Node> block, int at) => block[at].Suppressed ? $"{Called(block, at)} is suppressed" : $"{Called(block, at)}'s shape is suppressed";

    /// <summary>
    /// What a part, a joint or a frame of an assembly is called: its name; or, where it has none, its place among the assembly's own of its kind ("part 2").
    /// That is for showing, and is no way to it (<see cref="Step(Node, string)"/>). Where another is named just that, this one is "unnamed part 2", so no two read alike.
    /// </summary>
    public static string Called(IReadOnlyList<Node> block, int at)
    {
        if (block[at].Name is { } own)
        {
            return own;
        }

        var called = $"{block[at].Operation switch { Flow.Joint => "joint", Flow.JointFrame => "frame", _ => "part" }} {block.Take(at + 1).Count(n => n.Operation == block[at].Operation)}";
        while (block.Any(n => string.Equals(n.Name?.Trim(), called, StringComparison.OrdinalIgnoreCase)))
        {
            called = $"unnamed {called}";
        }

        return called;
    }
}
