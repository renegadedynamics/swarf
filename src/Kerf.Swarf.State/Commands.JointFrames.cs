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

        if ((picks is [var on] ? PartPicks.PartAt(s, on.Item) : s.Selected is { } id && PartPicks.IsPart(s, id) ? id : null) is not { } part)
        {
            return s with { Refusal = NoFramePart };
        }

        if (picks is [var inside] && inside.Item != part.Value)
        {
            return s with { Refusal = $"Nothing was added: the assembly {Telling.Name(s.Graph, part)} is in is given by a loop or a function. Pick on the part where the assembly itself is." };
        }

        if (s.Graph.Find(part) is not { Owners: [.., var (assembly, block)] } place || assembly.Operation != Flow.Assembly)
        {
            return s with { Refusal = NoFramePart };
        }

        var arguments = new List<(string, Argument)>();
        if (picks is [var picked])
        {
            if (s.Stale || s.ResultOf(part) is not PlacedValue placed || Shown.ShapeOf(placed.Shape) is not { } drawn)
            {
                return s with { Refusal = PartPicks.Refusal(PartPicks.Problem(s, part)) };
            }

            // The numbers are the same on the shape as it was drawn, and the rule is found there (PartPicks).
            var selects = picked.Kind == ElementKind.Edge ? Selects.Edges : Selects.Faces;
            var rule = (search ?? Choose.Suggest)(drawn, selects, [picked.Index]) is [var simplest, ..] ? simplest : SelectorSteps.Numbered([picked.Index]);
            var of = new NodeReference(part);
            arguments.Add(("pick", Selectors.Make(selects, rule.Bound(of), of, Selectors.Picked(drawn, selects, rule))));
            object one = selects == Selects.Edges ? new ShapeList<Kerf.Topology.Edge>([drawn.Edges()[picked.Index]]) : new ShapeList<Kerf.Topology.Face>([drawn.Faces()[picked.Index]]);
            var (points, zero) = FrameWays(one, drawn);
            arguments.Add(("points", new Literal(new ChoiceValue(points))));
            arguments.Add(("zero", new Literal(new ChoiceValue(zero))));
        }

        var node = Node.Create(op.Id, op.Version, [.. arguments]);
        // After its part, and after every frame that follows that already: the order they were made in.
        var beside = assembly.Block(block)!.Nodes;
        var at = place.Index;
        while (at + 1 < beside.Count && beside[at + 1].Operation == Flow.JointFrame)
        {
            at++;
        }

        return Added(s with { Picked = new HashSet<ElementRef>() }, registry, s.Graph.InsertAfter(beside[at].Id, node), node, settle, stem);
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
