using Kerf.Construction;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.State;

/// <summary>
/// What a selected Mirror or pattern is about, drawn in the view while it is selected (the roadmap's feature depth:
/// "what was picked is drawn"): its plane as a thin translucent sheet across the result, its axis or direction as a thin
/// rod through it, its path as a thin tube along it, ghosted as a Boolean's tool is. Worked out from the node's own
/// arguments as the evaluator gave them, so it is the plane, axis or path the node used, never a guess; where it can't
/// be (the node failed, an input isn't worked out yet), nothing is drawn, and the node's own error or the inspector says
/// why. Made once for each result, as a result never changes.
/// </summary>
public static class Guides
{
    private sealed class Made(Part? part)
    {
        public Part? Part { get; } = part;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Value, Made> Kept = [];

    /// <summary>The guide of the node, a solid to ghost; null where it has none, or it can't be told.</summary>
    public static Part? For(AppState s, NodeId node)
    {
        if (s.Graph.Find(node)?.Node is not { } n || n.Operation is not ("op.mirror" or "op.split" or "op.pattern-circle" or "op.pattern-line" or "op.pattern-path") ||
            s.ResultOf(node) is not { } result || (result switch { PartValue p => (ModelShape)p.Part, SurfaceValue f => f.Shown, _ => null }) is not { } made)
        {
            return null;
        }

        return Kept.GetValue(result, _ => new Made(Safely(() => Make(s, n, made)))).Part;
    }

    /// <summary>
    /// The mark of a node that gives a point taken from geometry, a joint's frame (its place, the way it points and its X), or a curve: nothing of a point is a shape the view could
    /// draw, and a curve looks the same whichever way it runs. A small ball at the point; and an arrow at the curve's
    /// start, pointing the way it goes, which is what "half way along" and "the first" are counted from. Sized by the shape
    /// shown, so it reads at any scale. Null where the node gives neither, or hasn't run.
    /// </summary>
    public static Part? Mark(AppState s, NodeId node, ModelShape shown)
    {
        if (s.Graph.Find(node)?.Node is not { } n || s.ResultOf(node) is not { } result ||
            !(result is CurveValue or JointFrameValue or JointValue || result is VectorValue && BuiltIn.IsPoint(n.Operation)))
        {
            return null;
        }

        object? along = result switch
        {
            CurveValue made => made.Segments,
            _ => Value(s, node, n.Arguments.GetValueOrDefault("curve")) switch
            {
                CurveValue c => c.Segments,
                EdgesValue e => e.Edges,
                SketchValue k => k.Sketch,
                _ => null,
            },
        };

        // Kept for the result while its curve and the shape it is shown on are the same: the mark is sized by that shape, and
        // a selection may come in after the point that was taken from it. A joint's two parts are put together afresh each time they are shown.
        if (!Marks.TryGetValue(result, out var kept) || !ReferenceEquals(kept.Along, along) || !ReferenceEquals(kept.On, shown) && result is not JointValue)
        {
            kept = new Marked(Safely(() => Marking(n, result, along, shown)), along, shown);
            Marks.AddOrUpdate(result, kept);
        }

        return kept.Part;
    }

    private sealed record Marked(Part? Part, object? Along, ModelShape On);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Value, Marked> Marks = new();

    private static Part Marking(Node n, Value result, object? along, ModelShape shown)
    {
        var box = Boxes.Of((Shape)shown.Shape).Box;
        var (dx, dy, dz) = (box.Maximum.X - box.Minimum.X, box.Maximum.Y - box.Minimum.Y, box.Maximum.Z - box.Minimum.Z);
        // Never so small that Kerf can't make it, where what's shown is a speck.
        var thin = Math.Max(1e-3, Math.Sqrt(dx * dx + dy * dy + dz * dz) / 500);
        var reverse = result is VectorValue && Literals.Value(Given(n, "reverse") ?? new Literal(new BooleanValue(false)), Registry.Default) is BooleanValue { Boolean: true };
        var parts = new List<Shape>();
        if (along is not null)
        {
            var course = SpaceCurves.CourseOf(along, reverse);
            var (start, next) = (course.At(0), course.At(course.Length * 1e-4));
            var (h, way) = (Arrow * thin, new Vector3D(next.X - start.X, next.Y - start.Y, next.Z - start.Z));
            var unit = way * (1 / Math.Sqrt(way.X * way.X + way.Y * way.Y + way.Z * way.Z));
            var middle = new Point3D(start.X + unit.X * h / 2, start.Y + unit.Y * h / 2, start.Z + unit.Z * h / 2);
            parts.Add((Shape)(Placement.FromFrame(Frame3D.At(middle, zDirection: unit)) * (Part)new Cone(4 * thin, 0, h)).Shape);
        }

        if (result is JointFrameValue { Shown: var frame })
        {
            // The place, a long arrow the way it points, and a short one where a turn is counted from.
            var o = frame.Origin;
            parts.Add((Shape)(Placement.Translation(new Vector3D(o.X, o.Y, o.Z)) * (Part)new Sphere(5 * thin)).Shape);
            foreach (var (d, length) in new[] { (frame.ZDirection, 5 * Arrow * thin), (frame.XDirection, 2.5 * Arrow * thin) })
            {
                var to = new Vector3D(d.X, d.Y, d.Z);
                var rod = Placement.FromFrame(Frame3D.At(o + to * (length / 2), zDirection: to)) * (Part)new Cylinder(thin, length);
                parts.AddRange(WithArrow(rod, o + to * length, to, thin, head: true).Solids().Select(x => (Shape)x));
            }
        }

        if (result is JointValue joint)
        {
            parts.AddRange(JointMarks(joint, thin));
        }

        if (result is VectorValue at)
        {
            parts.Add((Shape)(Placement.Translation(at.ToVector()) * (Part)new Sphere(5 * thin)).Shape);
        }

        return new Part(parts);
    }

    // A joint, where its parts are: the axis it moves by, an arrow for where a turn is counted from on the part it is held to and a shorter one
    // on the part that moves, and from nought to each value a row of dots round the axis or a rod along it, with a tick at each limit.
    private static IEnumerable<Shape> JointMarks(JointValue joint, double thin)
    {
        static Vector3D V(Direction3D d) => new(d.X, d.Y, d.Z);
        static Vector3D Round(Vector3D v, Vector3D axis, double degrees)
        {
            var (x, y, z) = RigidTransform.Rotation((0, 0, 0), (axis.X, axis.Y, axis.Z), degrees).Apply((v.X, v.Y, v.Z));
            return new(x, y, z);
        }

        var (full, half) = (5 * Arrow * thin, 2.5 * Arrow * thin);
        var (held, moved) = ((joint.Against.Place * Placement.FromFrame(joint.Held)).Frame, joint.Move.Shown);
        var (z, x, y) = (V(held.ZDirection), V(held.XDirection), V(held.YDirection));
        Shape Ball(Point3D at, double r) => (Shape)(Placement.Translation(new Vector3D(at.X, at.Y, at.Z)) * (Part)new Sphere(r)).Shape;
        Part Rod(Point3D from, Vector3D way, double length) => Placement.FromFrame(Frame3D.At(from + way * (length / 2), zDirection: way)) * (Part)new Cylinder(thin, length);
        IEnumerable<Shape> Pointing(Point3D from, Vector3D way, double length) => WithArrow(Rod(from, way, length), from + way * length, way, thin, head: true).Solids().Select(s => (Shape)s);

        yield return Ball(held.Origin, 4 * thin);
        foreach (var s in joint.Type is Joints.Rigid or Joints.Ball ? Pointing(held.Origin, z, full) : Pointing(held.Origin + z * -full, z, 2 * full))
        {
            yield return s;
        }

        var part = V(moved.XDirection);
        foreach (var s in Pointing(moved.Origin, part, half))
        {
            yield return s;
        }

        // Where nought is: the part's X with its angle taken off. The same way as the part's, it would only thicken it.
        var angle = joint.Figures.FirstOrDefault(f => f.Input == "angle");
        var zero = Round(part, z, -(angle?.Figure ?? 0));
        foreach (var s in Pointing(moved.Origin, joint.Type == Joints.Ball ? x : zero, 1.5 * half))
        {
            yield return s;
        }

        if (angle is not null)
        {
            var turn = Math.Sign(angle.Figure) * Math.Min(Math.Abs(angle.Figure), 360);
            var dots = (int)Math.Ceiling(Math.Abs(turn) / 10);
            for (var k = 1; k <= dots; k++)
            {
                yield return Ball(moved.Origin + Round(zero, z, turn * k / dots) * half, 1.5 * thin);
            }

            foreach (var limit in new[] { angle.Least, angle.Most }.OfType<double>())
            {
                var way = Round(zero, z, limit);
                yield return (Shape)Rod(moved.Origin + way * (0.9 * half), way, 0.4 * half).Shape;
            }
        }

        foreach (var (input, way, from) in new[] { ("along", z, held.Origin), ("across-x", x, held.Origin), ("across-y", y, held.Origin + x * (joint.Figures.FirstOrDefault(f => f.Input == "across-x")?.Figure ?? 0)) })
        {
            if (joint.Figures.FirstOrDefault(f => f.Input == input) is not { } figure)
            {
                continue;
            }

            if (Math.Abs(figure.Figure) > 2 * Arrow * thin)
            {
                foreach (var s in Pointing(from, way * Math.Sign(figure.Figure), Math.Abs(figure.Figure)))
                {
                    yield return s;
                }
            }

            foreach (var limit in new[] { figure.Least, figure.Most }.OfType<double>())
            {
                var across = input == "along" ? x : z;
                yield return (Shape)Rod(from + way * limit + across * (-0.2 * half), across, 0.4 * half).Shape;
            }
        }
    }

    // A guide that Kerf refuses to build (a path it can't sweep a tube along) is left undrawn: it is only a picture of an
    // input the node has already used, and the node says anything wrong with that input itself. A bug in Kerf is said as
    // Kerf's, never passed over as no guide (Core.KerfFaults.Caught, C10).
    private static Part? Safely(Func<Part?> make)
    {
        try
        {
            return make();
        }
        catch (Exception e) when (Core.KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException or Core.Refused, out var threw))
        {
            Core.KerfFaults.Caught(e, threw, "the guide of a mirror, a split, a pattern, a point, a curve or a joint's frame, to draw it");
            return null;
        }
    }

    private static Part? Make(AppState s, Node node, ModelShape made)
    {
        // Read through the box seam (C32): a part Kerf can't bound has no size to draw a guide by, so it has none (its refusal
        // is caught above), never a sheet 2e100 wide that would move the view's framing.
        var box = Boxes.Of(made).Box;
        var (lx, ly, lz) = (box.Maximum.X - box.Minimum.X, box.Maximum.Y - box.Minimum.Y, box.Maximum.Z - box.Minimum.Z);
        // Within the result's box, so the guide never moves the view's framing or its bounds: a sheet as wide as the box
        // is along the plane's own X and Y, a rod as long as the box is along the axis.
        var thin = Math.Max(1, Math.Max(lx, Math.Max(ly, lz))) / 400;
        double Across(Direction3D d) => Math.Max(thin, Math.Abs(lx * d.X) + Math.Abs(ly * d.Y) + Math.Abs(lz * d.Z));
        var centre = box.Center;
        switch (node.Operation)
        {
            case "op.mirror" or "op.split":
            {
                if (PlaneOf(s, node.Id, Given(node, "plane")) is not { } plane)
                {
                    return null;
                }

                // The sheet across the result, centred where the result's middle drops onto the plane.
                var n = plane.ZDirection;
                var along = (centre.X - plane.Origin.X) * n.X + (centre.Y - plane.Origin.Y) * n.Y + (centre.Z - plane.Origin.Z) * n.Z;
                var at = new Point3D(centre.X - n.X * along, centre.Y - n.Y * along, centre.Z - n.Z * along);
                var sheet = Frame3D.At(at, new Vector3D(plane.XDirection.X, plane.XDirection.Y, plane.XDirection.Z), new Vector3D(n.X, n.Y, n.Z));
                return Placement.FromFrame(sheet) * (Part)new Box(Across(plane.XDirection), Across(plane.YDirection), thin);
            }

            case "op.pattern-circle" or "op.pattern-line":
            {
                var name = node.Operation == "op.pattern-circle" ? "axis" : "direction";
                if (AxisOf(s, node.Id, Given(node, name)) is not { } axis)
                {
                    return null;
                }

                // A rod along the axis, centred where the result's middle drops onto it; a direction is drawn through the
                // result's middle, as only its way counts. An arrow at its head says which way: the way the copies run (a
                // negative spacing turns it round), or the axis's tip, seen from which a positive angle turns anticlockwise.
                var d = axis.Direction;
                var through = node.Operation == "op.pattern-line" ? centre : axis.Origin;
                var t = (centre.X - through.X) * d.X + (centre.Y - through.Y) * d.Y + (centre.Z - through.Z) * d.Z;
                var at = new Point3D(through.X + d.X * t, through.Y + d.Y * t, through.Z + d.Z * t);
                var way = new Vector3D(d.X, d.Y, d.Z);
                if (node.Operation == "op.pattern-line" && Literals.Value(Given(node, "spacing") ?? new Literal(new NumberValue(1, Dimension.Length)), Registry.Default) is NumberValue { Number: < 0 })
                {
                    way = way * -1;
                }

                var length = Across(d);
                var rod = Placement.FromFrame(Frame3D.At(at, zDirection: way)) * (Part)new Cylinder(thin, length);
                return WithArrow(rod, new Point3D(at.X + way.X * length / 2, at.Y + way.Y * length / 2, at.Z + way.Z * length / 2), way, thin, head: true);
            }

            default:
            {
                if (Value(s, node.Id, node.Arguments.GetValueOrDefault("path")) is not { } given || Value(s, node.Id, Given(node, "shape")) is not PartValue { Part: var solid })
                {
                    return null;
                }

                var run = AlongAPath.PathOf(given switch
                {
                    CurveValue c => c.Segments,
                    EdgesValue e => e.Edges,
                    SketchValue k => k.Sketch,
                    _ => given,
                }, solid, Literals.Value(Given(node, "reverse") ?? new Literal(new BooleanValue(false)), Registry.Default) is BooleanValue { Boolean: true });
                var path = run.Path;
                var tube = path.PlacementAt(0, frameMode: CurveFrameMode.MinimalTwist) * (Sketch)new Circle(thin);
                // An arrow at the run's start, along the way the copies go: where a sketch's line was drawn from, or where a
                // closed path or a run of picked edges starts by its rule (AlongAPath.Started).
                return Kerf.Modeling.Operations.Sweep(tube, path, new Kerf.Modeling.ModelSweepOptions { Corners = SweepCorners.Round }).TryGetValue(out var swept)
                    ? WithArrow(swept.Shape, run.PointAt(0), run.WayAt(0), thin, head: false)
                    : null;
            }
        }
    }

    /// <summary>The arrow's length, in widths of the guide's line: long enough to read, short beside the model.</summary>
    private const double Arrow = 16;

    // A line's guide with an arrow on it: a cone pointing along the way, its tip at the point (head) or its base there (a
    // start), within the length of the line so the guide still fits the result's box.
    private static Part WithArrow(Part line, Point3D at, Vector3D way, double thin, bool head)
    {
        var (h, r) = (Arrow * thin, 4 * thin);
        var unit = way * (1 / Math.Sqrt(way.X * way.X + way.Y * way.Y + way.Z * way.Z));
        var middle = head ? -h / 2 : h / 2;
        var centre = new Point3D(at.X + unit.X * middle, at.Y + unit.Y * middle, at.Z + unit.Z * middle);
        var cone = Placement.FromFrame(Frame3D.At(centre, zDirection: unit)) * (Part)new Cone(r, 0, h);
        return new Part([line.Shape, cone.Shape]);
    }

    // An input as the node has it, its default where it leaves it out (a Mirror's YZ, a pattern's Z or X).
    private static Argument? Given(Node node, string name) =>
        node.Arguments.GetValueOrDefault(name) ?? Registry.Default.Find(node.Operation)?.Parameter(name)?.DefaultArgument;

    // An input's value as the node was given it: a node's result, or a selector's selection.
    internal static Value? Value(AppState s, NodeId node, Argument? argument) => argument switch
    {
        NodeReference r => s.ResultOf(Tree.Meant(s.Graph, node, r.Node) ?? r.Node),
        Selector selector => Selectors.Selection(s, node, selector),
        _ => null,
    };

    /// <summary>The plane a plane argument stands for now: a standard one, a face's frame, a plane node's or an inline
    /// call's (moved along its normal, midway between two faces); null where it can't be told yet.</summary>
    public static Frame3D? PlaneOf(AppState s, NodeId node, Argument? argument) => argument switch
    {
        Literal { Value: PlaneValue p } => p.Plane,
        Call c when Literals.Value(c, Registry.Default) is PlaneValue p => p.Plane,
        Call { Operation: PlaneArguments.Offset } c when PlaneOf(s, node, c.Arguments.GetValueOrDefault("plane")) is { } start &&
                                                         Literals.Value(c.Arguments.GetValueOrDefault("distance") ?? new Literal(new NumberValue(0, Dimension.Length)), Registry.Default) is NumberValue d =>
            start.Offset(d.Number),
        Call { Operation: "plane.between" } c when Value(s, node, c.Arguments.GetValueOrDefault("faces")) is FacesValue f =>
            (Planes.PlaneBetween(f.Faces, "Faces") as PlaneValue)?.Plane,
        _ => Value(s, node, argument) switch
        {
            PlaneValue p => p.Plane,
            FacesValue f => (Planes.PlaneOf(f.Faces, "Plane") as PlaneValue)?.Plane,
            _ => null,
        },
    };

    /// <summary>The axis an axis argument stands for now (<see cref="PlaneArguments.Derived"/>, and a standard one).</summary>
    public static Axis3D? AxisOf(AppState s, NodeId node, Argument? argument) => argument switch
    {
        Literal { Value: AxisValue a } => a.Axis,
        // An inline call of fixed values (Z through a point, an axis along a direction) is worked out as it stands.
        Call c when Literals.Value(c, Registry.Default) is AxisValue a => a.Axis,
        Call { Operation: PlaneArguments.AxisThrough } c when AxisOf(s, node, c.Arguments.GetValueOrDefault("axis")) is { } inner &&
                                                            Literals.Value(c.Arguments.GetValueOrDefault("point") ?? Literals.Vector(0, 0, 0), Registry.Default) is VectorValue p =>
            inner.WithOrigin(new Point3D(p.X, p.Y, p.Z)),
        _ => PlaneArguments.Derived(s, node, argument),
    };
}
