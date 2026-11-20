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
    /// The edges so far that are round the faces an <see cref="OfStep"/> was given, taken together as the region they
    /// make (D5): all of their edges, each once; the edges on the region's outside boundary; or those round the openings
    /// inside it. An edge between two of the faces (or a face's own seam) is inside the region, so in neither of the
    /// last two. The faces must be of the same shape as the edges: faces of another solid share no edge with it, and
    /// that is said, not shown as nothing.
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

        var round = Region([.. faces.Faces], step.Loop);
        return new ShapeList<Shape>(current.Where(e => round.Any(r => r.IsSame(e))));
    }

    /// <summary>
    /// The edges of some faces taken together (D5): all, each once; or the boundary of the region they make (each edge
    /// of just one of them, a seam not counted), in loops of edges that meet end to end, sorted into the outside and the
    /// openings. A loop with no edge of a face's own outer boundary is an opening. Of the loops that have one, within one
    /// region (faces joined by edges between them), one whose box lies inside another's, and is smaller, is an opening
    /// in it (a ring of faces round a gap); the rest are the outside (both rims of a cylinder's side).
    /// </summary>
    public static List<Shape> Region(IReadOnlyList<Face> faces, EdgeLoop loop)
    {
        var seams = faces.SelectMany(f => f.Seams).Select(e => e.AsShape()).ToList();
        var all = new List<Shape>();
        var found = new List<(Shape Edge, List<int> Faces, bool Outer)>();
        for (var i = 0; i < faces.Count; i++)
        {
            var outer = faces[i].OuterWire().Edges().Select(e => e.AsShape()).ToList();
            foreach (var edge in faces[i].Edges().Select(e => e.AsShape()))
            {
                if (!all.Any(a => a.IsSame(edge)))
                {
                    all.Add(edge);
                }

                if (seams.Any(seam => seam.IsSame(edge)))
                {
                    continue;
                }

                var k = found.FindIndex(x => x.Edge.IsSame(edge));
                var onOuter = outer.Any(o => o.IsSame(edge));
                if (k < 0)
                {
                    found.Add((edge, [i], onOuter));
                }
                else
                {
                    found[k].Faces.Add(i);
                    found[k] = found[k] with { Outer = found[k].Outer || onOuter };
                }
            }
        }

        if (loop == EdgeLoop.All)
        {
            return all;
        }

        // The regions: faces joined by an edge between them.
        var region = Enumerable.Range(0, faces.Count).ToArray();
        int Root(int i) => region[i] == i ? i : region[i] = Root(region[i]);
        foreach (var (_, of, _) in found.Where(x => x.Faces.Count > 1))
        {
            foreach (var other in of.Skip(1))
            {
                region[Root(other)] = Root(of[0]);
            }
        }

        // The boundary, in loops: edges that meet end to end.
        var boundary = found.Where(x => x.Faces.Count == 1).ToList();
        var ends = boundary.Select(x => EndsOf(x.Edge)).ToList();
        var loops = Enumerable.Range(0, boundary.Count).ToArray();
        int Loop(int i) => loops[i] == i ? i : loops[i] = Loop(loops[i]);
        for (var i = 0; i < boundary.Count; i++)
        {
            for (var j = i + 1; j < boundary.Count; j++)
            {
                if (ends[i].Any(p => ends[j].Any(q => Apart(p, q) <= Meet)))
                {
                    loops[Loop(j)] = Loop(i);
                }
            }
        }

        var grouped = Enumerable.Range(0, boundary.Count).GroupBy(Loop).Select(g =>
        {
            var members = g.ToList();
            var box = Extent.Round(members.Select(i => boundary[i].Edge.Bounds()));
            return (Edges: members.Select(i => boundary[i].Edge).ToList(), Region: Root(boundary[members[0]].Faces[0]), Outer: members.Any(i => boundary[i].Outer), Box: box);
        }).ToList();

        bool Inside(Extent a, Extent b) =>
            Enumerable.Range(0, 3).All(i => a.Centre[i] - a.Size[i] / 2 >= b.Centre[i] - b.Size[i] / 2 - Meet && a.Centre[i] + a.Size[i] / 2 <= b.Centre[i] + b.Size[i] / 2 + Meet) &&
            Length(a.Size) < Length(b.Size) - Meet;
        var outside = grouped.Where(l => l.Outer && !grouped.Any(o => o.Outer && o.Region == l.Region && Inside(l.Box, o.Box))).ToList();
        return [.. (loop == EdgeLoop.Outer ? outside : grouped.Except(outside)).SelectMany(l => l.Edges)];
    }

    private static Point3D[] EndsOf(Shape edge)
    {
        try
        {
            var e = edge.As<Edge>();
            return [e.PositionAt(0), e.PositionAt(1)];
        }
        catch (Exception x) when (x is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return [];
        }
    }

    private static double Apart(Point3D p, Point3D q) => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y) + (p.Z - q.Z) * (p.Z - q.Z));

    private static double Length(double[] v) => Math.Sqrt(v.Sum(x => x * x));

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

            /// <summary>The edges so far that are round some faces taken together: all of their edges.</summary>
            private static ShapeList<Edge> EdgesOf(ShapeList<Edge> edges, ShapeList<Face> faces) => Round(edges, Region(faces, null));

            /// <summary>The edges so far on the outside boundary of the region the faces make together.</summary>
            private static ShapeList<Edge> OuterEdgesOf(ShapeList<Edge> edges, ShapeList<Face> faces) => Round(edges, Region(faces, true));

            /// <summary>The edges so far round the openings in the region the faces make together.</summary>
            private static ShapeList<Edge> HoleEdgesOf(ShapeList<Edge> edges, ShapeList<Face> faces) => Round(edges, Region(faces, false));

            private static ShapeList<Edge> Round(ShapeList<Edge> edges, System.Collections.Generic.List<Edge> round) =>
                new(edges.Where(e => round.Any(x => x.IsSame(e))));

            // All the faces' edges (outer null); or the region's boundary (each edge of one face only, seams not counted),
            // in loops meeting end to end: a loop with no edge of a face's outer wire, or whose box lies inside a larger
            // one's of the same region, is an opening; the rest are the outside.
            private static System.Collections.Generic.List<Edge> Region(ShapeList<Face> faces, bool? outer)
            {
                var list = faces.ToList();
                var seams = list.SelectMany(f => f.Seams).ToList();
                var all = new System.Collections.Generic.List<Edge>();
                var found = new System.Collections.Generic.List<(Edge Edge, System.Collections.Generic.List<int> Faces, bool Outer)>();
                for (var i = 0; i < list.Count; i++)
                {
                    var own = list[i].OuterWire().Edges();
                    foreach (var edge in list[i].Edges())
                    {
                        if (!all.Any(a => a.IsSame(edge))) all.Add(edge);
                        if (seams.Any(s => s.IsSame(edge))) continue;
                        var k = found.FindIndex(x => x.Edge.IsSame(edge));
                        var onOuter = own.Any(o => o.IsSame(edge));
                        if (k < 0) found.Add((edge, new System.Collections.Generic.List<int> { i }, onOuter));
                        else { found[k].Faces.Add(i); found[k] = (found[k].Edge, found[k].Faces, found[k].Outer || onOuter); }
                    }
                }

                if (outer is null) return all;
                var region = Enumerable.Range(0, list.Count).ToArray();
                int Root(int i) => region[i] == i ? i : region[i] = Root(region[i]);
                foreach (var x in found.Where(x => x.Faces.Count > 1)) foreach (var other in x.Faces.Skip(1)) region[Root(other)] = Root(x.Faces[0]);
                var boundary = found.Where(x => x.Faces.Count == 1).ToList();
                var loops = Enumerable.Range(0, boundary.Count).ToArray();
                int Loop(int i) => loops[i] == i ? i : loops[i] = Loop(loops[i]);
                static double Apart(Point3D p, Point3D q) => Math.Sqrt(Math.Pow(p.X - q.X, 2) + Math.Pow(p.Y - q.Y, 2) + Math.Pow(p.Z - q.Z, 2));
                for (var i = 0; i < boundary.Count; i++)
                    for (var j = i + 1; j < boundary.Count; j++)
                        if (new[] { boundary[i].Edge.PositionAt(0), boundary[i].Edge.PositionAt(1) }.Any(p => new[] { boundary[j].Edge.PositionAt(0), boundary[j].Edge.PositionAt(1) }.Any(q => Apart(p, q) <= 1e-6)))
                            loops[Loop(j)] = Loop(i);
                var grouped = Enumerable.Range(0, boundary.Count).GroupBy(Loop).Select(g =>
                {
                    var members = g.Select(i => boundary[i]).ToList();
                    var min = new[] { members.Min(m => m.Edge.Bounds().Min.X), members.Min(m => m.Edge.Bounds().Min.Y), members.Min(m => m.Edge.Bounds().Min.Z) };
                    var max = new[] { members.Max(m => m.Edge.Bounds().Max.X), members.Max(m => m.Edge.Bounds().Max.Y), members.Max(m => m.Edge.Bounds().Max.Z) };
                    return (Edges: members.Select(m => m.Edge).ToList(), Region: Root(members[0].Faces[0]), Outer: members.Any(m => m.Outer), Min: min, Max: max);
                }).ToList();
                static double Diagonal(double[] min, double[] max) => Math.Sqrt(Enumerable.Range(0, 3).Sum(i => Math.Pow(max[i] - min[i], 2)));
                var outside = grouped.Where(l => l.Outer && !grouped.Any(o => o.Outer && o.Region == l.Region &&
                    Enumerable.Range(0, 3).All(i => l.Min[i] >= o.Min[i] - 1e-6 && l.Max[i] <= o.Max[i] + 1e-6) && Diagonal(l.Min, l.Max) < Diagonal(o.Min, o.Max) - 1e-6)).ToList();
                return (outer.Value ? outside : grouped.Except(outside)).SelectMany(l => l.Edges).ToList();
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
