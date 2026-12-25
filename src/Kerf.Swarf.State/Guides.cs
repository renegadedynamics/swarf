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
            !(result is CurveValue or JointFrameValue || result is VectorValue && BuiltIn.IsPoint(n.Operation)))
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
        // a selection may come in after the point that was taken from it.
        if (!Marks.TryGetValue(result, out var kept) || !ReferenceEquals(kept.Along, along) || !ReferenceEquals(kept.On, shown))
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

        if (result is VectorValue at)
        {
            parts.Add((Shape)(Placement.Translation(at.ToVector()) * (Part)new Sphere(5 * thin)).Shape);
        }

        return new Part(parts);
    }

    /// <summary>What a joint's mark says: the line it moves along or turns about and the way that is positive; where its values are counted from; where the
    /// part is; and how far it may go. The view gives each a colour of its own.</summary>
    public enum JointSays { Axis, Zero, Value, Limit }

    /// <summary>One of a joint's marks: its solid, drawn through the parts.</summary>
    public sealed record JointMark(JointSays Says, Part Part);

    /// <summary>Words at a joint's marks: what is there. <paramref name="Input"/> is the value it is of, for one a handle may say already.</summary>
    public sealed record JointNote(JointSays Says, Point3D At, string Text, string? Input = null);

    /// <summary>A joint's marks and the words at them.</summary>
    public sealed record JointMarks(IReadOnlyList<JointMark> Marks, IReadOnlyList<JointNote> Notes);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Value, Tuple<double, double, NumberUnit, JointMarks?>> Joined = [];

    /// <summary>
    /// A joint, marked where its two parts are, as large as its handles: its axis, an arrow the way that is positive, nought, the value, and each limit. Null
    /// where the node isn't a joint, or its parts have no places.
    /// </summary>
    public static JointMarks? Joint(AppState s, NodeId node)
    {
        if (s.Graph.Find(node)?.Node is not { } n || s.ResultOf(node) is not JointValue joint || Handles.JointSize(s, n) is not { Number: var size })
        {
            return null;
        }

        var (unit, side) = (s.Graph.Settings.Length, Handles.JointSide(s, n));
        if (!Joined.TryGetValue(joint, out var kept) || kept.Item1 != size || kept.Item2 != side || kept.Item3 != unit)
        {
            JointMarks? made = null;
            Safely(() =>
            {
                made = JointMarking(joint, size, side, s.Graph.Settings);
                return null;
            });
            kept = new(size, side, unit, made);
            Joined.AddOrUpdate(joint, kept);
        }

        return kept.Item4;
    }

    // Drawn at a size of its own: a turn on the ring its handle is (GripsOf.JointFigure), a slide along its axis.
    private static JointMarks JointMarking(JointValue joint, double size, double side, Settings settings)
    {
        static Vector3D V(Direction3D d) => new(d.X, d.Y, d.Z);
        static Vector3D Turned(Vector3D v, Vector3D axis, double degrees)
        {
            var (x, y, z) = RigidTransform.Rotation((0, 0, 0), (axis.X, axis.Y, axis.Z), degrees).Apply((v.X, v.Y, v.Z));
            return new(x, y, z);
        }

        var thin = Math.Max(1e-3, size / 90);
        var head = 9 * thin;
        var solids = new Dictionary<JointSays, List<Shape>>();
        var notes = new List<JointNote>();
        var (held, moved) = ((joint.Against.Place * Placement.FromFrame(joint.Held)).Frame, joint.Move.Shown);
        var (z, x, y) = (V(held.ZDirection), V(held.XDirection), V(held.YDirection));
        var o = held.Origin;
        double Of(string input) => joint.Figures.FirstOrDefault(f => f.Input == input)?.Figure ?? 0;
        // "least 0 mm" says where nought is too, and the two labels would lie on each other.
        static bool LimitAtZero(JointFigure f) => f.Least is { } l && Math.Abs(l) < 1e-9 || f.Most is { } m && Math.Abs(m) < 1e-9;

        string Said(JointFigure f, double figure) => settings.Show((f with { Figure = figure }).Value);

        void Add(JointSays says, Part part)
        {
            if (!solids.TryGetValue(says, out var list))
            {
                solids[says] = list = [];
            }

            list.AddRange(part.Solids().Select(p => (Shape)p));
        }

        void Rod(JointSays says, Point3D from, Vector3D way, double length, double thick = 1)
        {
            if (length > 1e-9)
            {
                Add(says, Placement.FromFrame(Frame3D.At(from + way * (length / 2), zDirection: way)) * (Part)new Cylinder(thick * thin, length));
            }
        }

        void Head(JointSays says, Point3D tip, Vector3D way) => Add(says, Placement.FromFrame(Frame3D.At(tip + way * (-head / 2), zDirection: way)) * (Part)new Cone(3.5 * thin, 0, head));

        // Along a circle, from one angle to another, in short straight pieces.
        void Arc(JointSays says, Point3D centre, Vector3D from, Vector3D axis, double radius, double start, double end, double thick = 1)
        {
            var steps = Math.Clamp((int)Math.Ceiling(Math.Abs(end - start) / 7.5), 1, 48);
            for (var k = 0; k < steps; k++)
            {
                var (a, b) = (centre + Turned(from, axis, start + (end - start) * k / steps) * radius, centre + Turned(from, axis, start + (end - start) * (k + 1) / steps) * radius);
                var way = b - a;
                var length = Math.Sqrt(way.Dot(way));
                Rod(says, a, way * (1 / length), length, thick);
            }
        }

        var turns = joint.Figures.FirstOrDefault(f => f.Input == "angle");
        // Where it turns: on a plane, wherever it has slid to.
        var pivot = turns is null ? o : moved.Origin;
        if (joint.Type is Joints.Rigid)
        {
            Rod(JointSays.Axis, o, z, size);
            Head(JointSays.Axis, o + z * size, z);
        }
        else if (joint.Type is Joints.Revolute)
        {
            Rod(JointSays.Axis, o + z * -size, z, 2 * size);
            notes.Add(new(JointSays.Axis, o + z * (1.12 * size), "axis"));
        }

        if (turns is { } angle)
        {
            if (joint.Type is Joints.Planar)
            {
                Rod(JointSays.Axis, pivot + z * (-0.5 * size), z, size);
            }

            // On the side of the axis the part is on (GripsOf.JointSide), so the pointer lies along it: at a hinge, on the lid.
            var pointer = Turned(V(moved.XDirection), z, side);
            var zero = Turned(pointer, z, -angle.Figure);
            Rod(JointSays.Zero, pivot, zero, size);
            if (!LimitAtZero(angle))
            {
                notes.Add(new(JointSays.Zero, pivot + zero * (1.14 * size), Said(angle, 0)));
            }


            // Which way is positive: a short arrow round from nought, inside the ring, so that the arc to the value never lies on it.
            Arc(JointSays.Axis, pivot, zero, z, 0.62 * size, 6, 34);
            var end = Turned(zero, z, 34);
            Head(JointSays.Axis, pivot + end * (0.62 * size) + z.Cross(end) * head, z.Cross(end));
            notes.Add(new(JointSays.Axis, pivot + Turned(zero, z, 20) * (0.8 * size), "+"));

            if (Math.Abs(angle.Figure) > 1e-6)
            {
                Rod(JointSays.Value, pivot, pointer, size, 1.6);
                Arc(JointSays.Value, pivot, zero, z, 0.4 * size, 0, Math.Clamp(angle.Figure, -360, 360), 1.6);
            }

            notes.Add(new(JointSays.Value, pivot + pointer * (1.3 * size), Said(angle, angle.Figure), angle.Input));
            foreach (var (limit, word) in new[] { (angle.Least, "least"), (angle.Most, "most") })
            {
                if (limit is { } at)
                {
                    var way = Turned(zero, z, at);
                    Rod(JointSays.Limit, pivot + way * (0.8 * size), way, 0.4 * size, 1.6);
                    notes.Add(new(JointSays.Limit, pivot + way * (1.34 * size), $"{word} {Said(angle, at)}"));
                }
            }
        }

        foreach (var (input, way, from, across) in new[] { ("along", z, o, x), ("across-x", x, o + y * Of("across-y"), z), ("across-y", y, o + x * Of("across-x"), z) })
        {
            if (joint.Figures.FirstOrDefault(f => f.Input == input) is not { } slide)
            {
                continue;
            }

            // Long enough for the value and the limits, and an arrow's length past them the way that is positive: past the
            // handle's label too, and on a joint that slides flat past the label of the angle's nought, which lies on X.
            var ends = new[] { 0, slide.Figure, slide.Least ?? 0, slide.Most ?? 0 };
            var (low, high) = (ends.Min() - 0.25 * size, Math.Max(ends.Max() + 0.5 * size, slide.Figure + (joint.Type is Joints.Planar ? 1.4 : 0.95) * size));
            Rod(JointSays.Axis, from + way * low, way, high - low);
            Head(JointSays.Axis, from + way * high, way);
            notes.Add(new(JointSays.Axis, from + way * (high + 0.12 * size), "+"));
            Tick(JointSays.Zero, 0, 0.5, LimitAtZero(slide) ? null : Said(slide, 0));
            if (Math.Abs(slide.Figure) > 1e-6)
            {
                Rod(JointSays.Value, slide.Figure > 0 ? from : from + way * slide.Figure, way, Math.Abs(slide.Figure), 1.8);
            }

            notes.Add(new(JointSays.Value, from + way * slide.Figure + across * (-0.3 * size), Said(slide, slide.Figure), slide.Input));
            foreach (var (limit, word) in new[] { (slide.Least, "least"), (slide.Most, "most") })
            {
                if (limit is { } at)
                {
                    Tick(JointSays.Limit, at, 0.7, $"{word} {Said(slide, at)}");
                }
            }

            void Tick(JointSays says, double at, double length, string? text)
            {
                Rod(says, from + way * at + across * (-length / 2 * size), across, length * size, 1.6);
                if (text is not null)
                {
                    notes.Add(new(says, from + way * at + across * ((length / 2 + 0.14) * size), text));
                }
            }
        }

        if (joint.Type == Joints.Ball)
        {
            // The way it points at nought and the way it points now, and the cone it may tip within; each turn's own ring is its handle's.
            Add(JointSays.Axis, Placement.Translation(new Vector3D(o.X, o.Y, o.Z)) * (Part)new Sphere(4 * thin));
            var tip = Turned(Turned(Turned(z, x, Of("turn-x")), y, Of("turn-y")), z, Of("turn-z"));
            Rod(JointSays.Zero, o, z, size);
            notes.Add(new(JointSays.Zero, o + z * (1.14 * size), "0"));
            Rod(JointSays.Value, o, tip, size, 1.6);
            Head(JointSays.Value, o + tip * size, tip);
            foreach (var (figure, axis, name) in new[] { ("turn-x", x, "X"), ("turn-y", y, "Y"), ("turn-z", z, "Z") })
            {
                var f = joint.Figures.First(g => g.Input == figure);
                Rod(JointSays.Axis, o, axis, 0.45 * size);
                Head(JointSays.Axis, o + axis * (0.45 * size), axis);
                notes.Add(new(JointSays.Value, o + axis * (0.62 * size), $"{f.Name} {Said(f, f.Figure)}", f.Input));
            }

            if (joint.TiltMost is { } most)
            {
                var (up, radius) = (size * Math.Cos(most * Math.PI / 180), size * Math.Sin(most * Math.PI / 180));
                if (radius > thin)
                {
                    Arc(JointSays.Limit, o + z * up, x, z, radius, 0, 360, 1.3);
                }

                notes.Add(new(JointSays.Limit, o + z * up - (x + y) * (0.7 * radius + 0.2 * size), $"tilt at most {settings.Show(new NumberValue(most, Dimension.Angle))}"));
            }
        }

        return new([.. solids.Select(p => new JointMark(p.Key, new Part(p.Value)))], notes);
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
                return Kerf.Modeling.Operations.Sweep(tube, path, new Kerf.Modeling.ModelSweepOptions { Corners = SweepCorners.Round, Tolerance = NearSweep.Nearness }).TryGetValue(out var swept)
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
