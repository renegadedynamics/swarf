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
    public static Plane? FrameOf(Face face)
    {
        if (face.IsPlanar is null)
        {
            return null;
        }

        var n = face.NormalAt(); // with the face's orientation: out of the solid
        var p = face.PositionAt(0.5, 0.5); // any point of the plane will do: only the plane is used
        return Frame(n.X, n.Y, n.Z, p.X, p.Y, p.Z);
    }

    /// <summary>The frame of the plane through a point with a normal, by <see cref="FrameOf"/>'s rule. The exported
    /// helper does the same sums in the same order, so the C# gives the same plane.</summary>
    public static Plane Frame(double nx, double ny, double nz, double px, double py, double pz)
    {
        var length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        (nx, ny, nz) = (nx / length, ny / length, nz / length);
        // The model's origin dropped onto the plane: along the normal, as far as the plane is from it.
        var d = nx * px + ny * py + nz * pz;
        double xx, xy, xz;
        // A 45° face is taken as nearer flat, whatever its last bit: an exact test would turn a chamfer's frame by a right
        // angle as its size changed. Neither branch can drop its direction to nothing: on the flat side |nx| ≤ cos 45°,
        // on the upright side |nz| < cos 45°, so the dropped direction is at least cos 45° long.
        if (Math.Abs(nz) >= Flat - Hair)
        {
            // Nearer flat: the model's X dropped onto the plane.
            (xx, xy, xz) = (1 - nx * nx, -nx * ny, -nx * nz);
        }
        else
        {
            // Nearer upright: Y is the model's Z dropped onto the plane, so the face stands up; X = Y × n.
            var (yx, yy, yz) = (-nz * nx, -nz * ny, 1 - nz * nz);
            (xx, xy, xz) = (yy * nz - yz * ny, yz * nx - yx * nz, yx * ny - yy * nx);
        }

        var x = Math.Sqrt(xx * xx + xy * xy + xz * xz);
        return new Plane(new Point3D(nx * d, ny * d, nz * d), new Vector3D(xx / x, xy / x, xz / x), new Vector3D(nx, ny, nz));
    }

    /// <summary>The frame's X and normal of a selection of one flat face, for what it selected when made (C14): a frame
    /// that turns warns. Null for anything else.</summary>
    public static (double[] X, double[] Normal)? FrameDirections<T>(ShapeList<T> selection) where T : IShape
    {
        if (selection.Count != 1 || (object)selection[0] is not Face face)
        {
            return null;
        }

        try
        {
            return FrameOf(face) is { } frame
                ? ([frame.XDir.X, frame.XDir.Y, frame.XDir.Z], [frame.ZDir.X, frame.ZDir.Y, frame.ZDir.Z])
                : null;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return null; // a face with no normal to speak of: nothing to remember
        }
    }

    /// <summary>
    /// How far a frame's X has turned in its plane (degrees) between what was remembered and now, after the old frame is
    /// carried onto the new normal by the smallest turn (D10): a part turned about Z carries its side face's frame with
    /// it, and doesn't count; a face that crosses 45°, where the frame changes rule, does. A face that now faces another
    /// way is <see cref="Faced"/>'s to catch: a half turn has no one smallest turn, so here X is compared as it stands.
    /// </summary>
    public static double Turned(double[] oldX, double[] oldNormal, double[] newX, double[] newNormal)
    {
        // The smallest turn taking the old normal to the new: about their cross product, by the angle between them.
        var (ax, ay, az) = (oldNormal[1] * newNormal[2] - oldNormal[2] * newNormal[1], oldNormal[2] * newNormal[0] - oldNormal[0] * newNormal[2],
                            oldNormal[0] * newNormal[1] - oldNormal[1] * newNormal[0]);
        var sin = Math.Sqrt(ax * ax + ay * ay + az * az);
        var cos = oldNormal[0] * newNormal[0] + oldNormal[1] * newNormal[1] + oldNormal[2] * newNormal[2];
        double[] carried;
        if (sin < Hair)
        {
            // Parallel, to rounding: no turn, or a half turn about any axis square to it, which flips the face (Faced says
            // so); either way X is compared as it stands.
            carried = oldX;
        }
        else
        {
            // Rodrigues' formula: v cos θ + (k × v) sin θ + k (k · v)(1 − cos θ), with k the unit axis.
            var (kx, ky, kz) = (ax / sin, ay / sin, az / sin);
            var (vx, vy, vz) = (oldX[0], oldX[1], oldX[2]);
            var (cx, cy, cz) = (ky * vz - kz * vy, kz * vx - kx * vz, kx * vy - ky * vx);
            var dot = kx * vx + ky * vy + kz * vz;
            carried = [vx * cos + cx * sin + kx * dot * (1 - cos), vy * cos + cy * sin + ky * dot * (1 - cos), vz * cos + cz * sin + kz * dot * (1 - cos)];
        }

        var c = Math.Clamp(carried[0] * newX[0] + carried[1] * newX[1] + carried[2] * newX[2], -1, 1);
        return Math.Acos(c) * 180 / Math.PI;
    }

    /// <summary>How far a face's normal has turned (degrees) between what was remembered and now: a face that now faces
    /// another way, which turns a plane or a sketch on it over and changes which side Split keeps (D10).</summary>
    public static double Faced(double[] oldNormal, double[] newNormal)
    {
        var c = Math.Clamp(oldNormal[0] * newNormal[0] + oldNormal[1] * newNormal[1] + oldNormal[2] * newNormal[2], -1, 1);
        return Math.Acos(c) * 180 / Math.PI;
    }

    /// <summary>How far a frame's X, or a face's normal, may turn before what it was made on warns (D10).</summary>
    public const double TurnAllowed = 30;

    // ----- Conversions: where a plane goes, one flat face; where an axis goes, one straight edge or one round face.

    /// <summary>Whether a value of one kind is converted where another is wanted (D10): faces to a plane; edges or
    /// faces to an axis. As a group is converted to its shape, by the evaluator.</summary>
    public static bool Converts(ValueKind from, ValueKind to) =>
        to == ValueKind.Plane && from == ValueKind.Faces || to == ValueKind.Axis && from is ValueKind.Edges or ValueKind.Faces;

    /// <summary>
    /// A value given for a parameter as the parameter takes it: a selection of one flat face as its plane (its frame), of
    /// one straight edge or one round face as its axis. Anything else is an error saying what was given and what is
    /// wanted. A value that needs no conversion is given back. The selection's warnings go with it, so a changed
    /// selection still warns where it is used.
    /// </summary>
    public static Value Convert(Value value, Parameter parameter)
    {
        var converted = (parameter.Kind, value) switch
        {
            (ValueKind.Plane, FacesValue f) => PlaneOf(f.Faces, parameter.DisplayName),
            (ValueKind.Axis, EdgesValue e) => AxisOfEdges(e.Edges, parameter.DisplayName),
            (ValueKind.Axis, FacesValue f) => AxisOfFaces(f.Faces, parameter.DisplayName),
            _ => null,
        };
        return converted is null ? value : converted is ErrorValue ? converted : converted with { Warnings = value.Warnings };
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

    /// <summary>One straight edge's axis, or an error naming what was given.</summary>
    public static Value AxisOfEdges(ShapeList<Edge> edges, string input)
    {
        if (edges.Count != 1)
        {
            return NotAnAxis(input, Count(edges.Count, "edge"));
        }

        return edges[0].GeomType == GeomType.Line
            ? new AxisValue(Pointed(new Axis(edges[0])))
            : NotAnAxis(input, $"{Type(edges[0])} edge, which isn't straight");
    }

    /// <summary>One cylinder's or cone's axis, or an error naming what was given.</summary>
    public static Value AxisOfFaces(ShapeList<Face> faces, string input)
    {
        if (faces.Count != 1)
        {
            return NotAnAxis(input, Count(faces.Count, "face"));
        }

        return faces[0].GeomType is GeomType.Cylinder or GeomType.Cone && faces[0].AxisOfRotation is { } axis
            ? new AxisValue(Pointed(axis))
            : NotAnAxis(input, $"{Type(faces[0])} face, which has no one axis");
    }

    /// <summary>
    /// An axis taken from geometry, pointed the way Swarf states (D10), never the way the model's history happened to
    /// build it: of the two ways along the line, the one going up (+Z); for a level line, the one going towards +X; for a
    /// line along Y, +Y. An edge's curve runs whichever way it was made, and a hole drilled down has its axis down, so
    /// without this a turn about either would go whichever way the history chose, silently. A positive angle turns
    /// anticlockwise seen from the axis's tip, as about X, Y and Z.
    /// </summary>
    public static Axis Pointed(Axis axis)
    {
        var d = axis.Direction;
        var reversed = Math.Abs(d.Z) > Hair ? d.Z < 0 : Math.Abs(d.X) > Hair ? d.X < 0 : d.Y < 0;
        return reversed ? axis.Reverse() : axis;
    }

    /// <summary>Which way a derived axis points, in words, by <see cref="Pointed"/>'s rule: "pointing up (+Z)",
    /// "pointing along +X", or "pointing upward, along (0.6, 0, 0.8)".</summary>
    public static string Pointing(Axis axis)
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
    public static IReadOnlyList<string> StandardAxesIn(Plane plane) =>
        [.. AxisValue.Standard.Where(s => InPlane(s.Axis, plane))
                              .OrderByDescending(s => Math.Abs(Dot(s.Axis.Direction, plane.YDir)))
                              .Select(s => s.Key)];

    /// <summary>Whether an axis lies in a plane: along it, and through it.</summary>
    public static bool InPlane(Axis axis, Plane plane)
    {
        var (p, o, n) = (axis.Position, plane.Origin, plane.ZDir);
        return Math.Abs(Dot(axis.Direction, n)) < Hair && Math.Abs((p.X - o.X) * n.X + (p.Y - o.Y) * n.Y + (p.Z - o.Z) * n.Z) < 1e-6;
    }

    /// <summary>
    /// Whether an axis is square to a sketch's plane, so that turning the sketch about it only turns it within its plane
    /// and makes no solid (a circle on XY about Z). Unknown, where the sketch's plane isn't known: false.
    /// </summary>
    public static bool SquareTo(Axis axis, SketchValue sketch) =>
        sketch.Frame is { ZDir: var n } && Math.Abs(Math.Abs(Dot(axis.Direction, n)) - 1) < Hair;

    /// <summary>
    /// Whether an axis neither lies along a sketch's plane nor is square to it, so that turning the sketch about it turns
    /// it at a slant, which no lathe section means. Unknown, where the sketch's plane isn't known: false.
    /// </summary>
    public static bool AtASlantTo(Axis axis, SketchValue sketch) =>
        sketch.Frame is { ZDir: var n } && Math.Abs(Dot(axis.Direction, n)) is var c && c >= Hair && Math.Abs(c - 1) >= Hair;

    /// <summary>
    /// Whether a sketch's faces cross an axis in its plane, so that turning them about it would pass the shape through
    /// itself: a shape can only be turned about an axis it lies to one side of. Judged on the faces alone (a point or an
    /// open curve beside them is never turned), each by its extent across the axis in the plane; touching the axis is
    /// fine. False for an axis not in the plane, or a sketch whose plane isn't known.
    /// </summary>
    public static bool Crosses(Axis axis, SketchValue sketch) => Across(axis, sketch).Any(x => x.Min < -Touching && x.Max > Touching);

    /// <summary>
    /// Whether a sketch has faces on both sides of an axis in its plane (each to one side, but not all the same side): turned
    /// more than half a turn, they sweep through each other. False for an axis not in the plane, or a plane not known.
    /// </summary>
    public static bool BothSides(Axis axis, SketchValue sketch) =>
        Across(axis, sketch) is var spans && spans.Any(x => x.Min < -Touching) && spans.Any(x => x.Max > Touching);

    // How near the axis a face may come and still be taken as touching it, in millimetres.
    private const double Touching = 1e-5;

    // Each face's extent across an axis in the sketch's plane: the sketch seen from a frame on the axis, its X across the
    // axis within the plane. None for an axis not in the plane, or a sketch whose plane isn't known.
    private static IReadOnlyList<(double Min, double Max)> Across(Axis axis, SketchValue sketch)
    {
        if (sketch.Frame is not { } plane || !InPlane(axis, plane))
        {
            return [];
        }

        var n = plane.ZDir;
        var d = axis.Direction;
        var across = new Vector3D(d.Y * n.Z - d.Z * n.Y, d.Z * n.X - d.X * n.Z, d.X * n.Y - d.Y * n.X);
        var onAxis = new Location(new Plane(axis.Position, across, new Vector3D(n.X, n.Y, n.Z))).Inverse() * sketch.Sketch;
        return [.. onAxis.Faces().Select(f => ((Shape)f).Bounds() is var box ? (box.Min.X, box.Max.X) : default)];
    }

    /// <summary>
    /// A sketch plane's own vertical, the line along its Y through its origin, as the standard axis it lies along and the
    /// point it passes through (null where it passes through the model's origin): Y on XY, Z on XZ and YZ, Y through
    /// (0, 0, 10) on a box's top face. Null where the plane's Y lies along none of X, Y and Z (a plane at a slant), which
    /// no axis written in can say yet.
    /// </summary>
    public static (string Key, Point3D? Through)? OwnVertical(Plane plane)
    {
        foreach (var (key, standard) in AxisValue.Standard)
        {
            var d = standard.Direction;
            if (Math.Abs(Math.Abs(Dot(plane.YDir, d)) - 1) < Hair)
            {
                // The point of the line nearest the model's origin, so the figures are the plane's offset alone.
                var o = plane.Origin;
                var t = o.X * d.X + o.Y * d.Y + o.Z * d.Z;
                var q = new Point3D(Tidy(o.X - d.X * t), Tidy(o.Y - d.Y * t), Tidy(o.Z - d.Z * t));
                return (key, Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z) < 1e-9 ? null : q);
            }
        }

        return null;
    }

    // A figure to a millionth of a millimetre, so a frame's rounding (9.999999999) is written as the maker reads it.
    private static double Tidy(double x) => Math.Round(x, 6) is var r && r == 0 ? 0 : r;

    private static double Dot(Direction3D a, Direction3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static ErrorValue NotAnAxis(string input, string given) =>
        new("swarf.not-an-axis", $"{input} takes an axis, one straight edge or one round face; it was given {given}.")
        {
            Try = "Pick one straight edge, or the round face of a hole or a cylinder (its axis), or choose a standard axis (X, Y or Z).",
        };

    private static string Count(int n, string what) => n == 1 ? $"1 {what}" : $"{n.ToString(CultureInfo.InvariantCulture)} {what}s";

    // "a cylinder", "a flat", "an other": the kind of an edge or a face, for an error naming it.
    private static string Type(IShape shape)
    {
        string type;
        try
        {
            type = shape.AsShape().GeomType switch
            {
                GeomType.Plane => "flat",
                GeomType.Line => "straight",
                var t => t.ToString().ToLowerInvariant(),
            };
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            type = "other";
        }

        return (type[0] is 'a' or 'e' or 'i' or 'o' or 'u' ? "an " : "a ") + type;
    }

    // ----- In words

    /// <summary>
    /// A plane as a maker reads it, its lengths in <paramref name="unit"/>: <c>XY</c>, <c>XY + 5 mm</c> (a standard plane
    /// moved along its normal, which is how a box's top face reads), or where it is and which way it faces.
    /// </summary>
    public static string Describe(Plane plane, NumberUnit unit)
    {
        var (o, n) = (plane.Origin, plane.ZDir);
        var along = o.X * n.X + o.Y * n.Y + o.Z * n.Z;
        var off = Math.Sqrt(Math.Pow(o.X - n.X * along, 2) + Math.Pow(o.Y - n.Y * along, 2) + Math.Pow(o.Z - n.Z * along, 2));
        foreach (var (key, standard) in PlaneValue.Standard)
        {
            if (Same(plane.XDir, standard.XDir) && Same(plane.ZDir, standard.ZDir))
            {
                var moved = Math.Abs(along) < 1e-9 ? key : $"{key} {(along > 0 ? "+" : "-")} {Length(Math.Abs(along), unit)}";
                return off < 1e-9 ? moved : $"{moved}, its origin at {Point(o.X, o.Y, o.Z, unit)}";
            }
        }

        return $"a plane through {Point(o.X, o.Y, o.Z, unit)}, facing {Direction(n.X, n.Y, n.Z)}";
    }

    /// <summary>An axis as a maker reads it: <c>Z</c>, <c>Z through (5, 0, 0) mm</c>, or through where along which way.
    /// Only a standard axis's own way is written by its key, so what is printed reads back as the same axis: one along a
    /// standard axis the other way (which no axis Swarf makes is: <see cref="Pointed"/>) is said in words.</summary>
    public static string Describe(Axis axis, NumberUnit unit)
    {
        var (p, d) = (axis.Position, axis.Direction);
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

    private static string Length(double millimetres, NumberUnit unit) => unit.Show(unit.FromValue(millimetres));

    private static string Point(double x, double y, double z, NumberUnit unit) =>
        $"({Clean(unit.FromValue(x))}, {Clean(unit.FromValue(y))}, {Clean(unit.FromValue(z))}){unit.Written}";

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
            private static Plane FaceFrame(ShapeList<Face> faces)
            {
                if (faces.Count != 1)
                {
                    throw new ArgumentException($"A plane is one flat face; {faces.Count} faces were given.");
                }

                if (faces[0].IsPlanar is null)
                {
                    throw new ArgumentException("A plane is a flat face, and this face isn't flat.");
                }

                var n = faces[0].NormalAt();
                var p = faces[0].PositionAt(0.5, 0.5);
                return Frame(n.X, n.Y, n.Z, p.X, p.Y, p.Z);
            }

            private static Plane Frame(double nx, double ny, double nz, double px, double py, double pz)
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
                return new Plane(new Point3D(nx * d, ny * d, nz * d), new Vector3D(xx / x, xy / x, xz / x), new Vector3D(nx, ny, nz));
            }

            /// <summary>One flat face's frame, its origin moved to the face's centre.</summary>
            private static Plane FaceCentre(ShapeList<Face> faces) => FaceFrame(faces).WithOrigin(faces[0].Center());

            /// <summary>One straight edge's axis, pointed by Swarf's rule.</summary>
            private static Axis EdgeAxis(ShapeList<Edge> edges) =>
                edges.Count == 1 && edges[0].GeomType == GeomType.Line
                    ? Pointed(new Axis(edges[0]))
                    : throw new ArgumentException("An axis is one straight edge.");

            /// <summary>One cylinder's or cone's axis, pointed by Swarf's rule.</summary>
            private static Axis FaceAxis(ShapeList<Face> faces) =>
                faces.Count == 1 && faces[0].GeomType is GeomType.Cylinder or GeomType.Cone && faces[0].AxisOfRotation is { } axis
                    ? Pointed(axis)
                    : throw new ArgumentException("An axis is one cylinder's or cone's face.");

            /// <summary>An axis from geometry pointed one stated way, not the way its history built it: up (+Z); for a
            /// level one, towards +X; else +Y. A positive angle turns anticlockwise seen from its tip.</summary>
            private static Axis Pointed(Axis axis)
            {
                var d = axis.Direction;
                var reversed = Math.Abs(d.Z) > 1e-9 ? d.Z < 0 : Math.Abs(d.X) > 1e-9 ? d.X < 0 : d.Y < 0;
                return reversed ? axis.Reverse() : axis;
            }

            /// <summary>An axis moved to pass through a point.</summary>
            private static Axis AxisThrough(Axis axis, Vector3D point) => axis.WithPosition(new Point3D(point.X, point.Y, point.Z));

        """;
}
