using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Selection;

/// <summary>
/// The selector steps Swarf applies itself, over Kerf's topology (D5 of docs/format-4.md): the edges round some faces,
/// a chain of edges that meet smoothly, and the nearest to a point. Kerf 0.9.0's <c>Selector</c> has none of them; if
/// it gains them, the export becomes Kerf's text and nothing in the file changes. The C# export writes the same three
/// as small helpers in the exported class (<see cref="ExportedCode"/>), which do exactly what these do.
/// </summary>
public static class SwarfSteps
{
    /// <summary>The largest angle, in radians, between two edges' directions at a shared end for them to meet smoothly.
    /// A fillet's edges meet the faces' edges exactly, to Kerf's own accuracy; a corner a hair off straight is a corner,
    /// and is not carried on.</summary>
    public const double Smooth = 1e-5;

    /// <summary>How close two ends are to be one: Kerf's own tolerance.</summary>
    public const double Meet = 1e-6;

    /// <summary>
    /// The edges so far that are round the faces an <see cref="OfStep"/> was given: all of each face's edges, its outer
    /// boundary's, or its holes'. The faces must be of the same shape as the edges: faces of another solid share no
    /// edge with it, and that is said, not shown as nothing.
    /// </summary>
    public static ShapeList<Shape> EdgesRound(ModelShape part, ShapeList<Shape> current, OfStep step)
    {
        if (step.Faces is not Literal { Value: FacesValue faces })
        {
            throw new SelectorException($"The step .{step.Text} needs its faces worked out first.");
        }

        var own = part.Faces();
        if (faces.Faces.Any(f => !own.Any(o => o.IsSame(f))))
        {
            throw new SelectorException($"The faces the step .{OfStep.Name(step.Loop)}(…) takes are another shape's than the edges it narrows.")
            {
                Try = "Select the faces of the same solid as the edges.",
            };
        }

        var round = new List<Shape>();
        foreach (var face in faces.Faces)
        {
            IEnumerable<Edge> edges = step.Loop switch
            {
                EdgeLoop.Outer => face.OuterWire().Edges(),
                EdgeLoop.Holes => face.InnerWires().SelectMany(w => w.Edges()),
                _ => face.Edges(),
            };
            round.AddRange(edges.Select(e => e.AsShape()));
        }

        return new ShapeList<Shape>(current.Where(e => round.Any(r => r.IsSame(e))));
    }

    /// <summary>
    /// The edges so far, each carried on along every edge of the shape that meets it smoothly, and on from those: in the
    /// shape's own order. Two edges meet smoothly where they share an end and leave it in opposite directions, one line
    /// to within <see cref="Smooth"/>: a cusp, where they leave it the same way, is a corner.
    /// </summary>
    public static ShapeList<Shape> Chained(ModelShape part, ShapeList<Shape> current)
    {
        var all = part.Edges().Select(e => e.AsShape()).ToList();
        var ends = all.Select(Ends).ToList();
        var inChain = all.Select(e => current.Any(c => c.IsSame(e))).ToArray();
        var waiting = new Queue<int>(Enumerable.Range(0, all.Count).Where(i => inChain[i]));
        while (waiting.Count > 0)
        {
            var i = waiting.Dequeue();
            for (var j = 0; j < all.Count; j++)
            {
                if (!inChain[j] && MeetSmoothly(ends[i], ends[j]))
                {
                    inChain[j] = true;
                    waiting.Enqueue(j);
                }
            }
        }

        return new ShapeList<Shape>(all.Where((_, i) => inChain[i]));
    }

    // An edge's two ends, each with the direction the edge leaves it in; none for an edge Kerf can't follow.
    private static (Point3D At, Vector3D Away)[] Ends(Shape edge)
    {
        try
        {
            var e = edge.As<Edge>();
            var (start, end) = (e.PositionAt(0), e.PositionAt(1));
            var (leaving, arriving) = (Unit(e.TangentAt(0)), Unit(e.TangentAt(1)));
            return leaving is { } l && arriving is { } a ? [(start, l), (end, new Vector3D(-a.X, -a.Y, -a.Z))] : [];
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return [];
        }
    }

    private static bool MeetSmoothly((Point3D At, Vector3D Away)[] a, (Point3D At, Vector3D Away)[] b)
    {
        foreach (var (p, u) in a)
        {
            foreach (var (q, v) in b)
            {
                var gap = Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y) + (p.Z - q.Z) * (p.Z - q.Z));
                // Leaving the shared end in opposite directions: one carries straight on into the other.
                if (gap <= Meet && u.X * v.X + u.Y * v.Y + u.Z * v.Z <= -Math.Cos(Smooth))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static Vector3D? Unit(Vector3D v)
    {
        var length = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
        return length > 1e-12 ? new Vector3D(v.X / length, v.Y / length, v.Z / length) : null;
    }

    /// <summary>
    /// The nearest of the edges or faces so far to the step's point, as many as its count, in order of distance (Kerf's
    /// distance, to the nearest place on each). Where the last one kept and the first one left are as near as each other,
    /// which is kept would be a coin toss: an error, saying so.
    /// </summary>
    public static ShapeList<Shape> Nearest(ShapeList<Shape> current, NearStep step, string what)
    {
        if (step.Point is not Literal { Value: VectorValue p })
        {
            throw new SelectorException($"The step .{step.Text} needs a point: three lengths, a vector from the origin.");
        }

        if (SelectorStep.PlaceOf(step.Count) is not { } count || count < 1)
        {
            throw new SelectorException($"The step .{step.Text} keeps a whole number of the nearest, 1 or more.");
        }

        var point = new Point3D(p.X, p.Y, p.Z);
        var measured = current.Select(s => (Shape: s, Distance: s.DistanceTo(point))).OrderBy(x => x.Distance).ToList();
        if (count < measured.Count && measured[count].Distance - measured[count - 1].Distance <= Meet)
        {
            throw new SelectorException($"The step .{step.Text} can't choose: {(count == 1 ? $"two {what}" : $"the {Nth(count)} and the {Nth(count + 1)} of the {what}")} " +
                                        $"nearest the point are as near as each other, {NumberValue.Format(measured[count].Distance)} mm from it.")
            {
                Try = "Give a point nearer the one you mean, or keep more of them.",
            };
        }

        return new ShapeList<Shape>(measured.Take(count).Select(x => x.Shape));
    }

    private static string Nth(int n) => n.ToString(CultureInfo.InvariantCulture) + (n % 100 is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });

    /// <summary>Whether exported code calls one of the helpers.</summary>
    public static bool Used(string code) =>
        System.Text.RegularExpressions.Regex.IsMatch(code, @"(?<![\w.])(EdgesOf|OuterEdgesOf|HoleEdgesOf|Chain|Near)\(");

    /// <summary>
    /// The three steps as C#, written into the exported class where it uses one (C9; D5): the same rules as above, so the
    /// code gives the graph's result. A step that can't choose throws, as the graph's node fails.
    /// </summary>
    public const string ExportedCode = """

            /// <summary>The edges so far that are round some faces: all of each face's edges.</summary>
            private static ShapeList<Edge> EdgesOf(ShapeList<Edge> edges, ShapeList<Face> faces) =>
                Round(edges, faces.SelectMany(f => f.Edges()));

            /// <summary>The edges so far on the faces' outer boundaries.</summary>
            private static ShapeList<Edge> OuterEdgesOf(ShapeList<Edge> edges, ShapeList<Face> faces) =>
                Round(edges, faces.SelectMany(f => f.OuterWire().Edges()));

            /// <summary>The edges so far round the faces' holes.</summary>
            private static ShapeList<Edge> HoleEdgesOf(ShapeList<Edge> edges, ShapeList<Face> faces) =>
                Round(edges, faces.SelectMany(f => f.InnerWires().SelectMany(w => w.Edges())));

            private static ShapeList<Edge> Round(ShapeList<Edge> edges, System.Collections.Generic.IEnumerable<Edge> round)
            {
                var r = round.ToList();
                return new ShapeList<Edge>(edges.Where(e => r.Any(x => x.IsSame(e))));
            }

            /// <summary>The edges so far, carried on along every edge of the shape that meets one smoothly.</summary>
            private static ShapeList<Edge> Chain(ModelShape shape, ShapeList<Edge> edges)
            {
                var all = shape.Edges().ToList();
                var ends = all.Select(e => new[] { (e.PositionAt(0), Unit(e.TangentAt(0), 1)), (e.PositionAt(1), Unit(e.TangentAt(1), -1)) }).ToList();
                var chain = all.Select(e => edges.Any(c => c.IsSame(e))).ToArray();
                var waiting = new System.Collections.Generic.Queue<int>(Enumerable.Range(0, all.Count).Where(i => chain[i]));
                while (waiting.Count > 0)
                {
                    var i = waiting.Dequeue();
                    for (var j = 0; j < all.Count; j++)
                    {
                        if (!chain[j] && ends[i].Any(a => ends[j].Any(b => Math.Sqrt(Math.Pow(a.Item1.X - b.Item1.X, 2) + Math.Pow(a.Item1.Y - b.Item1.Y, 2) + Math.Pow(a.Item1.Z - b.Item1.Z, 2)) <= 1e-6 &&
                                a.Item2.X * b.Item2.X + a.Item2.Y * b.Item2.Y + a.Item2.Z * b.Item2.Z <= -Math.Cos(1e-5))))
                        {
                            chain[j] = true;
                            waiting.Enqueue(j);
                        }
                    }
                }

                return new ShapeList<Edge>(all.Where((_, i) => chain[i]));
            }

            private static Vector3D Unit(Vector3D v, double sign)
            {
                var length = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
                return new Vector3D(sign * v.X / length, sign * v.Y / length, sign * v.Z / length);
            }

            /// <summary>The nearest of the shapes so far to a point, as many as count; a tie at the last kept throws.</summary>
            private static ShapeList<T> Near<T>(ShapeList<T> shapes, Vector3D at, double count) where T : IShape
            {
                var point = new Point3D(at.X, at.Y, at.Z);
                var n = (int)count;
                var measured = shapes.Select(s => (Shape: s, Distance: s.AsShape().DistanceTo(point))).OrderBy(x => x.Distance).ToList();
                if (n < measured.Count && measured[n].Distance - measured[n - 1].Distance <= 1e-6)
                {
                    throw new ArgumentException($"Two are as near the point as each other, {measured[n].Distance} mm from it.");
                }

                return new ShapeList<T>(measured.Take(n).Select(x => x.Shape));
            }

        """;
}
