using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Planes and axes as values (D10 of docs/format-4.md): a face's frame, the one rule by which a flat face stands for a
/// plane; what a face or an edge given where a plane or an axis goes is converted to; and how planes and axes read. The
/// C# export writes the same rule as <see cref="ExportedCode"/>, beside it here so the two are changed together; the
/// export tests run it over every kept file and compare.
/// </summary>
public static class Planes
{
    /// <summary>The cosine of 45°: a face whose normal is within 45° of the model's Z, either way, is nearer flat than
    /// upright.</summary>
    public static readonly double Flat = Math.Sqrt(0.5);

    /// <summary>
    /// How near a figure must be to a knife-edge to be taken as on it: a 45° face (an ordinary chamfer) has |n · Z| equal
    /// to cos 45° only to the last bit, and which side of an exact test it fell would depend on the chamfer's size; an
    /// edge's direction across Z is nought only to rounding. Far below anything a maker draws, far above rounding.
    /// </summary>
    public const double Hair = 1e-9;

    /// <summary>
    /// A flat face's frame (D10), the plane Swarf gives Kerf wherever a face stands for one, never Kerf's own
    /// <c>new Plane(face)</c>, which chooses another: its normal is the face's, out of the solid; its origin the model's
    /// origin dropped onto the plane. A face nearer flat than upright (|n · Z| ≥ cos 45°) has X the model's X dropped onto
    /// the plane, and Y = n × X; any other has Y the model's Z dropped onto the plane, and X = Y × n. So a box's top,
    /// front and right faces give XY, XZ and YZ moved along their normals, every side face stands upright, and resizing
    /// a face moves nothing: only moving its plane does. There is no knife-edge at a level or an upright face; the frame
    /// can only change rule where a face crosses 45°, and a face at 45° itself, within a <see cref="Hair"/>, is nearer
    /// flat, so a chamfer's frame never turns with its size. Null for a face that isn't flat.
    /// </summary>
    public static Frame3D? FrameOf(Face face)
    {
        if (!face.TryGetPlane(out _))
        {
            return null;
        }

        var n = face.NormalAt(); // with the face's orientation: out of the solid
        var p = face.PositionAt(0.5, 0.5); // any point of the plane will do: only the plane is used
        return Frame(n.X, n.Y, n.Z, p.X, p.Y, p.Z);
    }

    /// <summary>The frame of the plane through a point with a normal, by <see cref="FrameOf"/>'s rule. The exported
    /// helper does the same sums in the same order, so the C# gives the same plane.</summary>
    public static Frame3D Frame(double nx, double ny, double nz, double px, double py, double pz)
    {
        var length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        (nx, ny, nz) = (nx / length, ny / length, nz / length);
        // The model's origin dropped onto the plane: along the normal, as far as the plane is from it.
        var d = nx * px + ny * py + nz * pz;
        // The X by the one rule (a face nearer flat than upright takes the model's X dropped onto it, any other stands up),
        // which the exported check of a remembered face's frame runs too (Expectation, C9).
        var (xx, xy, xz) = Selection.Expectation.FrameXOf(nx, ny, nz);
        return Frame3D.At(new Point3D(nx * d, ny * d, nz * d), new Vector3D(xx, xy, xz), new Vector3D(nx, ny, nz));
    }

    // ----- Conversions: where a plane goes, one flat face; where an axis goes, one straight edge or one face.

    /// <summary>Whether a value of one kind is converted where another is wanted (D10): faces to a plane; edges or
    /// faces to an axis. As a group is converted to its shape, by the evaluator.</summary>
    public static bool Converts(ValueKind from, ValueKind to) =>
        to == ValueKind.Plane && from == ValueKind.Faces || to == ValueKind.Axis && from is ValueKind.Edges or ValueKind.Faces;

    /// <summary>
    /// A value given for a parameter as the parameter takes it: a selection of one flat face as its plane (its frame), of
    /// one straight edge or one face (round or flat) as its axis. Anything else is an error saying what was given and what is
    /// wanted. An axis so given is refused as well, once it is known to be one: nothing says which way along it is meant, which
    /// Axis of an edge and Axis of a face say (<see cref="KeptWays"/>). A value that needs no conversion is given back. The selection's warnings go with it, so a changed
    /// selection still warns where it is used.
    /// </summary>
    /// <param name="eitherWay">Whether an axis is wanted for its line alone, either way along it (a ParallelTo step's).</param>
    public static Value Convert(Value value, Parameter parameter, bool eitherWay = false)
    {
        var converted = (parameter.Kind, value) switch
        {
            // Faces to cut along (Parameter.TakesFaces) stay faces, but for one flat face, which is its plane everywhere.
            (ValueKind.Plane, FacesValue f) when parameter.TakesFaces && f.Count > 0 && !(f.Count == 1 && FrameOf(f.Faces[0]) is not null) => null,
            (ValueKind.Plane, FacesValue f) => PlaneOf(f.Faces, parameter.DisplayName),
            (ValueKind.Axis, EdgesValue e) => AxisOfEdges(e.Edges, parameter.DisplayName, eitherWay ? KeptWays.Either : null),
            (ValueKind.Axis, FacesValue f) => AxisOfFaces(f.Faces, parameter.DisplayName, eitherWay ? KeptWays.Either : null),
            _ => null,
        };
        return converted is null ? value : converted is ErrorValue error ? error with { Input = parameter.Name } : converted with { Warnings = value.Warnings };
    }

    /// <summary>One flat face's frame, or an error naming what was given.</summary>
    public static Value PlaneOf(ShapeList<Face> faces, string input)
    {
        if (faces.Count != 1)
        {
            return new ErrorValue("swarf.not-a-plane", $"{input} takes a plane, or one flat face; it was given {Count(faces.Count, "face")}.")
            {
                Try = "Pick one flat face, or choose a standard plane (XY, XZ or YZ).",
            };
        }

        return FrameOf(faces[0]) is { } frame
            ? new PlaneValue(frame)
            : new ErrorValue("swarf.not-a-plane", $"{input} takes a plane, or one flat face; it was given {Type(faces[0])} face, which isn't flat.")
            {
                Try = "Pick a flat face, or choose a standard plane (XY, XZ or YZ).",
            };
    }

    /// <summary>One straight edge's axis, pointing the way kept for it (<see cref="KeptWays"/>), or an error naming what was given.</summary>
    public static Value AxisOfEdges(ShapeList<Edge> edges, string input, string? points)
    {
        if (edges.Count != 1)
        {
            return NotAnAxis(input, Count(edges.Count, "edge"));
        }

        return edges[0].GeometryKind == GeometryKind.Line
            ? Kept(Axis3D.Of(edges[0]), points, "The edge")
            : NotAnAxis(input, $"{Type(edges[0])} edge, which isn't straight");
    }

    /// <summary>
    /// One cylinder's or cone's axis, or one flat face's normal (the line square to it through its centre: a face's
    /// normal is a direction, and the axis a disc's top turns about), or an error naming what was given. Pointing the way kept
    /// for it as every axis from geometry does, so the faces either side of a plate give the same line the same way.
    /// </summary>
    public static Value AxisOfFaces(ShapeList<Face> faces, string input, string? points)
    {
        if (faces.Count != 1)
        {
            return NotAnAxis(input, Count(faces.Count, "face"));
        }

        if (faces[0].GeometryKind is GeometryKind.Cylinder or GeometryKind.Cone && faces[0].AxisOfRotation is { } axis)
        {
            return Kept(axis, points, "The round face's axis");
        }

        return faces[0].TryGetPlane(out _)
            ? Kept(Axis3D.Through(faces[0].Center(), faces[0].NormalAt()), points, "The line square to the flat face")
            : NotAnAxis(input, $"{Type(faces[0])} face, which has no one axis");
    }

    private static Value Kept(Axis3D line, string? points, string what)
    {
        try
        {
            return new AxisValue(KeptWays.Of(line, points, what));
        }
        catch (Refused refused)
        {
            return new ErrorValue(refused.Code, refused.Said) { Try = refused.Try };
        }
    }

    /// <summary>The way an axis from a selection is given when it is picked (<see cref="KeptWays.Picked"/>); null where the
    /// selection is no one axis, which is refused by what it is.</summary>
    public static string? PickedWay(Value? selection)
    {
        var line = selection switch
        {
            EdgesValue { Edges: [{ GeometryKind: GeometryKind.Line } edge] } => Axis3D.Of(edge),
            FacesValue { Faces: [{ GeometryKind: GeometryKind.Cylinder or GeometryKind.Cone, AxisOfRotation: { } axis }] } => axis,
            FacesValue { Faces: [var flat] } when flat.TryGetPlane(out _) => Axis3D.Through(flat.Center(), flat.NormalAt()),
            _ => (Axis3D?)null,
        };
        return line is { Direction: var d } ? KeptWays.Picked(new Vector3D(d.X, d.Y, d.Z)) : null;
    }

    /// <summary>
    /// The plane midway between two flat faces that are parallel (a plate's top and bottom, a slot's two sides): what a
    /// maker mirrors about to make a part symmetric. It faces as the first face does, by the face's frame rule (D10), its
    /// origin the model's dropped onto it. Anything else is an error saying what was given: not two faces, one not flat
    /// (<c>swarf.not-a-plane</c>), or two that aren't parallel (<see cref="FacesNotParallel"/>), never a plane guessed.
    /// </summary>
    public static Value PlaneBetween(ShapeList<Face> faces, string input)
    {
        if (faces.Count != 2)
        {
            return new ErrorValue("swarf.not-a-plane", $"{input} takes two flat faces, for the plane midway between them; it was given {Count(faces.Count, "face")}.")
            {
                Try = "Pick two flat faces that are parallel, such as a plate's top and bottom.",
            };
        }

        var (first, second) = (FrameOf(faces[0]), FrameOf(faces[1]));
        if (first is not { } a || second is not { } b)
        {
            return new ErrorValue("swarf.not-a-plane", $"{input} takes two flat faces; it was given {Type(first is null ? faces[0] : faces[1])} face, which isn't flat.")
            {
                Try = "Pick two flat faces that are parallel, such as a plate's top and bottom.",
            };
        }

        var (n, m) = (a.ZDirection, b.ZDirection);
        var angle = Math.Acos(Math.Clamp(Math.Abs(Dot(n, m)), 0, 1)) * 180 / Math.PI;
        if (angle > ParallelWithin)
        {
            return new ErrorValue(FacesNotParallel, $"The two faces aren't parallel: they are {NumberValue.Format(Math.Round(angle, 2))}° apart, so no one plane lies midway between them.")
            {
                Try = "Pick two faces that are parallel, such as a plate's top and bottom or a slot's two sides. For a plane at a slant, give one face and move it along its normal.",
            };
        }

        // Each frame's origin is on its own plane: midway is half the gap between them along the first's normal.
        var gap = (b.Origin.X - a.Origin.X) * n.X + (b.Origin.Y - a.Origin.Y) * n.Y + (b.Origin.Z - a.Origin.Z) * n.Z;
        var p = a.Origin;
        return new PlaneValue(Frame(n.X, n.Y, n.Z, p.X + n.X * gap / 2, p.Y + n.Y * gap / 2, p.Z + n.Z * gap / 2));
    }

    /// <summary>The error of two faces given for a plane between them that aren't parallel.</summary>
    public const string FacesNotParallel = "swarf.faces-not-parallel";

    /// <summary>How far apart two faces' normals may be, in degrees, and still be taken as parallel: far below anything a
    /// maker draws, far above rounding.</summary>
    public const double ParallelWithin = 1e-6;

    /// <summary>Which way a derived axis points, in words: "pointing up (+Z)",
    /// "pointing along +X", or "pointing upward, along (0.6, 0, 0.8)".</summary>
    public static string Pointing(Axis3D axis)
    {
        var d = axis.Direction;
        static bool Is(Direction3D d, double x, double y, double z) => Math.Abs(d.X - x) < Hair && Math.Abs(d.Y - y) < Hair && Math.Abs(d.Z - z) < Hair;
        return Is(d, 0, 0, 1) ? "pointing up (+Z)"
            : Is(d, 0, 0, -1) ? "pointing down (−Z)"
            : Is(d, 1, 0, 0) ? "pointing along +X"
            : Is(d, -1, 0, 0) ? "pointing along −X"
            : Is(d, 0, 1, 0) ? "pointing along +Y"
            : Is(d, 0, -1, 0) ? "pointing along −Y"
            : $"pointing {(d.Z > Hair ? "upward" : d.Z < -Hair ? "downward" : "level")}, along {Direction(d.X, d.Y, d.Z)}";
    }

    // ----- An axis to turn a sketch about

    /// <summary>
    /// The standard axes (X, Y, Z through the origin) that lie in a plane, the plane's own Y first, then its X: what a
    /// sketch on it can be turned about. None for a plane off the origin, or one at a slant.
    /// </summary>
    public static IReadOnlyList<string> StandardAxesIn(Frame3D plane) =>
        [.. AxisValue.Standard.Where(s => InPlane(s.Axis, plane))
                              .OrderByDescending(s => Math.Abs(Dot(s.Axis.Direction, plane.YDirection)))
                              .Select(s => s.Key)];

    /// <summary>Whether an axis lies in a plane: along it, and through it.</summary>
    public static bool InPlane(Axis3D axis, Frame3D plane)
    {
        var (p, o, n) = (axis.Origin, plane.Origin, plane.ZDirection);
        return Math.Abs(Dot(axis.Direction, n)) < Hair && Math.Abs((p.X - o.X) * n.X + (p.Y - o.Y) * n.Y + (p.Z - o.Z) * n.Z) < 1e-6;
    }

    /// <summary>
    /// Whether an axis is square to a sketch's plane, so that turning the sketch about it only turns it within its plane
    /// and makes no solid (a circle on XY about Z). Unknown, where the sketch's plane isn't known: false.
    /// </summary>
    public static bool SquareTo(Axis3D axis, SketchValue sketch) =>
        sketch.Frame is { ZDirection: var n } && Math.Abs(Math.Abs(Dot(axis.Direction, n)) - 1) < Hair;

    /// <summary>
    /// Whether a sketch's faces cross an axis in its plane, so that turning them about it would pass the shape through
    /// itself: a shape can only be turned about an axis it lies to one side of. Judged on the faces alone (a point or an
    /// open curve beside them is never turned), each by its extent across the axis in the plane; touching the axis is
    /// fine. False for an axis not in the plane, or a sketch whose plane isn't known.
    /// </summary>
    public static bool Crosses(Axis3D axis, SketchValue sketch) => Across(axis, sketch).Any(x => x.Min < -Touching && x.Max > Touching);

    /// <summary>
    /// Whether a sketch has faces on both sides of an axis in its plane (each to one side, but not all the same side): turned
    /// more than half a turn, they sweep through each other. False for an axis not in the plane, or a plane not known.
    /// </summary>
    public static bool BothSides(Axis3D axis, SketchValue sketch) =>
        Across(axis, sketch) is var spans && spans.Any(x => x.Min < -Touching) && spans.Any(x => x.Max > Touching);

    /// <summary>Whether a sketch touches an axis in its plane: a face reaching to it, within <see cref="Touching"/>.</summary>
    public static bool Touches(Axis3D axis, SketchValue sketch) => Across(axis, sketch).Any(x => Math.Abs(x.Min) <= Touching || Math.Abs(x.Max) <= Touching);

    // How near the axis a face may come and still be taken as touching it, in millimetres.
    private const double Touching = 1e-5;

    // Each face's extent across an axis in the sketch's plane: the sketch seen from a frame on the axis, its X across the
    // axis within the plane. None for an axis not in the plane, or a sketch whose plane isn't known.
    private static IReadOnlyList<(double Min, double Max)> Across(Axis3D axis, SketchValue sketch)
    {
        if (sketch.Frame is not { } plane || !InPlane(axis, plane))
        {
            return [];
        }

        var n = plane.ZDirection;
        var d = axis.Direction;
        var across = new Vector3D(d.Y * n.Z - d.Z * n.Y, d.Z * n.X - d.X * n.Z, d.X * n.Y - d.Y * n.X);
        var onAxis = Placement.FromFrame(Frame3D.At(axis.Origin, across, new Vector3D(n.X, n.Y, n.Z))).Inverted() * sketch.Sketch;
        return [.. onAxis.Faces().Select(f => Boxes.Of((Shape)f).Box is var box ? (box.Minimum.X, box.Maximum.X) : default)];
    }

    /// <summary>
    /// One of a sketch plane's own axes (D10 of docs/format-4.md; <see cref="Graphs.SketchFrame"/>): its vertical, the
    /// line along its Y through its origin (<paramref name="part"/> <c>y</c>), or its horizontal, along its X (<c>x</c>),
    /// pointing the plane's own way. Y on XY, Z on XZ and YZ, Y through (0, 0, 10) on a box's top face, and on a plane at
    /// a slant the line up it: whatever plane the sketch is on, its vertical lies in it.
    /// </summary>
    public static Axis3D OwnAxis(Frame3D plane, string part)
    {
        var d = part == Graphs.SketchFrame.HorizontalName ? plane.XDirection : plane.YDirection;
        return Axis3D.Through(plane.Origin, new Vector3D(d.X, d.Y, d.Z));
    }

    // ----- A sketch's own plane, carried as its geometry is (D10's as built, the review of F9b)

    /// <summary>
    /// The frame a sketch on <paramref name="frame"/> has once its geometry is mapped by <paramref name="map"/>, a map of
    /// points that is a move, a turn or a reflection: its origin and the tips of its X and Y mapped as its points are, so
    /// the frame stays exactly on the geometry, its X and Y where the sketch's own X and Y now point (a reflection's frame
    /// is the mirror image of the old, its normal X × Y). One way for every transform, so none composes in another order.
    /// </summary>
    public static Frame3D Carried(Frame3D frame, Func<Point3D, Point3D> map)
    {
        var (o, x, y) = (frame.Origin, frame.XDirection, frame.YDirection);
        var origin = map(o);
        var xTip = map(new Point3D(o.X + x.X, o.Y + x.Y, o.Z + x.Z));
        var yTip = map(new Point3D(o.X + y.X, o.Y + y.Y, o.Z + y.Z));
        var (ax, ay, az) = (xTip.X - origin.X, xTip.Y - origin.Y, xTip.Z - origin.Z);
        var (bx, by, bz) = (yTip.X - origin.X, yTip.Y - origin.Y, yTip.Z - origin.Z);
        var normal = new Vector3D(ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx);
        return Frame3D.At(origin, new Vector3D(ax, ay, az), normal);
    }

    /// <summary>A point of a sketch drawn in XY as Place puts it on <paramref name="onto"/> (<c>new Location(onto) *
    /// sketch</c>): its x along the plane's X, its y along its Y, its z along its normal, from its origin.</summary>
    public static Func<Point3D, Point3D> Placing(Frame3D onto) => p =>
        new Point3D(onto.Origin.X + p.X * onto.XDirection.X + p.Y * onto.YDirection.X + p.Z * onto.ZDirection.X,
                    onto.Origin.Y + p.X * onto.XDirection.Y + p.Y * onto.YDirection.Y + p.Z * onto.ZDirection.Y,
                    onto.Origin.Z + p.X * onto.XDirection.Z + p.Y * onto.YDirection.Z + p.Z * onto.ZDirection.Z);

    /// <summary>A point moved by a vector, as Move moves a sketch.</summary>
    public static Func<Point3D, Point3D> Moving(Vector3D by) => p => new Point3D(p.X + by.X, p.Y + by.Y, p.Z + by.Z);

    /// <summary>A point turned about an axis by an angle in degrees, anticlockwise seen from the axis's tip, as Rotate
    /// turns a sketch (Rodrigues' rotation).</summary>
    public static Func<Point3D, Point3D> Turning(Axis3D axis, double degrees)
    {
        var (c, s) = (Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
        var (k, a) = (axis.Direction, axis.Origin);
        return p =>
        {
            var (vx, vy, vz) = (p.X - a.X, p.Y - a.Y, p.Z - a.Z);
            var dot = k.X * vx + k.Y * vy + k.Z * vz;
            var (cx, cy, cz) = (k.Y * vz - k.Z * vy, k.Z * vx - k.X * vz, k.X * vy - k.Y * vx);
            return new Point3D(a.X + vx * c + cx * s + k.X * dot * (1 - c),
                               a.Y + vy * c + cy * s + k.Y * dot * (1 - c),
                               a.Z + vz * c + cz * s + k.Z * dot * (1 - c));
        };
    }

    /// <summary>Whether two frames are one plane: their normals along one line, and each origin on the other's plane, to
    /// a millionth of a millimetre. Sketches combined on one plane keep it; on two, the result has none.</summary>
    public static bool OnePlane(Frame3D a, Frame3D b)
    {
        var (n, o, p) = (a.ZDirection, a.Origin, b.Origin);
        return Math.Abs(Math.Abs(Dot(a.ZDirection, b.ZDirection)) - 1) < Hair && Math.Abs((p.X - o.X) * n.X + (p.Y - o.Y) * n.Y + (p.Z - o.Z) * n.Z) < 1e-6;
    }

    /// <summary>Whether two axes are one line, either way along it: an axis offered as another is no other.</summary>
    public static bool SameLine(Axis3D a, Axis3D b)
    {
        if (Math.Abs(Math.Abs(Dot(a.Direction, b.Direction)) - 1) >= Hair)
        {
            return false;
        }

        // b's point, seen from a's: nothing of it off the line.
        var (p, q, d) = (a.Origin, b.Origin, a.Direction);
        var (x, y, z) = (q.X - p.X, q.Y - p.Y, q.Z - p.Z);
        var t = x * d.X + y * d.Y + z * d.Z;
        return Math.Sqrt(Math.Pow(x - d.X * t, 2) + Math.Pow(y - d.Y * t, 2) + Math.Pow(z - d.Z * t, 2)) < 1e-6;
    }

    private static double Dot(Direction3D a, Direction3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static ErrorValue NotAnAxis(string input, string given) =>
        new("swarf.not-an-axis", $"{input} takes an axis: one straight edge, one round face (its axis) or one flat face (its normal); it was given {given}.")
        {
            Try = "Pick one straight edge, the round face of a hole or a cylinder, or a flat face, or choose a standard axis (X, Y or Z).",
        };

    private static string Count(int n, string what) => n == 1 ? $"1 {what}" : $"{n.ToString(CultureInfo.InvariantCulture)} {what}s";

    // "a cylinder", "a flat", "an other": the kind of an edge or a face, for an error naming it.
    private static string Type(IShape shape)
    {
        string type;
        try
        {
            type = shape.AsShape().GeometryKind switch
            {
                GeometryKind.Plane => "flat",
                GeometryKind.Line => "straight",
                var t => t.ToString().ToLowerInvariant(),
            };
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or NotSupportedException or ArgumentException, out var threw))
        {
            KerfFaults.Caught(e, threw, "an edge's or face's kind of geometry, to name it in an error");
            type = "other";
        }

        return (type[0] is 'a' or 'e' or 'i' or 'o' or 'u' ? "an " : "a ") + type;
    }

    // ----- In words

    /// <summary>
    /// A plane as a maker reads it, its lengths in <paramref name="unit"/>: <c>XY</c>, <c>XY + 5 mm</c> (a standard plane
    /// moved along its normal, which is how a box's top face reads), or where it is and which way it faces.
    /// </summary>
    public static string Describe(Frame3D plane, NumberUnit unit) => Described(plane, unit);

    /// <summary>A plane as a message says it, its lengths carried (<see cref="InWords"/>).</summary>
    public static string Describe(Frame3D plane) => Described(plane, null);

    // In a unit; with none, its lengths carried.
    private static string Described(Frame3D plane, NumberUnit? unit)
    {
        var (o, n) = (plane.Origin, plane.ZDirection);
        var along = o.X * n.X + o.Y * n.Y + o.Z * n.Z;
        var off = Math.Sqrt(Math.Pow(o.X - n.X * along, 2) + Math.Pow(o.Y - n.Y * along, 2) + Math.Pow(o.Z - n.Z * along, 2));
        foreach (var (key, standard) in PlaneValue.Standard)
        {
            if (Same(plane.XDirection, standard.XDirection) && Same(plane.ZDirection, standard.ZDirection))
            {
                var moved = Math.Abs(along) < 1e-9 ? key : $"{key} {(along > 0 ? "+" : "-")} {Length(Math.Abs(along), unit)}";
                return off < 1e-9 ? moved : $"{moved}, its origin at {Point(o.X, o.Y, o.Z, unit)}";
            }
        }

        return $"a plane through {Point(o.X, o.Y, o.Z, unit)}, facing {Direction(n.X, n.Y, n.Z)}";
    }

    /// <summary>An axis as a maker reads it: <c>Z</c>, <c>Z through (5, 0, 0) mm</c>, or through where along which way.
    /// Only a standard axis's own way is written by its key, so what is printed reads back as the same axis: one along a
    /// standard axis the other way is said in words.</summary>
    public static string Describe(Axis3D axis, NumberUnit unit) => Described(axis, unit);

    /// <summary>An axis as a message says it, its lengths carried (<see cref="InWords"/>).</summary>
    public static string Describe(Axis3D axis) => Described(axis, null);

    private static string Described(Axis3D axis, NumberUnit? unit)
    {
        var (p, d) = (axis.Origin, axis.Direction);
        // The point of the line nearest the origin, so the same line reads the same wherever its point was taken.
        var t = p.X * d.X + p.Y * d.Y + p.Z * d.Z;
        var (qx, qy, qz) = (p.X - d.X * t, p.Y - d.Y * t, p.Z - d.Z * t);
        var through = Math.Sqrt(qx * qx + qy * qy + qz * qz) < 1e-9 ? "" : $" through {Point(qx, qy, qz, unit)}";
        foreach (var (key, standard) in AxisValue.Standard)
        {
            var dot = d.X * standard.Direction.X + d.Y * standard.Direction.Y + d.Z * standard.Direction.Z;
            if (Math.Abs(dot - 1) < Hair)
            {
                return key + through;
            }
        }

        return $"an axis{(through.Length > 0 ? through : " through the origin")}, along {Direction(d.X, d.Y, d.Z)}";
    }

    private static bool Same(Direction3D a, Direction3D b) => Math.Abs(a.X - b.X) < 1e-9 && Math.Abs(a.Y - b.Y) < 1e-9 && Math.Abs(a.Z - b.Z) < 1e-9;

    private static string Length(double millimetres, NumberUnit? unit) =>
        unit is null ? $"{InWords.Figure(millimetres, NumberValue.Format(millimetres), 4)} mm" : unit.Show(unit.FromValue(millimetres));

    private static string Point(double x, double y, double z, NumberUnit? unit) => unit is null
        ? $"({InWords.Figure(x, Clean(x), 4)}, {InWords.Figure(y, Clean(y), 4)}, {InWords.Figure(z, Clean(z), 4)}) mm"
        : $"({Clean(unit.FromValue(x))}, {Clean(unit.FromValue(y))}, {Clean(unit.FromValue(z))}){unit.Written}";

    private static string Direction(double x, double y, double z) => $"({Clean(x)}, {Clean(y)}, {Clean(z)})";

    // A figure as Swarf shows it, with -0 shown as 0.
    private static string Clean(double x) => NumberValue.Format(Math.Abs(x) < 5e-5 ? 0 : x);

    // ----- In C#

    /// <summary>
    /// The helpers the C# export writes into the exported class when a graph uses a face as a plane, an edge or a face as
    /// an axis, or <c>plane.of-face</c> or <c>axis.through</c>: the same rule as <see cref="Frame"/> and the conversions
    /// above, so the C# gives the graph's planes. A face or an edge that can't stand for one throws, naming it.
    /// </summary>
    public const string ExportedCode = """

            /// <summary>One flat face's frame (Swarf's rule, D10 of its format-4 plan): the face's normal, out of the
            /// solid; the origin, the model's dropped onto the plane; X the model's X dropped onto it for a face nearer
            /// flat than upright, else Y the model's Z dropped onto it and X = Y × normal.</summary>
            private static Frame3D FaceFrame(ShapeList<Face> faces)
            {
                Some(faces.Count, "faces");
                if (faces.Count != 1)
                {
                    throw new Refused("swarf.not-a-plane", $"A plane is one flat face; {faces.Count} faces were given.");
                }

                if (!faces[0].TryGetPlane(out _))
                {
                    throw new Refused("swarf.not-a-plane", "A plane is a flat face, and this face isn't flat.");
                }

                var n = faces[0].NormalAt();
                var p = faces[0].PositionAt(0.5, 0.5);
                return Frame(n.X, n.Y, n.Z, p.X, p.Y, p.Z);
            }

            private static Frame3D Frame(double nx, double ny, double nz, double px, double py, double pz)
            {
                var length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                (nx, ny, nz) = (nx / length, ny / length, nz / length);
                var d = nx * px + ny * py + nz * pz;
                double xx, xy, xz;
                if (Math.Abs(nz) >= Math.Sqrt(0.5) - 1e-9) // a 45° face is nearer flat, whatever its last bit
                {
                    (xx, xy, xz) = (1 - nx * nx, -nx * ny, -nx * nz);
                }
                else
                {
                    var (yx, yy, yz) = (-nz * nx, -nz * ny, 1 - nz * nz);
                    (xx, xy, xz) = (yy * nz - yz * ny, yz * nx - yx * nz, yx * ny - yy * nx);
                }

                var x = Math.Sqrt(xx * xx + xy * xy + xz * xz);
                return Frame3D.At(new Point3D(nx * d, ny * d, nz * d), new Vector3D(xx / x, xy / x, xz / x), new Vector3D(nx, ny, nz));
            }

            /// <summary>One flat face's frame, its origin moved to the face's centre.</summary>
            private static Frame3D FaceCentre(ShapeList<Face> faces) => FaceFrame(faces).WithOrigin(faces[0].Center());

            /// <summary>One straight edge's axis, pointing the way kept for it.</summary>
            private static Axis3D EdgeAxis(ShapeList<Edge> edges, string? points) =>
                Some(edges.Count, "edges") && edges.Count == 1 && edges[0].GeometryKind == GeometryKind.Line
                    ? KeptWays.Of(Axis3D.Of(edges[0]), points, "The edge")
                    : throw new Refused("swarf.not-an-axis", "An axis is one straight edge.");

            /// <summary>One cylinder's or cone's axis, or one flat face's normal through its centre, pointing the way kept for it.</summary>
            private static Axis3D FaceAxis(ShapeList<Face> faces, string? points) =>
                Some(faces.Count, "faces") && faces.Count == 1 && faces[0].GeometryKind is GeometryKind.Cylinder or GeometryKind.Cone && faces[0].AxisOfRotation is { } axis
                    ? KeptWays.Of(axis, points, "The round face's axis")
                    : faces.Count == 1 && faces[0].TryGetPlane(out _)
                    ? KeptWays.Of(Axis3D.Through(faces[0].Center(), faces[0].NormalAt()), points, "The line square to the flat face")
                    : throw new Refused("swarf.not-an-axis", "An axis is one cylinder's or cone's face, or one flat face.");

            /// <summary>The plane midway between two parallel flat faces, facing as the first does (Swarf's frame rule).</summary>
            private static Frame3D PlaneBetween(ShapeList<Face> faces)
            {
                Some(faces.Count, "faces");
                if (faces.Count != 2 || !faces[0].TryGetPlane(out _) || !faces[1].TryGetPlane(out _))
                {
                    throw new Refused("swarf.not-a-plane", "A plane between faces is between two flat faces.");
                }

                var (n, p) = (faces[0].NormalAt(), faces[0].PositionAt(0.5, 0.5));
                var a = Frame(n.X, n.Y, n.Z, p.X, p.Y, p.Z);
                var (m, q) = (faces[1].NormalAt(), faces[1].PositionAt(0.5, 0.5));
                var b = Frame(m.X, m.Y, m.Z, q.X, q.Y, q.Z);
                var (u, v) = (a.ZDirection, b.ZDirection);
                if (Math.Acos(Math.Clamp(Math.Abs(u.X * v.X + u.Y * v.Y + u.Z * v.Z), 0, 1)) * 180 / Math.PI > 1e-6)
                {
                    throw new Refused("swarf.faces-not-parallel", "The two faces aren't parallel, so no one plane lies midway between them.");
                }

                var gap = (b.Origin.X - a.Origin.X) * u.X + (b.Origin.Y - a.Origin.Y) * u.Y + (b.Origin.Z - a.Origin.Z) * u.Z;
                var o = a.Origin;
                return Frame(u.X, u.Y, u.Z, o.X + u.X * gap / 2, o.Y + u.Y * gap / 2, o.Z + u.Z * gap / 2);
            }

            /// <summary>Which way an axis points, as a vector of length one: a line pattern's direction.</summary>
            private static Vector3D DirectionOf(Axis3D axis) => new(axis.Direction.X, axis.Direction.Y, axis.Direction.Z);

            /// <summary>A selection of none, refused as the graph's selector refuses it, before anything is made of it.</summary>
            private static bool Some(int count, string what) =>
                count > 0 ? true : throw new Refused("swarf.selects-nothing", $"These {what} are none: the selector selects nothing.");

            /// <summary>The line through a point along a direction, refused where the direction is none, as the node refuses it.</summary>
            private static Axis3D AxisAlong(Vector3D point, Vector3D direction) =>
                System.Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y + direction.Z * direction.Z) < 1e-9
                    ? throw new Refused("swarf.no-direction", "The Direction is (0, 0, 0), which points no way.")
                    : Axis3D.Through(new Point3D(point.X, point.Y, point.Z), direction);

            /// <summary>An axis moved to pass through a point.</summary>
            private static Axis3D AxisThrough(Axis3D axis, Vector3D point) => axis.WithOrigin(new Point3D(point.X, point.Y, point.Z));

            /// <summary>A sketch's own axis, from the plane it is drawn on: its vertical (the plane's Y through its
            /// origin) or its horizontal (X), so it follows the sketch onto any plane.</summary>
            private static Axis3D SketchAxis(Frame3D plane, bool vertical)
            {
                var d = vertical ? plane.YDirection : plane.XDirection;
                return Axis3D.Through(plane.Origin, new Vector3D(d.X, d.Y, d.Z));
            }

            /// <summary>A sketch's own plane once its points are mapped (moved, turned, placed): its origin and the tips
            /// of its X and Y mapped as its points are, so it stays on the sketch.</summary>
            private static Frame3D FrameCarried(Frame3D frame, Func<Point3D, Point3D> map)
            {
                var (o, x, y) = (frame.Origin, frame.XDirection, frame.YDirection);
                var origin = map(o);
                var xTip = map(new Point3D(o.X + x.X, o.Y + x.Y, o.Z + x.Z));
                var yTip = map(new Point3D(o.X + y.X, o.Y + y.Y, o.Z + y.Z));
                var (ax, ay, az) = (xTip.X - origin.X, xTip.Y - origin.Y, xTip.Z - origin.Z);
                var (bx, by, bz) = (yTip.X - origin.X, yTip.Y - origin.Y, yTip.Z - origin.Z);
                return Frame3D.At(origin, new Vector3D(ax, ay, az), new Vector3D(ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx));
            }

            /// <summary>A sketch's own plane once Place puts the sketch on another plane.</summary>
            private static Frame3D FramePlaced(Frame3D frame, Frame3D onto) => FrameCarried(frame, p =>
                new Point3D(onto.Origin.X + p.X * onto.XDirection.X + p.Y * onto.YDirection.X + p.Z * onto.ZDirection.X,
                            onto.Origin.Y + p.X * onto.XDirection.Y + p.Y * onto.YDirection.Y + p.Z * onto.ZDirection.Y,
                            onto.Origin.Z + p.X * onto.XDirection.Z + p.Y * onto.YDirection.Z + p.Z * onto.ZDirection.Z));

            /// <summary>A sketch's own plane once Move moves the sketch.</summary>
            private static Frame3D FrameMoved(Frame3D frame, Vector3D by) => FrameCarried(frame, p => new Point3D(p.X + by.X, p.Y + by.Y, p.Z + by.Z));

            /// <summary>A sketch's own plane once Rotate turns the sketch about an axis, by degrees.</summary>
            private static Frame3D FrameTurned(Frame3D frame, Axis3D axis, double degrees)
            {
                var (c, s) = (Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
                var (k, a) = (axis.Direction, axis.Origin);
                return FrameCarried(frame, p =>
                {
                    var (vx, vy, vz) = (p.X - a.X, p.Y - a.Y, p.Z - a.Z);
                    var dot = k.X * vx + k.Y * vy + k.Z * vz;
                    var (cx, cy, cz) = (k.Y * vz - k.Z * vy, k.Z * vx - k.X * vz, k.X * vy - k.Y * vx);
                    return new Point3D(a.X + vx * c + cx * s + k.X * dot * (1 - c), a.Y + vy * c + cy * s + k.Y * dot * (1 - c), a.Z + vz * c + cz * s + k.Z * dot * (1 - c));
                });
            }

            /// <summary>The target's own plane, where the tool's is the same plane; sketches on two planes combined lie on
            /// no one plane, so have no vertical to turn about.</summary>
            private static Frame3D OnePlane(Frame3D target, Frame3D tool)
            {
                var (n, o, p) = (target.ZDirection, target.Origin, tool.Origin);
                var along = Math.Abs(n.X * tool.ZDirection.X + n.Y * tool.ZDirection.Y + n.Z * tool.ZDirection.Z);
                return Math.Abs(along - 1) < 1e-9 && Math.Abs((p.X - o.X) * n.X + (p.Y - o.Y) * n.Y + (p.Z - o.Z) * n.Z) < 1e-6
                    ? target
                    : throw new Refused("swarf.no-sketch-plane", "The sketches lie on different planes, so what they make has no plane of its own: it has no vertical to turn about.");
            }

        """;
}
