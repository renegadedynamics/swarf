using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Schematiq.Collections;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch's references to the model's edges (D11 of docs/format-4.md, work item F11b): a <c>geometry.reference</c> node
/// holds a selector of one edge of a shape before the sketch, and gives the sketch that edge projected onto its plane, along
/// the plane's normal, as Kerf.Sketching's reference geometry: an entity the solve never moves, which constraints and
/// dimensions hold the maker's own geometry to. It is worked out afresh from the model at every evaluation, so it moves
/// with the edge: a hole dimensioned 10 mm from a plate's edge stays 10 mm from it when the plate grows.
/// </summary>
/// <remarks>
/// The projection is Kerf's (<see cref="ConstrainedSketch.Project(string, Edge)"/>), of the edge brought into the
/// sketch's own coordinates by the plane Swarf gives the sketch (D10: never a frame of Kerf's choosing). Its numbers are
/// then given to the solve as an entity made reference geometry (<see cref="ConstrainedSketch.Reference(string)"/>), which
/// Kerf promises is the same sketch to the bit, so the evaluator, the view's solve and the C# export (which calls
/// <c>Project</c> itself) agree.
/// </remarks>
public static class SketchReferences
{
    /// <summary>The kind of node in the text form and Kerf's word for it: <c>reference ref1</c>.</summary>
    public const string Kind = "reference";

    /// <summary>The operation of a reference node.</summary>
    public const string Operation = SketchNodes.GeometryPrefix + Kind;

    /// <summary>The parameter that holds the selector of the one edge.</summary>
    public const string Of = "of";

    /// <summary>The codes a reference's failures are said with (D17).</summary>
    public const string NotOneEdge = "swarf.reference-not-one-edge", Ellipse = "swarf.reference-ellipse",
                        EndOn = "swarf.reference-end-on", Unprojectable = "swarf.reference-unprojectable", NoEdge = "swarf.reference-no-edge";

    /// <summary>Whether a node is a reference to a model's edge.</summary>
    public static bool Is(Graphs.Node node) => node.Operation == Operation;

    /// <summary>What a new reference is called: ref1, ref2, as a line is line1.</summary>
    public const string Stem = "ref";

    /// <summary>
    /// A sketch with a reference to one edge added, named <paramref name="name"/> or the next free <c>ref1</c>, <c>ref2</c>:
    /// put before the sketch's first constraint, as sketch mode puts what it draws, so everything that refers to it is
    /// below it. <paramref name="edge"/> is a selector of edges, which remembers what it selected where the caller knows.
    /// </summary>
    public static (Graphs.Node Sketch, Graphs.Node Reference) Add(Graphs.Node sketch, Graphs.Selector edge, string? name = null)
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

        var reference = Graphs.Node.Create(Operation, 1, (Of, edge)).WithName(name);
        var at = nodes.ToList().FindIndex(SketchNodes.IsConstraint);
        var list = nodes.ToList();
        list.Insert(at < 0 ? list.Count : at, reference);
        return (sketch.WithBlocks(Graphs.Block.Of(SketchNodes.Nodes, [.. list])), reference);
    }

    /// <summary>
    /// An edge projected into a sketch: a line (its start and end), a whole circle (its centre; its radius), or an arc
    /// (its centre, start and end, counter-clockwise), in the sketch's own coordinates, millimetres.
    /// </summary>
    public sealed record Projection(string Shape, IReadOnlyList<Point2D> Points, double Radius = 0)
    {
        /// <summary>The projection a reference node's result holds (a group of its named values, as a line's, a circle's or
        /// an arc's); null if it holds none.</summary>
        public static Projection? From(Value? value)
        {
            if (value is not GroupValue { Named: var named })
            {
                return null;
            }

            static Point2D? P(Value? v) => v is VectorValue p ? new Point2D(p.X, p.Y) : null;
            var (start, end, centre) = (P(named.GetValueOrDefault("start")), P(named.GetValueOrDefault("end")), P(named.GetValueOrDefault("center")));
            var radius = named.GetValueOrDefault("radius") is NumberValue r ? r.Number : (double?)null;
            return (start, end, centre, radius) switch
            {
                ({ } s, { } e, null, _) => new Projection("line", [s, e]),
                (null, null, { } c, { } rr) => new Projection("circle", [c], rr),
                ({ } s, { } e, { } c, { } rr) => new Projection("arc", [c, s, e], rr),
                _ => null,
            };
        }

        /// <summary>The projection as a reference node's result: the named values a line, circle or arc of the sketch has.</summary>
        public GroupValue Value()
        {
            static Value P(Point2D p) => new VectorValue(p.X, p.Y, 0);
            static Value L(double x) => new NumberValue(x, Dimension.Length);
            (string, Value)[] values = Shape switch
            {
                "line" => [("start", P(Points[0])), ("end", P(Points[1])), ("length", L(Math.Sqrt(Math.Pow(Points[1].X - Points[0].X, 2) + Math.Pow(Points[1].Y - Points[0].Y, 2))))],
                "circle" => [("center", P(Points[0])), ("radius", L(Radius))],
                _ => [("center", P(Points[0])), ("start", P(Points[1])), ("end", P(Points[2])), ("radius", L(Radius)), ("angle", new NumberValue(Sweep, Dimension.Angle))],
            };
            return new GroupValue(values.Aggregate(SchematiqDictionary.Empty<string, Value>(StringComparer.Ordinal), (d, v) => d.SetItem(v.Item1, v.Item2)));
        }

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

    /// <summary>
    /// The edge in the sketch's own coordinates: as it is on XY written in (where the sketch is the very sketch it is on
    /// XY), else brought into the plane's frame. The C# export's helper does the same (<see cref="CSharpHelper"/>).
    /// </summary>
    public static Edge Local(Edge edge, PlaneValue plane) => plane.Key == "XY" ? edge : plane.Plane.ToLocalCoords(edge);

    /// <summary>
    /// What a reference's selection gives the sketch: its one edge projected onto the sketch's plane, as the reference
    /// node's result (the named values of a line, a circle or an arc, in the sketch's own coordinates), carrying the
    /// selector's warnings (a changed selection, a pick by number); or why it can't, in plain words, saying what would
    /// work. A selection of more or fewer than one edge, an edge seen end-on (a point), a circle seen at an angle (an
    /// ellipse, which a sketch can't hold yet) or edge-on (a line that is no circle), and a curve Kerf can't project are
    /// each refused: never a sketch quietly held to something else.
    /// </summary>
    public static Value Project(Value selected, PlaneValue plane)
    {
        if (selected is ErrorValue failed)
        {
            return failed;
        }

        if (selected is not EdgesValue edges)
        {
            return new ErrorValue("swarf.wrong-argument", $"A reference refers to an edge of the model, and it was given {selected.Summary}.")
            {
                Try = "Pick one edge of the model in sketch mode, with Reference.",
            };
        }

        if (edges.NoRule)
        {
            return new ErrorValue(NoEdge, "No edge chosen yet: a reference refers to one edge of the model.")
            {
                Try = "Pick the edge in the view, in sketch mode, with Reference, or choose a rule for the selector.",
            };
        }

        if (edges.Edges.Count != 1)
        {
            return new ErrorValue(NotOneEdge, $"A reference refers to one edge of the model, and its selector selects {edges.Summary}.")
            {
                Try = "Choose a rule that selects one edge, or pick one. Each edge is a reference of its own: picking a face in sketch mode makes one for " +
                      "each edge round it.",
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
            return new ErrorValue(Unprojectable, "This edge is a curve Kerf can't project into a sketch: only straight edges, circles and arcs can be referred to.")
            {
                Try = "Refer to a straight edge, or a circle or an arc that lies parallel to the sketch's plane.",
                Detail = e.Message,
                Where = where,
            };
        }

        var curve = TypeOf(edge) is GeomType.Line ? "straight edge" : "curved edge";
        switch (entity)
        {
            case SketchPoint:
                return new ErrorValue(EndOn, $"This {curve} runs straight towards the sketch's plane, so on the plane it is only a point, and a reference " +
                                             "to it would be no line at all.")
                {
                    Try = "Refer to an edge that lies along the sketch's plane or crosses it at a slant, such as an edge of the face the sketch is on, or hold " +
                          "the geometry to a corner with a reference to an edge that ends there.",
                    Where = where,
                };
            case SketchLine when TypeOf(edge) is not GeomType.Line:
                return new ErrorValue(Ellipse, "This circle stands edge-on to the sketch's plane, so seen on it it is only a line across, which isn't the " +
                                               "circle: a reference to it would mislead.")
                {
                    Try = "Refer to a circle that lies parallel to the sketch's plane (a hole's rim on the face the sketch is on), or to a straight edge.",
                    Where = where,
                };
            case SketchEllipse or SketchEllipseArc:
                return new ErrorValue(Ellipse, "This circle is at an angle to the sketch's plane, so seen on it it is an ellipse, and a sketch can't hold an " +
                                               "ellipse yet.")
                {
                    Try = "Refer to a circle that lies parallel to the sketch's plane (a hole's rim on the face the sketch is on, or on a face parallel to " +
                          "it), or to a straight edge.",
                    Where = where,
                };
            case SketchLine l:
                return Warned(new Projection("line", [l.Start, l.End]), edges);
            case SketchCircle c:
                return Warned(new Projection("circle", [c.Center], c.Radius), edges);
            case SketchArc a:
                return Warned(new Projection("arc", [a.Center, a.Start, a.End], a.Radius), edges);
            default:
                return new ErrorValue(Unprojectable, $"This edge projects to a {entity.GetType().Name}, which a sketch can't hold yet.")
                {
                    Try = "Refer to a straight edge, or a circle or an arc that lies parallel to the sketch's plane.",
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

    /// <summary>The C# export's helper (C9): a reference's one edge in the sketch's own coordinates, as
    /// <see cref="Local"/> brings it there, refusing any other number of edges as the evaluator does.</summary>
    public const string CSharpHelper = """

            /// <summary>A sketch's reference: its one edge, in the sketch's own coordinates (on XY written in, as it is).</summary>
            private static Edge SketchEdge(ShapeList<Edge> edges, Plane? plane = null) =>
                edges.Count != 1 ? throw new InvalidOperationException($"A sketch's reference refers to one edge, and its selector selects {edges.Count}.")
                : plane is null ? edges[0] : plane.ToLocalCoords(edges[0]);

        """;
}
