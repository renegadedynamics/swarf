using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch's model edges (D11 of docs/format-4.md, work item F11b): a <c>geometry.model-edge</c> node holds a selector of
/// one edge of a shape before the sketch, and gives the sketch that edge seen on its plane, along the plane's normal, as
/// Kerf.Sketching's reference geometry: an entity the solve never moves, which constraints and dimensions hold the maker's
/// own geometry to. It is worked out afresh from the model at every evaluation, so it moves with the edge: a hole
/// dimensioned 10 mm from a plate's edge stays 10 mm from it when the plate grows.
/// </summary>
/// <remarks>
/// <para>
/// The projection is Kerf's (<see cref="ConstrainedSketch.Project(string, Edge)"/>), of the edge brought into the
/// sketch's own coordinates by the plane Swarf gives the sketch (D10: never a frame of Kerf's choosing). Its numbers are
/// then given to the solve as an entity made reference geometry (<see cref="ConstrainedSketch.Reference(string)"/>), which
/// Kerf promises is the same sketch to the bit, so the evaluator, the view's solve and the C# export (which calls
/// <c>Project</c> itself, on the same edge) agree.
/// </para>
/// <para>
/// <b>A line's ends are named by its direction</b> (the directing session's decision of 21 November 2026, D11): Kerf's line
/// runs the way the edge runs, which an unrelated change upstream (a fillet, a chamfer, a step joined) can turn round. So
/// where the model edge's place is stored, its <c>start</c> is whichever of its two ends keeps it running within a quarter
/// turn of the way it ran then: a slide of any length, or a turn of a hair, swaps nothing. The geometry's rule (the end with
/// the smaller x in the sketch's own coordinates, or, where the two differ in x by no more than the tolerance, the smaller
/// y) decides only when nothing is stored yet, the moment it is made. An edge can't tell a turn of 30° from one of 150° the
/// other way, so where it has turned by more than 45° it warns that its ends may have changed places
/// (<see cref="TurnedFar"/>), and where it has turned exactly a quarter, the rule decides and it warns that its ends can't be
/// told (<see cref="EndsUnclear"/>); both travel with the sketch, until it is next drawn. An edge that would project the
/// other way is turned round (its two ends' numbers swapped), here and in the export's helper alike, by the same code
/// (<see cref="SketchFollow.Ends"/>). An arc keeps Kerf's counter-clockwise run about the plane's normal, which is already
/// the geometry's; a circle has no ends.
/// </para>
/// <para>
/// <b>Where it was when the sketch was last drawn</b> is stored on the node, beside the drawn geometry's positions (a line's
/// <c>start</c> and <c>end</c>; a circle's <c>center</c> and <c>radius</c>; an arc's <c>center</c>, <c>start</c> and
/// <c>end</c>): one snapshot of one moment, written with them, never apart, by <see cref="SketchNodes.WithPositions"/>
/// alone. It is derived data. From it the sketch follows the edge, step by step, to where it is now (<see cref="SketchFollow"/>).
/// </para>
/// </remarks>
public static class ModelEdges
{
    /// <summary>The kind of node in the text form: <c>model-edge edge1</c>.</summary>
    public const string Kind = "model-edge";

    /// <summary>The operation of a model edge.</summary>
    public const string Operation = SketchNodes.GeometryPrefix + Kind;

    /// <summary>The parameter that holds the selector of the one edge.</summary>
    public const string Of = "of";

    /// <summary>The codes a model edge's failures and warnings are said with (D17).</summary>
    public const string NotOneEdge = "swarf.model-edge-not-one-edge", Ellipse = "swarf.model-edge-ellipse",
                        EndOn = "swarf.model-edge-end-on", Unprojectable = "swarf.model-edge-unprojectable", NoEdge = "swarf.model-edge-no-edge",
                        EndsUnclear = "swarf.model-edge-ends-unclear", TurnedFar = "swarf.model-edge-turned-far";

    /// <summary>Whether a node is a model edge.</summary>
    public static bool Is(Node node) => node.Operation == Operation;

    /// <summary>What a new model edge is called: edge1, edge2, as a line is line1.</summary>
    public const string Stem = "edge";

    /// <summary>The arguments that store where a model edge was when the sketch was last drawn, by the shape it then was:
    /// named as a line's, a circle's and an arc's are.</summary>
    public static readonly IReadOnlyList<string> StoredArguments = ["start", "end", "center", "radius"];

    /// <summary>The parameters those are, after <see cref="Of"/>: none is needed, and none is written in the text form.</summary>
    internal static IEnumerable<Parameter> StoredParameters()
    {
        const string where = "Where the edge was, seen on the sketch's plane, when the sketch was last drawn: written by Swarf with the drawing's " +
                             "positions at every edit, never typed, so the sketch can follow it when the model changes. Not needed: without it, nothing is followed.";
        foreach (var name in StoredArguments.Where(n => n != "radius"))
        {
            yield return new Parameter(name, name == "center" ? "Centre" : char.ToUpperInvariant(name[0]) + name[1..], ValueKind.Vector)
            {
                Documentation = where,
            };
        }

        yield return new Parameter("radius", "Radius", ValueKind.Number)
        {
            Dimension = Dimension.Length, Minimum = 0, MinimumExclusive = true, Documentation = where,
        };
    }

    /// <summary>
    /// A sketch with a model edge added, named <paramref name="name"/> or the next free <c>edge1</c>, <c>edge2</c>: put
    /// before the sketch's first constraint, as sketch mode puts what it draws, so everything held to it is below it.
    /// <paramref name="edge"/> is a selector of edges, which remembers what it selected where the caller knows.
    /// </summary>
    public static (Node Sketch, Node ModelEdge) Add(Node sketch, Selector edge, string? name = null)
    {
        var nodes = SketchNodes.NodesOf(sketch);
        var taken = nodes.Select(n => n.Name).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (name is null)
        {
            var n = 1;
            while (taken.Contains($"{Stem}{n}"))
            {
                n++;
            }

            name = $"{Stem}{n}";
        }

        var made = Node.Create(Operation, 1, (Of, edge)).WithName(name);
        var at = nodes.ToList().FindIndex(SketchNodes.IsConstraint);
        var list = nodes.ToList();
        list.Insert(at < 0 ? list.Count : at, made);
        return (sketch.WithBlocks(Block.Of(SketchNodes.Nodes, [.. list])), made);
    }

    /// <summary>
    /// An edge seen in a sketch: a line (its start and end, by the geometry's rule), a whole circle (its centre; its
    /// radius), or an arc (its centre, start and end, counter-clockwise), in the sketch's own coordinates, millimetres.
    /// </summary>
    public sealed record Projection(string Shape, IReadOnlyList<Point2D> Points, double Radius = 0)
    {
        /// <summary>The projection a model edge's result holds (a group of its named values, as a line's, a circle's or
        /// an arc's); null if it holds none.</summary>
        public static Projection? From(Value? value)
        {
            if (value is not GroupValue { Named: var named })
            {
                return null;
            }

            static Point2D? P(Value? v) => v is VectorValue p ? new Point2D(p.X, p.Y) : null;
            var radius = named.GetValueOrDefault("radius") is NumberValue r ? r.Number : (double?)null;
            return Of(P(named.GetValueOrDefault("start")), P(named.GetValueOrDefault("end")), P(named.GetValueOrDefault("center")), radius);
        }

        /// <summary>Where a model edge was when its sketch was last drawn, as its node stores it; null where nothing is
        /// stored (or what is doesn't make a line, a circle or an arc).</summary>
        public static Projection? Stored(Node node)
        {
            static Point2D? P(Argument? a) => a is Literal { Value: VectorValue v } ? new Point2D(v.X, v.Y) : null;
            var radius = node.Arguments.GetValueOrDefault("radius") is Literal { Value: NumberValue { Number: > 0 } r } ? r.Number : (double?)null;
            return Of(P(node.Arguments.GetValueOrDefault("start")), P(node.Arguments.GetValueOrDefault("end")), P(node.Arguments.GetValueOrDefault("center")), radius);
        }

        private static Projection? Of(Point2D? start, Point2D? end, Point2D? centre, double? radius) => (start, end, centre, radius) switch
        {
            ({ } s, { } e, null, null) => new Projection("line", [s, e]),
            (null, null, { } c, { } rr) => new Projection("circle", [c], rr),
            ({ } s, { } e, { } c, null) => new Projection("arc", [c, s, e], Distance(c, s)),
            ({ } s, { } e, { } c, { }) => new Projection("arc", [c, s, e], Distance(c, s)),
            _ => null,
        };

        /// <summary>The projection as a model edge's result: the named values a line, circle or arc of the sketch has.</summary>
        public GroupValue Value()
        {
            static Value P(Point2D p) => new VectorValue(p.X, p.Y, 0);
            static Value L(double x) => new NumberValue(x, Dimension.Length);
            (string, Value)[] values = Shape switch
            {
                "line" => [("start", P(Points[0])), ("end", P(Points[1])), ("length", L(Distance(Points[0], Points[1])))],
                "circle" => [("center", P(Points[0])), ("radius", L(Radius))],
                _ => [("center", P(Points[0])), ("start", P(Points[1])), ("end", P(Points[2])), ("radius", L(Radius)), ("angle", new NumberValue(Sweep, Dimension.Angle))],
            };
            return new GroupValue(values.Aggregate(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal), (d, v) => d.SetItem(v.Item1, v.Item2)));
        }

        /// <summary>The arguments that store it on its node (<see cref="StoredArguments"/>), to the thousandth of a
        /// millimetre as the drawn geometry's are.</summary>
        public IReadOnlyList<(string Name, Literal Value)> Arguments()
        {
            static Literal P(Point2D p) => new(new VectorValue(Math.Round(p.X, 3) + 0.0, Math.Round(p.Y, 3) + 0.0, 0)); // + 0.0: never -0
            return Shape switch
            {
                "line" => [("start", P(Points[0])), ("end", P(Points[1]))],
                "circle" => [("center", P(Points[0])), ("radius", new Literal(new NumberValue(Math.Round(Radius, 3), Dimension.Length)))],
                _ => [("center", P(Points[0])), ("start", P(Points[1])), ("end", P(Points[2]))],
            };
        }

        /// <summary>It as where a model edge was when the sketch was last drawn, for following it from there
        /// (<see cref="SketchFollow"/>).</summary>
        internal SketchFollow.Was Was(string id) => Shape switch
        {
            "line" => new SketchFollow.Was(id, Start: Points[0], End: Points[1]),
            "circle" => new SketchFollow.Was(id, Center: Points[0], Radius: Radius),
            _ => new SketchFollow.Was(id, Start: Points[1], End: Points[2], Center: Points[0], Radius: Radius),
        };

        // An arc's angle, counter-clockwise from its start to its end, in degrees, as Kerf's SweepAngle is.
        private double Sweep
        {
            get
            {
                var a = Math.Atan2(Points[1].Y - Points[0].Y, Points[1].X - Points[0].X);
                var b = Math.Atan2(Points[2].Y - Points[0].Y, Points[2].X - Points[0].X);
                var sweep = (b - a) * 180 / Math.PI;
                return sweep <= 0 ? sweep + 360 : sweep;
            }
        }

        /// <summary>The projection added to a sketch as reference geometry: drawn where it is, then fixed there.</summary>
        public ConstrainedSketch AddTo(ConstrainedSketch sketch, string id) => (Shape switch
        {
            "line" => sketch.Line(id, Points[0], Points[1]),
            "circle" => sketch.Circle(id, Points[0], Radius),
            _ => sketch.Arc(id, Points[0], Points[1], Points[2]),
        }).Reference(id);
    }

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    /// <summary>
    /// The edge in the sketch's own coordinates: as it is on XY written in (where the sketch is the very sketch it is on
    /// XY), else brought into the plane's frame. The C# export's helper does the same (<see cref="CSharpHelper"/>).
    /// </summary>
    public static Edge Local(Edge edge, PlaneValue plane) => plane.Key == "XY" ? edge : plane.Plane.ToLocalCoords(edge);

    /// <summary>
    /// What a model edge's selection gives the sketch: its one edge projected onto the sketch's plane, as the node's result
    /// (the named values of a line, a circle or an arc, in the sketch's own coordinates), carrying the selector's warnings
    /// (a changed selection, a pick by number); or why it can't, in plain words, saying what would work. A selection of
    /// more or fewer than one edge, an edge seen end-on (a point), a circle seen at an angle (an ellipse, which a model edge
    /// can't be yet) or edge-on (a line that is no circle), and a curve Kerf can't project are each refused: never a
    /// sketch quietly held to something else. A line's ends are named by the way it ran, <paramref name="stored"/> (its
    /// node's place when the sketch was last drawn), by its direction then, else by the geometry's rule (<see cref="SketchFollow.Ends"/>).
    /// </summary>
    public static Value Project(Value selected, PlaneValue plane, Projection? stored = null, string? name = null)
    {
        if (selected is ErrorValue failed)
        {
            return failed;
        }

        if (selected is not EdgesValue edges)
        {
            return new ErrorValue("swarf.wrong-argument", $"A model edge is an edge of the model, and it was given {selected.Summary}.")
            {
                Try = "Pick one edge of the model in sketch mode, with Model edge.",
            };
        }

        if (edges.NoRule)
        {
            return new ErrorValue(NoEdge, "No edge chosen yet: a model edge is one edge of the model, seen on the sketch's plane.")
            {
                Try = "Pick the edge in the view, in sketch mode, with Model edge, or choose a rule for the selector.",
            };
        }

        if (edges.Edges.Count != 1)
        {
            return new ErrorValue(NotOneEdge, $"A model edge is one edge of the model, and its selector selects {edges.Summary}.")
            {
                Try = "Choose a rule that selects one edge, or pick one. Each edge is a model edge of its own: clicking a face in sketch mode with " +
                      "Model edge makes one for each edge round its outside.",
                Where = [.. Place.Of(edges.Edges.Select(e => (Shape)e)).Select(p => p with { Source = PlaceSource.Given })],
            };
        }

        var edge = edges.Edges[0];
        var where = Place.Of([edge]).Select(p => p with { Source = PlaceSource.Given }).ToList();
        SketchEntity entity;
        try
        {
            entity = new ConstrainedSketch(Plane.XY).Project(Kind, Local(edge, plane)).Entities.Single();
        }
        catch (ArgumentException e)
        {
            return new ErrorValue(Unprojectable, "This edge is a curve Kerf can't project into a sketch: only straight edges, circles and arcs can be model edges.")
            {
                Try = "Pick a straight edge, or a circle or an arc that lies parallel to the sketch's plane.",
                Detail = e.Message,
                Where = where,
            };
        }

        var curve = TypeOf(edge) is GeomType.Line ? "straight edge" : "curved edge";
        switch (entity)
        {
            case SketchPoint:
                return new ErrorValue(EndOn, $"This {curve} runs straight towards the sketch's plane, so on the plane it is only a point, and as a model " +
                                             "edge it would be no line at all.")
                {
                    Try = "Pick an edge that lies along the sketch's plane or crosses it at a slant, such as an edge of the face the sketch is on, or hold " +
                          "the geometry to a corner by an end of an edge that ends there.",
                    Where = where,
                };
            case SketchLine when TypeOf(edge) is not GeomType.Line:
                return new ErrorValue(Ellipse, "This circle stands edge-on to the sketch's plane, so seen on it it is only a line across, which isn't the " +
                                               "circle: as a model edge it would mislead.")
                {
                    Try = "Pick a circle that lies parallel to the sketch's plane (a hole's rim on the face the sketch is on), or a straight edge.",
                    Where = where,
                };
            case SketchEllipse or SketchEllipseArc:
                return new ErrorValue(Ellipse, "This circle is at an angle to the sketch's plane, so seen on it it is an ellipse, and a model edge can't " +
                                               "be an ellipse yet: following one as the model changes isn't built.")
                {
                    Try = "Pick a circle that lies parallel to the sketch's plane (a hole's rim on the face the sketch is on, or on a face parallel to " +
                          "it), or a straight edge; or draw an ellipse of the sketch's own (Ellipse, Shift+C), held by its dimensions, which won't " +
                          "follow the model.",
                    Where = where,
                };
            case SketchLine l:
                // Its ends the ends they were, whichever way the model's edge runs: given to the solve as a line drawn so,
                // then made reference geometry, as the export's helper gives it.
                var (start, end, unclear, far) = SketchFollow.Ends(l.Start, l.End, stored is { Shape: "line" } ? stored.Was(name ?? Kind) : null);
                var line = Warned(new Projection("line", [start, end]), edges);
                return unclear ? line with { Warnings = [.. line.Warnings, Unclear(name ?? "The model edge")] }
                    : far ? line with { Warnings = [.. line.Warnings, Far(name ?? "The model edge")] }
                    : line;
            case SketchCircle c:
                return Warned(new Projection("circle", [c.Center], c.Radius), edges);
            case SketchArc a:
                return Warned(new Projection("arc", [a.Center, a.Start, a.End], a.Radius), edges);
            default:
                return new ErrorValue(Unprojectable, $"This edge projects to a {entity.GetType().Name}, which a model edge can't be yet.")
                {
                    Try = "Pick a straight edge, or a circle or an arc that lies parallel to the sketch's plane.",
                    Where = where,
                };
        }
    }

    // The projection as the node's value, with what the selector says (a changed selection is loud where it is).
    private static Value Warned(Projection projection, EdgesValue edges) =>
        projection.Value() with { Warnings = edges.Warnings };

    private static GeomType? TypeOf(Edge edge)
    {
        try
        {
            return edge.GeomType;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>The warning on a model edge that has turned exactly a quarter since the sketch was last drawn: its two ends
    /// can't be told apart by its direction then, so which is its start was decided by the geometry's rule, and may not be
    /// what was held to it.</summary>
    public static Notice Unclear(string name) =>
        new(EndsUnclear, $"{name} has turned a quarter turn since the sketch was last drawn, so which of its ends is {name}.start can't be told from which " +
                         $"way it ran then: it was taken by the rule for a new model edge (the end further left, or lower), and what was held to {name}.start " +
                         $"or {name}.end may now be held to the other end.")
        {
            Try = $"Open the sketch and look at what is held to {name}.start or {name}.end; hold it to the other end if that is what was meant. Any edit " +
                  "in sketch mode stores the sketch as it is now, and its ends are kept from there.",
            Where = [Explain.Sketch(name)],
        };

    /// <summary>The warning on a model edge that has turned by more than 45° since the sketch was last drawn: an edge can't
    /// tell a turn of 30° from one of 150° the other way, so its start is the end that keeps its direction within a quarter
    /// turn of how it ran then, which may not be the end it was; and a line's sides are named by its direction, so what is
    /// measured from it may be on its other side too.</summary>
    public static Notice Far(string name) =>
        new(TurnedFar, $"{name} has turned a long way since the sketch was last drawn (more than 45°), so its ends may have changed places: {name}.start " +
                       "is taken as the end that keeps it running within a quarter turn of the way it ran then, and its sides are named by that way, so " +
                       $"anything held to or measured from {name} may now be at its other end or on its other side.")
        {
            Try = $"Open the sketch and look at everything held to or measured from {name}: where something has landed at the wrong end of it or on the wrong " +
                  "side, put it right there (hold it to the other end, or drag it back across). Any edit in sketch mode stores the sketch as it is now, and this " +
                  "is said no more.",
            Where = [Explain.Sketch(name)],
        };

    /// <summary>The C# export's helpers (C9): a model edge's one edge in the sketch's own coordinates, as <see cref="Local"/>
    /// brings it there, refusing any other number of edges as the evaluator does; and the sketch with it added as the
    /// evaluator adds it, a line's ends named by the way it ran by the same code (<see cref="SketchFollow.Ends"/>), refusing
    /// where the app warns of them (a quarter turn, or more than 45°), since exported code has no warnings to show.</summary>
    public const string CSharpHelper = """

            /// <summary>A sketch's model edge: its one edge, in the sketch's own coordinates (on XY written in, as it is).</summary>
            private static Edge SketchEdge(ShapeList<Edge> edges, Plane? plane = null) =>
                edges.Count != 1 ? throw new InvalidOperationException($"A sketch's model edge is one edge, and its selector selects {edges.Count}.")
                : plane is null ? edges[0] : plane.ToLocalCoords(edges[0]);

            /// <summary>A sketch with a model edge added, projected and held where the model puts it: a straight one's start is
            /// the end that keeps it running within a quarter turn of the way it ran when the sketch was last drawn
            /// (<paramref name="was"/>), or, with nothing stored, its end with the smaller x (the smaller y where it stands
            /// upright), whichever way the edge runs. Where it has turned exactly a quarter, or more than 45°, it throws, as the
            /// app warns.</summary>
            private static ConstrainedSketch SketchModelEdge(ConstrainedSketch sketch, string id, Edge edge, SketchFollow.Was[] was)
            {
                if (new ConstrainedSketch(Plane.XY).Project(id, edge).Entities.Single() is not SketchLine l)
                {
                    return sketch.Project(id, edge);
                }

                var (start, end, unclear, far) = SketchFollow.Ends(l.Start, l.End, was.FirstOrDefault(w => w.Id == id));
                return unclear ? throw new InvalidOperationException($"{id} has turned a quarter turn since the sketch was last drawn, so which of its ends is {id}.start can't be told (swarf.model-edge-ends-unclear).")
                    : far ? throw new InvalidOperationException($"{id} has turned a long way since the sketch was last drawn (more than 45°), so its ends may have changed places, and anything held to or measured from it may now be at its other end or on its other side (swarf.model-edge-turned-far).")
                    : sketch.Line(id, start, end).Reference(id);
            }

        """;
}
