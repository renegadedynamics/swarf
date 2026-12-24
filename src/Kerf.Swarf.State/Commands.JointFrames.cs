using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;

namespace Kerf.Swarf.State;

/// <summary>Adding a Joint frame (C34): on the part a face or an edge is picked on, or the part selected, with the ways it needs
/// written in from the pick, so a hole or an edge picked gives a frame and not a question.</summary>
public static partial class Commands
{
    /// <summary>Why a frame can't be added where there is no part to be of.</summary>
    public const string NoFramePart = "Nothing was added: a joint frame is of a part of an assembly. Pick a face or an edge on a part first, or select the part.";

    private static AppState AddFrame(AppState s, Registry registry, Operation op, bool settle, string? stem, Choose.Search? search = null)
    {
        var picks = s.Choosing is null ? s.Picked.ToList() : [];
        if (picks.Count > 1)
        {
            return s with { Refusal = "Nothing was added: a joint frame is taken from one face or one edge, and more than one thing is picked. Pick one." };
        }

        if (picks is [{ Kind: ElementKind.Vertex }])
        {
            return s with { Refusal = "Nothing was added: a joint frame at a corner is at the end of an edge. Pick the edge that ends there, and set Where to that end." };
        }

        if ((picks is [var on] ? TopOf(s, on.Item) : s.Selected is { } id && PartPicks.IsPart(s, id) ? id : null) is not { } part)
        {
            return s with { Refusal = NoFramePart };
        }

        if (picks is [var inside] && PartPicks.Direct(s, inside.Item) is null)
        {
            return s with { Refusal = $"Nothing was added: the assembly {Telling.Name(s.Graph, part)} is in is given by a loop or a function. Pick on the part where the assembly itself is." };
        }

        if (s.Graph.Find(part) is not { Owners: [.., var (assembly, _)] } || assembly.Operation != Flow.Assembly)
        {
            return s with { Refusal = NoFramePart };
        }

        var graph = s.Graph;
        var node = Node.Create(op.Id, op.Version);
        if (picks is [var picked])
        {
            var (taken, refused) = FrameFrom(s, ref graph, op, picked, search);
            if (taken is null)
            {
                return s with { Refusal = refused };
            }

            node = taken;
        }

        return Added(s with { Picked = new HashSet<ElementRef>() }, registry, InsertFrame(graph, part, node), node, settle, stem);
    }

    // The part beside the frame that an item is, or is in.
    private static NodeId? TopOf(AppState s, string item) => PartPicks.WayOf(s, item) is { Count: > 0 } way ? way[0] : null;

    // A frame on a part from a pick on it, its ways written in from what is picked; or why it can't be taken. A part inside an assembly another
    // places is reached by names from the one beside the frame ("left hinge.pin", C7 and C36), so one with none is given one in the graph.
    private static (Node? Node, string? Refusal) FrameFrom(AppState s, ref Graph graph, Operation op, ElementRef picked, Choose.Search? search = null)
    {
        var way = PartPicks.WayOf(s, picked.Item);
        if (s.Stale || Drawn(s, picked) is not { } drawn)
        {
            return (null, PartPicks.Refusal(PartPicks.Problem(s, way[^1])));
        }

        foreach (var inner in way.Skip(1))
        {
            graph = graph.EnsureNamed(inner, "part");
        }

        var named = graph;

        // The numbers are the same on the shape as it was drawn, and the rule is found there (PartPicks).
        var selects = picked.Kind == ElementKind.Edge ? Selects.Edges : Selects.Faces;
        var rule = (search ?? Choose.Suggest)(drawn, selects, [picked.Index]) is [var simplest, ..] ? simplest : SelectorSteps.Numbered([picked.Index]);
        Argument of = way.Count == 1 ? new NodeReference(way[0]) : new PathReference(new NodeReference(way[0]), [.. way.Skip(1).Select(p => (PathStep)new NameStep(named[p].Name!))]);
        object one = selects == Selects.Edges ? new ShapeList<Kerf.Topology.Edge>([drawn.Edges()[picked.Index]]) : new ShapeList<Kerf.Topology.Face>([drawn.Faces()[picked.Index]]);
        var (points, zero) = FrameWays(one, drawn);
        return (Node.Create(op.Id, op.Version, ("pick", Selectors.Make(selects, rule.Bound(of), of, Selectors.Picked(drawn, selects, rule))),
            ("points", new Literal(new ChoiceValue(points))), ("zero", new Literal(new ChoiceValue(zero)))), null);
    }

    // A frame put after its part, and after every frame that follows that already: the order they were made in.
    private static Graph InsertFrame(Graph graph, NodeId part, Node frame)
    {
        var place = graph.Find(part)!;
        var at = place.Index;
        while (at + 1 < place.Nodes.Count && place.Nodes[at + 1].Operation == Flow.JointFrame)
        {
            at++;
        }

        return graph.InsertAfter(place.Nodes[at].Id, frame);
    }

    /// <summary>The ways a new frame is given for what it is taken from: out of the solid where that is told, else towards the plus side of
    /// the part's own way it runs nearest along; and its zero from the part's X, or from its Y where it points nearer along X than
    /// halfway. What can't be a frame at all keeps the defaults, and says so itself.</summary>
    internal static (string Points, string Zero) FrameWays(object pick, ModelShape shape)
    {
        // Z before X and Y, for a ball, which has no way of its own.
        foreach (var points in new[] { JointFrames.Out }.Concat(new[] { "plus-z", "plus-x", "plus-y" }))
        {
            // Zero from X, or from Y where X is along it: one of the two always serves.
            foreach (var zero in new[] { "x", "y" })
            {
                try
                {
                    var z = JointFrames.Of(pick, shape, points, JointFrames.Middle, zero, null, JointFrames.Out, default, 0, "").ZDirection;
                    var way = points == JointFrames.Out ? points
                        : pick is ShapeList<Kerf.Topology.Face> and [{ GeometryKind: GeometryKind.Sphere }] ? "plus-z" : JointFrames.Nearest(new Vector3D(z.X, z.Y, z.Z));
                    return (way, Math.Abs(z.X) > Math.Sqrt(0.5) + 1e-6 ? "y" : "x");
                }
                catch (Refused)
                {
                    // Not this way: the next.
                }
            }
        }

        return (JointFrames.Out, "x");
    }
}
