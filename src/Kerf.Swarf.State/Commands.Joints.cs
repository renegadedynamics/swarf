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
    /// flat face, so that at 0 they meet face to face.</summary>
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

        var parts = picks.Select(p => PartPicks.PartAt(s, p.Item)!.Value).ToList();
        if (Enumerable.Range(0, 2).Any(i => picks[i].Item != parts[i].Value))
        {
            return (null, "The assembly of these parts is given by a loop or a function. Pick on the parts where the assembly itself is.");
        }

        var owners = parts.Select(p => s.Graph.Find(p) is { Owners: [.., var (owner, _)] } ? owner.Id : default).ToList();
        if (owners[0] != owners[1])
        {
            return (null, "These parts are of two assemblies, and a joint is between two parts of one.");
        }

        return (new JointPicks(owners[0], parts[0], parts[1], picks[0], picks[1], Round(s, parts[0], picks[0]) && Round(s, parts[1], picks[1])), null);
    }

    private static ModelShape? Drawn(AppState s, NodeId part) => s.ResultOf(part) is PlacedValue placed ? Shown.ShapeOf(placed.Shape) : null;

    private static bool Round(AppState s, NodeId part, ElementRef pick) => Drawn(s, part) is { } shape && (pick.Kind == ElementKind.Edge
        ? pick.Index < shape.Edges().Count && shape.Edges()[pick.Index].GeometryKind == GeometryKind.Circle
        : pick.Index < shape.Faces().Count && shape.Faces()[pick.Index].GeometryKind is GeometryKind.Cylinder or GeometryKind.Cone or GeometryKind.Sphere);

    /// <summary>Which of two parts a joint between them moves, and why it isn't the first picked, where it isn't; or why neither can.</summary>
    public static (bool First, string? Said, string? Problem) Mover(AppState s, Registry registry, JointPicks picks)
    {
        var block = s.Graph[picks.Assembly].Block(Flow.BlocksOf(Flow.Assembly)[0])!.Nodes.ToList();
        var offs = HandingOn.Offs(s.Graph, registry);
        var ties = AssemblyShapes.Ties(s.Graph, block, offs).Where(t => t is { Off: null, Moves: >= 0, Against: >= 0 }).Select(t => (t.Moves, t.Against)).ToList();
        var (a, b) = (block.FindIndex(n => n.Id == picks.First), block.FindIndex(n => n.Id == picks.Second));
        string Name(int i) => AssemblyShapes.Called(block, i);
        bool Asked(int i) => block[i].Arguments.GetValueOrDefault("grounded") is { } said && said is not Literal { Value: BooleanValue { Boolean: false } };
        var ground = Enumerable.Range(0, block.Count).Any(i => block[i].Operation == Flow.Part && Asked(i)) ? -1 : block.FindIndex(n => n.Operation == Flow.Part && !AssemblyShapes.ByJoints(n));

        // Whether the joints make a tree with this part's place given over to them: each part reached one way from the fixed ones, this one among them.
        bool Holds(int moves)
        {
            var root = Enumerable.Range(0, block.Count + 1).ToArray();
            int Root(int i) => root[i] == i ? i : root[i] = Root(root[i]);
            foreach (var i in Enumerable.Range(0, block.Count).Where(i => block[i].Operation == Flow.Part && i != moves && !AssemblyShapes.ByJoints(block[i])))
            {
                root[i] = block.Count;
            }

            foreach (var (one, other) in ties.Append((a, b)))
            {
                if (Root(one) == Root(other))
                {
                    return false;
                }

                root[Root(one)] = Root(other);
            }

            return true;
        }

        bool Reached(int part)
        {
            var seen = new HashSet<int>(Enumerable.Range(0, block.Count).Where(i => block[i].Operation == Flow.Part && !AssemblyShapes.ByJoints(block[i])));
            while (ties.FindIndex(t => seen.Contains(t.Moves) != seen.Contains(t.Against)) is >= 0 and var next)
            {
                seen.Add(ties[next].Moves);
                seen.Add(ties[next].Against);
            }

            return seen.Contains(part);
        }

        // One that nothing holds yet moves, whichever was picked first; else the first picked, unless it is what stays still.
        bool Loose(int i) => AssemblyShapes.ByJoints(block[i]) && !Reached(i);
        bool Free(int i) => !AssemblyShapes.ByJoints(block[i]) && !Asked(i);
        foreach (var i in new[] { a, b }.Where(Loose).Concat(new[] { a, b }.Where(i => Free(i) && i != ground)).Concat(new[] { a, b }.Where(Free)))
        {
            if (Holds(i))
            {
                return (i == a, i == a ? null : $"{Name(b)} moves, as {Name(a)} {(Asked(a) || a == ground ? "is the part that stays still" : AssemblyShapes.ByJoints(block[a]) ? "is held by joints already" : "can't")}.", null);
            }
        }

        return (true, null, $"Nothing was added: {Name(a)} and {Name(b)} are both held already, by joints or as the part that stays still, so another joint between them would close a loop. " +
                            "Delete one of the joints between them first.");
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

        var (first, said, problem) = Mover(s, registry, picks);
        if (problem is not null)
        {
            return s with { Refusal = problem };
        }

        var (joint, frame) = (OperationOf(s.Graph, registry, Flow.Joint)!, OperationOf(s.Graph, registry, Flow.JointFrame)!);
        var (moves, movesBy, against, againstBy) = first ? (picks.First, picks.FirstPick, picks.Second, picks.SecondPick) : (picks.Second, picks.SecondPick, picks.First, picks.FirstPick);
        var (mine, refused) = FrameFrom(s, frame, moves, movesBy, search);
        var (its, alsoRefused) = FrameFrom(s, frame, against, againstBy, search);
        if (mine is null || its is null)
        {
            return s with { Refusal = refused ?? alsoRefused };
        }

        Frame3D At(NodeId part, ElementRef pick, Node node)
        {
            var shape = Drawn(s, part)!;
            string Key(string input) => ((ChoiceValue)((Literal)node.Arguments[input]).Value).Choice;
            object one = pick.Kind == ElementKind.Edge ? new ShapeList<Edge>([shape.Edges()[pick.Index]]) : new ShapeList<Face>([shape.Faces()[pick.Index]]);
            return (((PlacedValue)s.ResultOf(part)!).Place * Placement.FromFrame(JointFrames.Of(one, shape, Key("points"), JointFrames.Middle, Key("zero"), null, JointFrames.Out, default, 0, ""))).Frame;
        }

        var arguments = new List<(string, Argument)> { ("type", new Literal(new ChoiceValue(type))), ("move", new NodeReference(mine.Id)), ("against", new NodeReference(its.Id)) };
        try
        {
            var (here, there) = (At(moves, movesBy, mine), At(against, againstBy, its));
            var outs = new[] { mine, its }.Count(n => n.Arguments["points"] is Literal { Value: ChoiceValue { Choice: JointFrames.Out } });
            // Two faces meet, facing; two axes run the same way; and an axis with a face as they are now, since neither says.
            var facing = outs == 2 || (outs == 1 && Dot(here.ZDirection, there.ZDirection) < 0);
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
        }
        catch (Refused refusal)
        {
            return s with { Refusal = $"Nothing was added: {refusal.Message} {refusal.Try}".TrimEnd() };
        }

        var node = Node.Create(joint.Id, joint.Version, [.. arguments]);
        var part = s.Graph[moves];
        var graph = AssemblyShapes.ByJoints(part) ? s.Graph : s.Graph.Replace(part.WithArgument("placed-by", new Literal(new ChoiceValue(BuiltIn.JointedPart))));
        graph = InsertFrame(InsertFrame(graph, moves, mine), against, its);
        var block = Flow.BlocksOf(Flow.Assembly)[0];
        graph = graph.InsertInto(picks.Assembly, block, graph[picks.Assembly].Block(block)!.Nodes.Count, node);
        // Named for what it is, as every message about where a part stands says which joint puts it there.
        var taken = graph.NameNeighbours(node.Id).Select(n => n.Name).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stem = type switch { Joints.Revolute => "hinge", Joints.Slider => "slide", Joints.Rigid => "fix", Joints.Ball => "ball", _ => "joint" };
        node = node.WithName(taken.Contains(stem) ? NextFree(stem, taken) : stem);
        graph = Names.OnDemand(graph.Replace(node), registry);
        var told = new Told { Node = node.Id, Said = $"{node.Name} now places {Telling.Name(graph, moves)}.{(AssemblyShapes.ByJoints(part) ? "" : " Its own Offset and Angle are kept, and not used.")}{(said is null ? "" : " " + said)}" };
        return ExpandNew(Edit(s with { Picked = new HashSet<ElementRef>() }, graph, node.Id, told), node);
    }

    private static double Dot(Direction3D a, Direction3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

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
