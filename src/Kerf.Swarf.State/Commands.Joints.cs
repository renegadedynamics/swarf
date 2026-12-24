using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Topology;

namespace Kerf.Swarf.State;

/// <summary>Making a Joint (C35) from a pick on each of two parts: a frame on each, the joint between them, and the part that moves
/// placed by joints from then on. One edit and one undo step.</summary>
public static partial class Commands
{
    /// <summary>What to pick, where the picks can't make a joint.</summary>
    public const string PickTwoParts = "With the assembly shown, Shift+click a face or an edge on the part that is to move, then one on the part it is held to.";

    /// <summary>What two picks on two parts of one assembly are, for a joint: whether each is of something round, and whether both look out of a
    /// flat face, so that at 0 they meet face to face. A pick may be on a part inside an assembly one of the parts places (C36): the joint holds the part
    /// that is of its own assembly.</summary>
    public sealed record JointPicks(NodeId Assembly, NodeId First, NodeId Second, ElementRef FirstPick, ElementRef SecondPick, bool Round);

    /// <summary>The picks as a joint's two, in the order picked; or why they can't be. Neither where they are nothing to do with parts.</summary>
    public static (JointPicks? Picks, string? Problem) ReadJoint(AppState s)
    {
        var picks = PickList.Ordered(s.Picked) ?? [.. s.Picked];
        if (picks.Count < 2 || picks.Any(p => PartPicks.PartAt(s, p.Item) is null) || picks.Select(p => p.Item).Distinct().Count() < 2)
        {
            return (null, null);
        }

        if (picks.Count > 2)
        {
            return (null, $"{picks.Count} things are picked: a joint is between two parts, by one face or one edge of each. " + PickTwoParts);
        }

        if (picks.Any(p => p.Kind == ElementKind.Vertex))
        {
            return (null, "A joint holds a corner by the end of an edge: pick the edge that ends there, and set its frame's Where to that end.");
        }

        var parts = picks.Select(p => PartPicks.WayOf(s, p.Item)[0]).ToList();
        if (picks.Any(p => PartPicks.Direct(s, p.Item) is null))
        {
            return (null, "The assembly of these parts is given by a loop or a function. Pick on the parts where the assembly itself is.");
        }

        var owners = parts.Select(p => s.Graph.Find(p) is { Owners: [.., var (owner, _)] } ? owner.Id : default).ToList();
        if (owners[0] != owners[1])
        {
            return (null, "These parts are of two assemblies, and a joint is between two parts of one.");
        }

        if (parts[0] == parts[1])
        {
            return (null, $"{PartPicks.Called(s, picks[0].Item)} and {PartPicks.Called(s, picks[1].Item)} are both in {Telling.Name(s.Graph, parts[0])}, an assembly that is one rigid thing here. Join them in that assembly itself{(AssemblyShapes.Inner(s.Graph, s.Graph[parts[0]]) is { } inner ? $": select {Telling.Name(s.Graph, inner.Id)}, and pick on them there" : "")}.");
        }

        return (new JointPicks(owners[0], parts[0], parts[1], picks[0], picks[1], Round(s, picks[0]) && Round(s, picks[1])), null);
    }

    // The part a pick is on, where it is in the assembly shown, however deep; one straight in it by itself too, as it may stand where its assembly failed.
    private static PlacedValue? PlacedAt(AppState s, ElementRef pick) => PartPicks.Leaf(s, pick.Item)?.Part.Placed ?? s.ResultOf(new NodeId(pick.Item)) as PlacedValue;

    private static ModelShape? Drawn(AppState s, ElementRef pick) => PlacedAt(s, pick) is { } placed ? Shown.ShapeOf(placed.Shape) : null;

    private static bool Round(AppState s, ElementRef pick) => Drawn(s, pick) is { } shape && (pick.Kind == ElementKind.Edge
        ? pick.Index < shape.Edges().Count && shape.Edges()[pick.Index].GeometryKind == GeometryKind.Circle
        : pick.Index < shape.Faces().Count && shape.Faces()[pick.Index].GeometryKind is GeometryKind.Cylinder or GeometryKind.Cone or GeometryKind.Sphere);

    /// <summary>Which of two parts a joint between them moves, and why it isn't the first picked, where it isn't; or why neither can. <c>With</c> is the fixed
    /// part that has to be placed by joints from then on too, as the part that moves is held to it.</summary>
    public static (bool First, string? Said, string? Problem, NodeId? With) Mover(AppState s, Registry registry, JointPicks picks)
    {
        var block = s.Graph[picks.Assembly].Block(Flow.BlocksOf(Flow.Assembly)[0])!.Nodes.ToList();
        var offs = HandingOn.Offs(s.Graph, registry);
        var ties = AssemblyShapes.Ties(s.Graph, block, offs).Where(t => t is { Off: null, Moves: >= 0, Against: >= 0 }).ToList();
        var (a, b) = (block.FindIndex(n => n.Id == picks.First), block.FindIndex(n => n.Id == picks.Second));
        string Name(int i) => AssemblyShapes.Called(block, i);
        bool Fixed(int i) => !AssemblyShapes.ByJoints(block[i]);
        bool Asked(int i) => block[i].Arguments.GetValueOrDefault("grounded") is { } said && said is not Literal { Value: BooleanValue { Boolean: false } };
        var ground = Enumerable.Range(0, block.Count).Any(i => block[i].Operation == Flow.Part && Asked(i)) ? -1 : block.FindIndex(n => n.Operation == Flow.Part && !AssemblyShapes.ByJoints(n));
        bool Still(int i) => i == ground || Asked(i);

        // The parts a part's joints reach, itself among them.
        HashSet<int> Together(int part)
        {
            var seen = new HashSet<int> { part };
            while (ties.FindIndex(t => seen.Contains(t.Moves) != seen.Contains(t.Against)) is >= 0 and var next)
            {
                seen.Add(ties[next].Moves);
                seen.Add(ties[next].Against);
            }

            return seen;
        }

        var (with, others) = (Together(a), Together(b));
        if (with.Contains(b))
        {
            return (true, null, "Nothing was added: " + (ties.FirstOrDefault(t => t.Moves == a && t.Against == b || t.Moves == b && t.Against == a) is { } already
                ? $"{Name(a)} and {Name(b)} are joined already, by {already.Name}. One joint is enough to hold a part, even where there are two hinges on one line; a second would close a loop. To join them another way, change {already.Name}'s Kind."
                : $"{Name(a)} and {Name(b)} are held together already, through {AssemblyValue.Listed([.. with.Except([a, b]).Order().Select(Name)])}, so another joint between them would close a loop. Delete one of the joints between them first."), null);
        }

        // One that nothing holds yet moves, whichever was picked first; then one fixed by itself, the first picked before the other; then one held to a
        // fixed part, which comes with it. Never the part that stays still, nor what is held to that.
        (int Part, HashSet<int> Of)[] both = [(a, with), (b, others)];
        int Root((int Part, HashSet<int> Of) one) => one.Of.Where(Fixed).DefaultIfEmpty(-1).First();
        var order = both.Where(p => Root(p) < 0).Concat(both.Where(p => Root(p) == p.Part && !Still(p.Part))).Concat(both.Where(p => Root(p) >= 0 && Root(p) != p.Part && !Still(Root(p)))).ToList();
        if (order.Count == 0)
        {
            return (true, null, $"Nothing was added: {Name(a)} and {Name(b)} are both said to stay still, or held to what is. Set Grounded to no on one of them first.", null);
        }

        var (moves, root) = (order[0].Part, Root(order[0]));
        var why = moves == a ? null
            : $"{Name(b)} moves, as {Name(a)} {(Still(a) ? "is the part that stays still" : Fixed(a) ? "is fixed" : Root(both[0]) is >= 0 and var held && Still(held) ? $"is held to {Name(held)}, which stays still" : "is held by joints already")}.";
        var carried = root < 0 || root == moves ? null : $"{Name(root)}, which {Name(moves)} is held to, comes with it, and is placed by joints from now on too.";
        return (moves == a, why is null ? carried : carried is null ? why : $"{why} {carried}", null, carried is null ? null : block[root].Id);
    }

    /// <summary>Adds a joint of a kind from a pick on each of two parts (<see cref="ReadJoint"/>).</summary>
    /// <param name="s">The state.</param>
    /// <param name="registry">The operations.</param>
    /// <param name="type">The kind (<see cref="Joints.Revolute"/> …).</param>
    /// <param name="asTheySit">Whether the parts stay where they are, the joint's values and offset saying how that is, rather than meet.</param>
    /// <param name="search">Finds the rules for the picks; null for the usual search.</param>
    public static AppState AddJoint(AppState s, Registry registry, string type, bool asTheySit = false, Choose.Search? search = null)
    {
        if (ReadJoint(s) is not (Picks: { } picks, _))
        {
            return s with { Refusal = "Nothing was added: " + (ReadJoint(s).Problem ?? PickTwoParts) };
        }

        var (first, said, problem, with) = Mover(s, registry, picks);
        if (problem is not null)
        {
            return s with { Refusal = problem };
        }

        var (joint, frame) = (OperationOf(s.Graph, registry, Flow.Joint)!, OperationOf(s.Graph, registry, Flow.JointFrame)!);
        var (moves, movesBy, against, againstBy) = first ? (picks.First, picks.FirstPick, picks.Second, picks.SecondPick) : (picks.Second, picks.SecondPick, picks.First, picks.FirstPick);
        var graph = s.Graph;
        var (mine, refused) = FrameFrom(s, ref graph, frame, movesBy, search);
        var (its, alsoRefused) = FrameFrom(s, ref graph, frame, againstBy, search);
        if (mine is null || its is null)
        {
            return s with { Refusal = refused ?? alsoRefused };
        }

        Frame3D At(ElementRef pick, Node node)
        {
            var shape = Drawn(s, pick)!;
            string Key(string input) => ((ChoiceValue)((Literal)node.Arguments[input]).Value).Choice;
            object one = pick.Kind == ElementKind.Edge ? new ShapeList<Edge>([shape.Edges()[pick.Index]]) : new ShapeList<Face>([shape.Faces()[pick.Index]]);
            return (PlacedAt(s, pick)!.Place * Placement.FromFrame(JointFrames.Of(one, shape, Key("points"), JointFrames.Middle, Key("zero"), null, JointFrames.Out, default, 0, ""))).Frame;
        }

        string? turned = null;
        var arguments = new List<(string, Argument)> { ("type", new Literal(new ChoiceValue(type))), ("move", new NodeReference(mine.Id)), ("against", new NodeReference(its.Id)) };
        try
        {
            var (here, there) = (At(movesBy, mine), At(againstBy, its));
            var facing = MeetFacing(mine, its, () => (here, there));
            if (asTheySit)
            {
                var built = Joints.AsBuilt(type, here, there);
                facing = built.Facing;
                Argument Turn(double degrees) => new Literal(new NumberValue(degrees, Dimension.Angle));
                Argument Length(double mm) => new Literal(new NumberValue(mm, Dimension.Length));
                foreach (var (input, _, turns) in BuiltIn.FiguresOf(type))
                {
                    var figure = input switch
                    {
                        "along" => built.Moved.Z, "across-x" => built.Moved.X, "across-y" => built.Moved.Y, "turn-x" => built.Turned.X, "turn-y" => built.Turned.Y, _ => built.Turned.Z,
                    };
                    arguments.Add((input, turns ? Turn(figure) : Length(figure)));
                }

                if (built.Offset != default)
                {
                    arguments.Add(("offset", Literals.Vector(built.Offset.X, built.Offset.Y, built.Offset.Z)));
                }

                if (built.Turn != 0)
                {
                    arguments.Add(("turn", Turn(built.Turn)));
                }
            }

            arguments.Add(("ways", new Literal(new ChoiceValue(facing ? BuiltIn.Facing : BuiltIn.SameWay))));

            // A part the maker had turned, that the picks turn another way: said, as it may look like a mistake of Swarf's.
            if (!asTheySit && s.ResultOf(moves) is PlacedValue { ByJoints: false } was && Tilt(was.Place.Frame, Placement.Identity.Frame) > 1)
            {
                var drawn = Placement.FromFrame(here).Inverted() * was.Place; // the part's own shape, in its frame
                var to = (Placement.FromFrame(there) * Joints.Between(Placement.Identity.Frame, Placement.Identity.Frame, facing, default, 0, default, default) * drawn).Frame;
                if (Tilt(was.Place.Frame, to) is > 1 and var by)
                {
                    turned = $"Joining turned it {s.Graph.Settings.Show(new NumberValue(Math.Round(by), Dimension.Angle))} from how its own Angle had it, so that the two picks meet. To keep it as it was, undo this and choose one that says \"where they are\"; or set the joint's Ways to {(facing ? "The same way" : "Facing each other")} if it is only the wrong way up.";
                }
            }
        }
        catch (Refused refusal)
        {
            return s with { Refusal = $"Nothing was added: {refusal.Carrying.Said} {refusal.Carrying.Try}".TrimEnd() };
        }

        var node = Node.Create(joint.Id, joint.Version, [.. arguments]);
        var part = s.Graph[moves];
        graph = AssemblyShapes.ByJoints(part) ? graph : graph.Replace(part.WithArgument("placed-by", new Literal(new ChoiceValue(BuiltIn.JointedPart))));
        if (with is { } comes)
        {
            graph = graph.Replace(graph[comes].WithArgument("placed-by", new Literal(new ChoiceValue(BuiltIn.JointedPart))));
        }

        graph = InsertFrame(InsertFrame(graph, moves, mine), against, its);
        var block = Flow.BlocksOf(Flow.Assembly)[0];
        graph = graph.InsertInto(picks.Assembly, block, graph[picks.Assembly].Block(block)!.Nodes.Count, node);
        // Named for what it is, as every message about where a part stands says which joint puts it there.
        var taken = graph.NameNeighbours(node.Id).Select(n => n.Name).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stem = type switch { Joints.Revolute => "hinge", Joints.Slider => "slide", Joints.Rigid => "fix", Joints.Ball => "ball", _ => "joint" };
        node = node.WithName(taken.Contains(stem) ? NextFree(stem, taken) : stem);
        graph = Names.OnDemand(graph.Replace(node), registry);
        var told = new Told
        {
            Node = node.Id,
            Said = $"{node.Name} now places {Telling.Name(graph, moves)}.{(AssemblyShapes.ByJoints(part) ? "" : " Its own Offset and Angle are kept, and not used.")}{(said is null ? "" : " " + said)}{(turned is null ? "" : " " + turned)}",
        };
        return ExpandNew(Edit(s with { Picked = new HashSet<ElementRef>() }, graph, node.Id, told), node);
    }

    /// <summary>Whether two frames meet facing each other, by what they were taken from: two that point out of a face do; two axes run the same way; and an axis
    /// with a face lies as the two are now, since neither says.</summary>
    /// <param name="one">One Joint frame node.</param>
    /// <param name="other">The other.</param>
    /// <param name="now">Where the two are now, asked only of an axis with a face; null where that isn't known.</param>
    public static bool MeetFacing(Node one, Node other, Func<(Frame3D One, Frame3D Other)?> now)
    {
        var outs = new[] { one, other }.Count(n => (n.Arguments.GetValueOrDefault("points") ?? new Literal(new ChoiceValue(JointFrames.Out))) is Literal { Value: ChoiceValue { Choice: JointFrames.Out } });
        return outs == 2 || outs == 1 && now() is var (a, b) && Dot(a.ZDirection, b.ZDirection) < 0;
    }

    /// <summary>A joint with its Ways as making it from two picks would have it (<see cref="MeetFacing"/>), for one whose maker didn't say (an assistant). The same state where its frames aren't there yet.</summary>
    public static AppState WaysAsPicked(AppState s, NodeId joint)
    {
        Node? Frame(string input) => s.Graph[joint].Arguments.GetValueOrDefault(input) is NodeReference { Node: var of } && s.Graph.Find(of)?.Node is { Operation: Flow.JointFrame } frame ? frame : null;
        Frame3D? Now(Node frame) => s.ResultOf(frame.Id) is JointFrameValue value ? value.Shown : null;
        return Frame("move") is { } mine && Frame("against") is { } its
            ? s with { Graph = s.Graph.Replace(s.Graph[joint].WithArgument("ways", new Literal(new ChoiceValue(MeetFacing(mine, its, () => Now(mine) is { } a && Now(its) is { } b ? (a, b) : null) ? BuiltIn.Facing : BuiltIn.SameWay)))) }
            : s;
    }

    // How far one frame is turned from another, in degrees.
    private static double Tilt(Frame3D a, Frame3D b) =>
        Math.Acos(Math.Clamp((Dot(a.XDirection, b.XDirection) + Dot(a.YDirection, b.YDirection) + Dot(a.ZDirection, b.ZDirection) - 1) / 2, -1, 1)) * 180 / Math.PI;

    private static double Dot(Direction3D a, Direction3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    // Copies of parts that joints place, with no joint of their own: placed by their own Offset and Angle, and said, rather than failing the assembly.
    private static (Graph Graph, string? Said) Unheld(Graph graph, Registry registry, IReadOnlyList<Node> copies)
    {
        var loose = copies.Where(c => c.Operation == Flow.Part && AssemblyShapes.ByJoints(c) && graph.Find(c.Id) is { } place &&
                                      place.Nodes.ToList() is var block && AssemblyShapes.Ties(graph, block, HandingOn.Offs(graph, registry)) is var ties &&
                                      ties.All(t => t.Moves != place.Index && t.Against != place.Index)).ToList();
        if (loose.Count == 0)
        {
            return (graph, null);
        }

        graph = graph.ReplaceAll([.. loose.Select(c => graph[c.Id].WithArgument("placed-by", new Literal(new ChoiceValue("offset"))))]);
        return (graph, $"No joint holds {(loose.Count == 1 ? "it" : AssemblyValue.Listed([.. loose.Select(c => Telling.Name(graph, c.Id))]))} yet, so {(loose.Count == 1 ? "it is" : "they are")} placed by {(loose.Count == 1 ? "its" : "their")} own Offset and Angle.");
    }

    // A joint from the palette or an assistant: from the picks where there are two on two parts; else an empty one in the assembly, which asks for its frames.
    private static AppState AddJointNode(AppState s, Registry registry, Operation op, bool settle, string? stem)
    {
        var (picks, problem) = ReadJoint(s);
        if (picks is not null)
        {
            return AddJoint(s, registry, picks.Round ? Joints.Revolute : Joints.Rigid);
        }

        return problem is not null ? s with { Refusal = "Nothing was added: " + problem }
            : AssemblyHere(s) is not { } assembly ? s with { Refusal = "Nothing was added: a joint is between two parts of an assembly. " + PickTwoParts }
            : AddInto(s, registry, op.Id, assembly.Node.Id, Flow.BlocksOf(Flow.Assembly)[0], settle, stem);
    }
}
