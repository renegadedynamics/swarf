using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>What a handle measures, and so how the view draws it and reads a drag of it (the roadmap's phase 3,
/// "handles and placement, on one pattern for every tool").</summary>
public enum GripKind
{
    /// <summary>A length along a direction from a point: an arrow whose tip is at the value (an Extrude's Distance, a
    /// Move's By along an axis, a pattern's Spacing).</summary>
    Along,

    /// <summary>A size across an edge or an outline: a short arrow from the edge into its face, the tip where the shape the
    /// size makes begins (a Fillet's Radius at its tangent line, a Chamfer's Length, an Offset's Distance).</summary>
    Across,

    /// <summary>An angle about an axis: a ring round it, a knob at the angle from where nought is (a Rotate's Angle, a
    /// Revolve's, a pattern's round a circle).</summary>
    Turn,

    /// <summary>Two lengths at once, in a plane: a small square between two arrows, dragged anywhere in the plane, writing
    /// two parts of a vector together (a Move's By in XY, YZ or ZX). Its plane's normal is <see cref="Grip.Way"/>; its first
    /// part grows along <see cref="Grip.Zero"/>, its second along <see cref="Grip.Way"/> × <see cref="Grip.Zero"/>.</summary>
    Plane,
}

/// <summary>
/// Where one of a parameter's handles is, worked out from the node's inputs (never its result, so it holds still while
/// the result follows a drag). A number parameter's value <c>v</c> puts an arrow's tip at <see cref="From"/> +
/// <see cref="Way"/> × v / <see cref="Per"/>; a turn's knob at <see cref="Zero"/> turned v degrees about the axis
/// through <see cref="From"/> along <see cref="Way"/>, anticlockwise seen from its tip, on a ring of
/// <see cref="Radius"/>. The view draws it, reads a drag of it as the value, and writes the value as typing it would:
/// an operation declares no code of its own for a handle but this.
/// </summary>
/// <param name="Kind">What it measures.</param>
/// <param name="From">Where the value is nought: an arrow's base, a ring's centre.</param>
/// <param name="Way">The unit direction the value grows along; a ring's axis.</param>
public sealed record Grip(GripKind Kind, Point3D From, Vector3D Way)
{
    /// <summary>How much the value changes for each millimetre the tip moves along <see cref="Way"/>: 1 for most; 2 for
    /// a symmetric extrusion, whose tip is at half its length; a fillet's ratio of its radius to how far it reaches along
    /// the face (1 where the faces meet square).</summary>
    public double Per { get; init; } = 1;

    /// <summary>A turn's: the unit direction from its axis to where nought degrees is.</summary>
    public Vector3D Zero { get; init; }

    /// <summary>A turn's: its ring's radius, in millimetres.</summary>
    public double Radius { get; init; }

    /// <summary>For a vector parameter (a Move's By): the part of it this handle writes, <c>x</c>, <c>y</c> or <c>z</c>;
    /// null for a number.</summary>
    public string? Part { get; init; }

    /// <summary>What the handle is called where it isn't the parameter's name alone: "By along X".</summary>
    public string? Called { get; init; }

    /// <summary>A plane's (<see cref="GripKind.Plane"/>): the second part of the vector it writes, which grows along
    /// <see cref="Way"/> × <see cref="Zero"/>; null for every other kind.</summary>
    public string? Second { get; init; }

    /// <summary>
    /// Whether the handle is shown only when asked for (the palette's, the menu's or the inspector's "Change … in the
    /// view"), and put away by Esc or another node selected: one that lies inside the part wherever it is seen (a Hole's
    /// Depth, down the hole), so drawn unasked it would always be over the faces round it, in front of nothing of its own.
    /// </summary>
    public bool Asked { get; init; }

    /// <summary>A plane's: the unit direction its second part grows along.</summary>
    public Vector3D Side => GripsOf.Cross(Way, Zero);

    /// <summary>
    /// Named positions the handle snaps to beside its round figures (a placement's "centred", "edges in line"): a drag
    /// that comes within a snap step of one takes it, and the view says its name at the handle. Values are the
    /// parameter's, millimetres or degrees. Empty for most handles.
    /// </summary>
    public IReadOnlyList<GripSnap> Snaps { get; init; } = [];

    /// <summary>The least and the most its value may be, where the node says (a joint's limits): a drag or an arrow key stops there. Typing a figure past one is the node's to refuse.</summary>
    public double? Least { get; init; }

    /// <inheritdoc cref="Least"/>
    public double? Most { get; init; }

    /// <summary>Where it stands while its parameter is left out, for one that means something then (where a joint's free value
    /// is shown): a drag writes the figure in. Null for most, which have no handle until they have a figure.</summary>
    public double? Stands { get; init; }

    /// <summary>The point the value puts an arrow's tip at, or a turn's knob.</summary>
    public Point3D At(double value)
    {
        if (Kind == GripKind.Turn)
        {
            var (c, s) = (Math.Cos(value * Math.PI / 180), Math.Sin(value * Math.PI / 180));
            var side = GripsOf.Cross(Way, Zero);
            return GripsOf.Plus(GripsOf.Plus(From, GripsOf.Times(Zero, c * Radius)), GripsOf.Times(side, s * Radius));
        }

        if (Kind == GripKind.Plane)
        {
            return At(value, 0);
        }

        return GripsOf.Plus(From, GripsOf.Times(Way, value / Per));
    }

    /// <summary>A plane's: the point its two values put it at.</summary>
    public Point3D At(double first, double second) => GripsOf.Plus(GripsOf.Plus(From, GripsOf.Times(Zero, first)), GripsOf.Times(Side, second));
}

/// <summary>A named position a handle snaps to (<see cref="Grip.Snaps"/>): the parameter's value there, and what it is
/// called at the handle when snapped ("centred").</summary>
public sealed record GripSnap(double Value, string Name);

/// <summary>A node's inputs as the view knows them, for working out where its handles are: each by its parameter's name,
/// as the evaluator gave it to the operation (a selector's selection, a reference's result, a value written in, a
/// default); null where it isn't known yet. The result is the node's own, for a grip that needs it.</summary>
public sealed class GripInputs(Func<string, Value?> input)
{
    public Value? this[string name] => input(name);
}

/// <summary>
/// The handles of the built-in operations (the roadmap's phase 3), declared on their parameters (<see cref="Parameter.Grips"/>)
/// by what the parameter measures and from where: so the view draws a handle for every one of them by the same rule, and
/// none of it keys on an operation's name. Each works out its place from the inputs alone, and gives none where it can't
/// be told (an input not worked out, a shape with no faces): a handle is never drawn somewhere guessed.
/// </summary>
public static class GripsOf
{
    // ----- Small vector arithmetic, by parts, so nothing rests on which operators Kerf's types have.

    internal static Point3D Plus(Point3D p, Vector3D v) => new(p.X + v.X, p.Y + v.Y, p.Z + v.Z);

    internal static Vector3D Times(Vector3D v, double k) => new(v.X * k, v.Y * k, v.Z * k);

    internal static Vector3D Minus(Point3D a, Point3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    internal static double Dot(Vector3D a, Vector3D b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    internal static Vector3D Cross(Vector3D a, Vector3D b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    internal static double Length(Vector3D v) => Math.Sqrt(Dot(v, v));

    internal static Vector3D? Unit(Vector3D v) => Length(v) is var l && l > 1e-12 ? Times(v, 1 / l) : null;

    private static Vector3D V(Direction3D d) => new(d.X, d.Y, d.Z);

    private static Point3D Middle(BoundingBox box) => box.Center;

    private static double Diagonal(BoundingBox box) => Length(Minus(box.Maximum, box.Minimum));

    // A shape's box, worked out once for a value and kept while the value lives (a value is never changed): the triad
    // asks for it for each of its nine handles, and the view asks for the handles on every change of state and of hover.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Value, StrongBox> Kept = [];

    private sealed class StrongBox(BoundingBox? box)
    {
        public BoundingBox? Box { get; } = box;
    }

    // Read through the box seam (C32): a shape Kerf can't bound has no middle or size to put a handle by, so none.
    private static BoundingBox? BoundsOf(Value? shape) => shape switch
    {
        PartValue or SketchValue or MeshValue or SurfaceValue => Kept.GetValue(shape, v => new StrongBox((v switch
        {
            PartValue p => Boxes.Of(p.Part),
            SketchValue s => Boxes.Of((Shape)s.Sketch.Shape),
            SurfaceValue s => Boxes.Of((Shape)s.Shell),
            _ => Boxes.Of((Shape)((MeshValue)v).Shape),
        }).TryGet(out var box) ? box : null)).Box,
        AssemblyValue a => a.Box.TryGet(out var round) ? round : null, // one part of another assembly, placed whole
        _ => null,
    };

    /// <summary>The middle of a shape's box: where a handle about the shape as a whole sits.</summary>
    public static Point3D? CentreOf(Value? shape) => BoundsOf(shape) is { } box ? Middle(box) : null;

    /// <summary>A shape's size: its box, corner to corner; 0 where that can't be told.</summary>
    public static double SizeOf(Value? shape) => BoundsOf(shape) is { } box ? Diagonal(box) : 0;

    // A grip worked out where every input it reads is known, and none where Kerf refuses an answer (a face with no normal,
    // a box it won't give): a picture of an input, which the node itself judges. A bug in Kerf is said as Kerf's, never
    // passed over as no grip (KerfFaults.Caught, C10).
    internal static IReadOnlyList<Grip> Safely(Func<IReadOnlyList<Grip>> make)
    {
        try
        {
            return make();
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: e is InvalidOperationException or ArgumentException or NotSupportedException or InvalidCastException or Refused, out var threw))
        {
            KerfFaults.Caught(e, threw, "the shape's box and normals, to place its handles");
            return [];
        }
    }

    /// <summary>
    /// An Extrude's Distance: along its profile's normal from the profile's middle, into the material for a cut or an
    /// intersection (as the distance goes), the tip at half the length for a symmetric one (which goes half each way).
    /// </summary>
    public static IReadOnlyList<Grip> ExtrudeDistance(GripInputs i) => Safely(() =>
    {
        var faces = i["profile"] switch
        {
            SketchValue s => s.Sketch.Faces(),
            FacesValue f => f.Faces,
            _ => null,
        };
        if (faces is not { Count: > 0 })
        {
            return [];
        }

        var centres = faces.Select(f => f.Center()).ToList();
        var centre = new Point3D(centres.Average(c => c.X), centres.Average(c => c.Y), centres.Average(c => c.Z));
        if (Unit(faces[0].NormalAt()) is not { } normal)
        {
            return [];
        }

        var symmetric = i["extent"] is ChoiceValue { Choice: "symmetric" };
        var into = i["result"] is ChoiceValue { Choice: "cut" or "intersect" } && !symmetric;
        // Slanted, the arrow leans with it, as the distance is measured along the slant.
        if (i["direction"] is ChoiceValue { Choice: BuiltIn.Slanted } && i["along"] is AxisValue { Axis: var axis })
        {
            normal = FeatureDepth.Slant(faces, axis);
        }

        return [new Grip(GripKind.Along, centre, into ? Times(normal, -1) : normal) { Per = symmetric ? 2 : 1 }];
    });

    /// <summary>
    /// A Fillet's Radius or a Chamfer's Length: across the first edge, at its middle, along the face beside it (a Chamfer's
    /// first face where it has one; else the larger of the two, or where they're the same size the one facing more nearly
    /// up) square to the edge, into that face, the tip where the rounding or the bevel begins on
    /// it. A fillet reaches r / tan(θ / 2) along the face, where the two faces meet at θ (as far as its radius where they
    /// meet square), so its handle moves that much for each millimetre of radius; a chamfer's length is how far it cuts
    /// back along the face.
    /// </summary>
    public static IReadOnlyList<Grip> AcrossEdges(GripInputs i, bool rounded) => Safely(() =>
    {
        if (i["edges"] is not EdgesValue { Edges.Count: > 0, Of: Part solid } edges)
        {
            return [];
        }

        var edge = edges.Edges[0];
        var middle = edge.PositionAt(0.5);
        var beside = solid.Faces().Where(f => f.Edges().Any(e => e.IsSame(edge))).ToList();
        if (beside.Count != 2 || Unit(edge.TangentAt(0.5)) is not { } along)
        {
            return [];
        }

        // The face the size is measured on: a chamfer's first face, where it is one of the two; else the larger of the two
        // (a plate's top, not its narrow side), and where they are the same size, the one facing more nearly up (+Z): a rule
        // of the model, so the handle doesn't jump about as the view turns.
        static double Up(Face f, Point3D at) => f.NormalAt(at).Z;
        var larger = Math.Abs(beside[0].Area - beside[1].Area) > 1e-6 * Math.Max(1, beside[0].Area + beside[1].Area)
            ? (beside[0].Area > beside[1].Area ? 0 : 1)
            : Up(beside[0], middle) >= Up(beside[1], middle) - 1e-9 ? 0 : 1;
        var first = i["face"] is FacesValue { Faces: [var chosen] } && beside.FindIndex(f => f.IsSame(chosen)) is var at && at >= 0 ? at : larger;
        var (on, other) = (beside[first], beside[1 - first]);
        var n1 = on.NormalAt(middle);
        var n2 = other.NormalAt(middle);
        if (Unit(Cross(along, n1)) is not { } into)
        {
            return [];
        }

        // Into the face: towards its middle from the edge.
        if (Dot(into, Minus(on.Center(), middle)) < 0)
        {
            into = Times(into, -1);
        }

        var meet = Math.PI - Math.Acos(Math.Clamp(Dot(n1, n2), -1, 1));
        var per = rounded ? Math.Tan(meet / 2) : 1;
        return per is > 1e-6 and < 1e6 ? [new Grip(GripKind.Across, middle, into) { Per = per }] : [];
    });

    /// <summary>A Move faces' Distance: an arrow out of the first face picked, from the middle of a flat one (as an Extrude's is), or from a
    /// place on a curved one, whose own middle isn't on it.</summary>
    public static IReadOnlyList<Grip> FacesOut(GripInputs i) => Safely(() =>
    {
        if (i["faces"] is not FacesValue { Faces: [var face, ..] })
        {
            return [];
        }

        var flat = face.GeometryKind == GeometryKind.Plane;
        return Unit(flat ? face.NormalAt() : face.NormalAt(0.5, 0.5)) is { } way ? [new Grip(GripKind.Along, flat ? face.Center() : face.PositionAt(0.5, 0.5), way)] : [];
    });

    /// <summary>
    /// An Offset's Distance: across the outline at its first edge's middle, outwards in the sketch's plane (away from the
    /// sketch's middle), as a positive distance grows it.
    /// </summary>
    public static IReadOnlyList<Grip> OffsetDistance(GripInputs i) => Safely(() =>
    {
        if (i["shape"] is not SketchValue { } sketch || sketch.Sketch.Faces() is not { Count: > 0 } faces)
        {
            return [];
        }

        var edge = faces[0].Edges()[0];
        var middle = edge.PositionAt(0.5);
        if (Unit(faces[0].NormalAt()) is not { } normal || Unit(edge.TangentAt(0.5)) is not { } along || Unit(Cross(along, normal)) is not { } outwards)
        {
            return [];
        }

        return [new Grip(GripKind.Across, middle, Dot(outwards, Minus(middle, faces[0].Center())) < 0 ? Times(outwards, -1) : outwards)];
    });

    /// <summary>
    /// A Move's By: three arrows, along X, Y and Z, at the middle of the shape where the move puts it, each writing its own
    /// part of the vector, so dragging one moves the shape along that axis alone; and three squares between them, in XY,
    /// YZ and ZX, each writing two parts at once, so dragging one moves the shape in that plane (the triad's plane squares,
    /// which the view draws only with the triad asked for).
    /// </summary>
    public static IReadOnlyList<Grip> MoveBy(GripInputs i)
    {
        return CentreOf(i["shape"]) is not { } centre || i["by"] is not VectorValue by ? [] : MoveBy(centre, by);
    }

    // The arrows and squares that offset what has its middle at a point.
    private static IReadOnlyList<Grip> MoveBy(Point3D centre, VectorValue by)
    {
        var moved = new Point3D(centre.X + by.X, centre.Y + by.Y, centre.Z + by.Z);
        var (x, y, z) = (new Vector3D(1, 0, 0), new Vector3D(0, 1, 0), new Vector3D(0, 0, 1));
        return
        [
            new Grip(GripKind.Along, new Point3D(moved.X - by.X, moved.Y, moved.Z), x) { Part = "x", Called = "along X" },
            new Grip(GripKind.Along, new Point3D(moved.X, moved.Y - by.Y, moved.Z), y) { Part = "y", Called = "along Y" },
            new Grip(GripKind.Along, new Point3D(moved.X, moved.Y, moved.Z - by.Z), z) { Part = "z", Called = "along Z" },
            // Each square's first part along Zero and its second along Way × Zero: Z × X is Y, X × Y is Z, Y × Z is X.
            new Grip(GripKind.Plane, new Point3D(moved.X - by.X, moved.Y - by.Y, moved.Z), z) { Zero = x, Part = "x", Second = "y", Called = "in XY" },
            new Grip(GripKind.Plane, new Point3D(moved.X, moved.Y - by.Y, moved.Z - by.Z), x) { Zero = y, Part = "y", Second = "z", Called = "in YZ" },
            new Grip(GripKind.Plane, new Point3D(moved.X - by.X, moved.Y, moved.Z - by.Z), y) { Zero = z, Part = "z", Second = "x", Called = "in ZX" },
        ];
    }

    /// <summary>
    /// A Box's sizes (<paramref name="which"/>: length, width or height): an arrow from its middle out along +X or +Y to
    /// the face there, the tip at half the size (a Box is centred across X and Y, so a millimetre of tip is two of size),
    /// and for its height from its base up +Z to its top (or, centred, from its middle, at half). Worked out from its sizes
    /// and its Align alone, so a size dragged holds the others still. Over the box each takes a
    /// press only on its own drawn pixels, as every handle shown unasked does (C17): its faces are picked far more often.
    /// </summary>
    public static IReadOnlyList<Grip> BoxSize(GripInputs i, string which)
    {
        if (i["height"] is not NumberValue height)
        {
            return [];
        }

        var centred = i["align"] is ChoiceValue { Choice: BuiltIn.Centre };
        var middle = new Point3D(0, 0, centred ? 0 : height.Number / 2);
        return which switch
        {
            "length" => [new Grip(GripKind.Along, middle, new Vector3D(1, 0, 0)) { Per = 2 }],
            "width" => [new Grip(GripKind.Along, middle, new Vector3D(0, 1, 0)) { Per = 2 }],
            "height" => [new Grip(GripKind.Along, Point3D.Origin, new Vector3D(0, 0, 1)) { Per = centred ? 2 : 1 }],
            _ => [],
        };
    }

    /// <summary>
    /// A round primitive's Angle (step 4 of docs/kerf-features.md): a ring round Z, nought along +X, at the outside of its
    /// widest part and halfway up it. Asked for while the primitive is whole, as most are, so a plain cylinder has no ring
    /// round it; shown once it is part of one.
    /// </summary>
    public static IReadOnlyList<Grip> PrimitiveTurn(GripInputs i)
    {
        if (i["diameter"] is not NumberValue diameter)
        {
            return [];
        }

        var centred = i["align"] is ChoiceValue { Choice: BuiltIn.Centre };
        // Halfway up, by the size each has: a cylinder's or a cone's height, a ring's tube, a ball's own diameter.
        var tall = ((i["height"] ?? i["tube"] ?? diameter) as NumberValue)?.Number ?? 0;
        // Part of a ball stands by its lowest point, so its middle is lower than the whole one's.
        var middle = i["from-latitude"] is NumberValue from ? -diameter.Number / 2 * Math.Sin(from.Number * Math.PI / 180) : tall / 2;
        var across = Math.Max(diameter.Number, (i["tip"] as NumberValue)?.Number ?? 0);
        return
        [
            new Grip(GripKind.Turn, new Point3D(0, 0, centred ? 0 : middle), new Vector3D(0, 0, 1))
            {
                Zero = new Vector3D(1, 0, 0), Radius = Math.Max(across / 2, 1), Asked = i["angle"] is not NumberValue { Number: < 360 },
            },
        ];
    }

    /// <summary>
    /// An angle about an axis (a Rotate's, a Revolve's, a pattern's round a circle): a ring about the axis where the
    /// shape's middle drops onto it, nought towards that middle (or, where the middle is on the axis, square to it), as
    /// wide as the shape's middle is from the axis, or half the shape's size where that is nearer.
    /// </summary>
    public static IReadOnlyList<Grip> TurnAbout(GripInputs i, string shape) => Safely(() =>
    {
        if (i["axis"] is not AxisValue { Axis: var axis } || CentreOf(i[shape]) is not { } centre || Unit(V(axis.Direction)) is not { } d)
        {
            return [];
        }

        var p = axis.Origin;
        var t = Dot(Minus(centre, p), d);
        var foot = Plus(p, Times(d, t));
        var out_ = Minus(centre, foot);
        var size = Math.Max(SizeOf(i[shape]) / 2, 1);
        // A middle a hair off the axis (a box's bounds carry Kerf's tolerance) is on it: nought square to the axis, by rule,
        // never along a direction a rounding chose.
        var zero = (Length(out_) > size * 1e-6 ? Unit(out_) : null) ?? Unit(Cross(d, Math.Abs(d.Z) < 0.9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0)))!.Value;
        var radius = Length(out_) > size / 4 ? Length(out_) : size;
        return [new Grip(GripKind.Turn, foot, d) { Zero = zero, Radius = radius }];
    });

    /// <summary>A Part's Offset: a Move's arrows and squares (<see cref="MoveBy"/>), about the middle of its shape as it is turned,
    /// which is where the part is.</summary>
    public static IReadOnlyList<Grip> PartOffset(GripInputs i) => Safely(() =>
        TurnedCentre(i) is not { } centre || i["offset"] is not VectorValue by ? [] : MoveBy(centre, by));

    /// <summary>A Part's Angle: a Rotate's ring (<see cref="TurnAbout"/>), carried with the part by its offset, which is made after
    /// the turn, so the ring is round the part where it is seen.</summary>
    public static IReadOnlyList<Grip> PartTurn(GripInputs i) => Safely(() =>
        i["offset"] is not VectorValue by ? [] : [.. TurnAbout(i, "shape").Select(g => g with { From = Plus(g.From, by.ToVector()) })]);

    /// <summary>What a joint's grips are given its size by: half that of the smaller of its two parts, as they stand. No input of the
    /// node's, but the view's to say, and not given while either part isn't placed, when there is nowhere true to draw one.</summary>
    public const string JointSize = " size";

    /// <summary>Which way round the axis the part that moves lies, of the four its frame's X and Y give, in degrees from its X: a turn's nought and
    /// value are drawn there, as a pointer on the other side of a hinge reads as the lid's place and isn't. The view's to say, as the size is.</summary>
    public const string JointSide = " side";

    /// <summary>
    /// One of a joint's values (C35), measured in the frame it is held to, where that part is: an arrow for one that slides, a ring for one
    /// that turns, from where its figure is nought. <paramref name="shown"/> for the figure a free one is shown at.
    /// </summary>
    public static IReadOnlyList<Grip> JointFigure(GripInputs i, string input, bool turns, bool shown) => Safely(() =>
    {
        if (i["against"] is not JointFrameValue { Shown: var frame } || i[JointSize] is not NumberValue { Number: var size } || i["offset"] is not VectorValue offset ||
            i["turn"] is not NumberValue { Number: var turn } || i["type"] is not ChoiceValue { Choice: var type } || (i[input] is null) != shown)
        {
            return [];
        }

        double? Given(string name) => (i[name] as NumberValue)?.Number;
        double Figure(string name) => !BuiltIn.FiguresOf(type).Any(f => f.Input == name) ? 0
            : Given(name) ?? Given($"{name}-shown") ?? Math.Min(Math.Max(0, Given($"{name}-least") ?? double.NegativeInfinity), Given($"{name}-most") ?? double.PositiveInfinity);
        static Vector3D About(Vector3D v, Vector3D axis, double degrees)
        {
            var (x, y, z) = RigidTransform.Rotation((0, 0, 0), (axis.X, axis.Y, axis.Z), degrees).Apply((v.X, v.Y, v.Z));
            return new(x, y, z);
        }

        var (ox, oy, oz) = (V(frame.XDirection), V(frame.YDirection), V(frame.ZDirection));
        Point3D In(double x, double y, double z) => Plus(Plus(Plus(frame.Origin, Times(ox, x + offset.X)), Times(oy, y + offset.Y)), Times(oz, z + offset.Z));
        var (across, up, along) = (Figure("across-x"), Figure("across-y"), Figure("along"));
        // A ball's X turns first, so where its axis is now is where the other two have carried it.
        var grip = input switch
        {
            "along" => new Grip(GripKind.Along, In(0, 0, 0), oz),
            "across-x" => new Grip(GripKind.Along, In(0, up, 0), ox),
            "across-y" => new Grip(GripKind.Along, In(across, 0, 0), oy),
            "turn-x" => new Grip(GripKind.Turn, In(0, 0, 0), About(About(ox, oy, Figure("turn-y")), oz, Figure("turn-z"))) { Zero = About(About(oy, oy, Figure("turn-y")), oz, Figure("turn-z")) },
            "turn-y" => new Grip(GripKind.Turn, In(0, 0, 0), About(oy, oz, Figure("turn-z"))) { Zero = About(oz, oz, Figure("turn-z")) },
            _ => new Grip(GripKind.Turn, In(across, up, along), oz) { Zero = About(ox, oz, type == Joints.Ball ? 0 : turn + (Given(JointSide) ?? 0)) },
        };
        var (least, most) = (Given($"{input}-least"), Given($"{input}-most"));
        if (input is "turn-x" or "turn-y" && Given("tilt-most") is { } tilt)
        {
            // What the other of the two leaves of how far it may tip, cut down to a figure that is within it: cos X cos Y is the cosine of the tip.
            var other = Math.Cos(Figure(input == "turn-x" ? "turn-y" : "turn-x") * Math.PI / 180);
            var part = Math.Cos(tilt * Math.PI / 180) / other;
            most = other <= 0 || part < -1 ? null : part > 1 ? 0 : Math.Floor(Math.Acos(part) * 180 / Math.PI * 100 + 1e-6) / 100;
            least = -most;
        }

        return
        [
            grip with
            {
                Least = least, Most = most,
                Radius = turns ? size : 0, Stands = shown ? Figure(input) : null,
                Snaps = [.. new[] { (least, "its least"), (most, "its most") }.Where(l => l.Item1 is not null).Select(l => new GripSnap(l.Item1!.Value, l.Item2))],
            },
        ];
    });

    private static Point3D? TurnedCentre(GripInputs i)
    {
        if (CentreOf(i["shape"]) is not { } centre || i["axis"] is not AxisValue { Axis: var axis } || i["angle"] is not NumberValue { Number: var angle })
        {
            return null;
        }

        var (x, y, z) = RigidTransform.Rotation((axis.Origin.X, axis.Origin.Y, axis.Origin.Z), (axis.Direction.X, axis.Direction.Y, axis.Direction.Z), angle).Apply((centre.X, centre.Y, centre.Z));
        return new Point3D(x, y, z);
    }

    /// <summary>
    /// A Pattern in a line's Spacing: along its direction from the shape's middle, the tip at the next copy (Between
    /// copies) or the last (First to last), the way a negative spacing turns being the arrow's own.
    /// </summary>
    public static IReadOnlyList<Grip> LineSpacing(GripInputs i) => Safely(() =>
    {
        if (i["direction"] is not AxisValue { Axis: var axis } || CentreOf(i["shape"]) is not { } centre || Unit(V(axis.Direction)) is not { } d)
        {
            return [];
        }

        return [new Grip(GripKind.Along, centre, d)];
    });

    /// <summary>
    /// A point written in (a Line in space's ends): an arrow along each axis with its tip at the point, from as far back as
    /// that figure is, so a figure is dragged as a Move's is.
    /// </summary>
    public static IReadOnlyList<Grip> PointAt(GripInputs i, string name) =>
        i[name] is not VectorValue at ? [] :
        [
            new Grip(GripKind.Along, new Point3D(0, at.Y, at.Z), new Vector3D(1, 0, 0)) { Part = "x", Called = "along X" },
            new Grip(GripKind.Along, new Point3D(at.X, 0, at.Z), new Vector3D(0, 1, 0)) { Part = "y", Called = "along Y" },
            new Grip(GripKind.Along, new Point3D(at.X, at.Y, 0), new Vector3D(0, 0, 1)) { Part = "z", Called = "along Z" },
        ];

    /// <summary>
    /// A distance along a curve (Point along a curve): an arrow from the curve's start, where the curve is one straight
    /// run, so the tip is the point itself. None on a bent one, where no straight arrow would end at the point.
    /// </summary>
    public static IReadOnlyList<Grip> AlongCurve(GripInputs i) => Safely(() =>
    {
        object? given = i["curve"] switch { CurveValue c => c.Segments, EdgesValue e => e.Edges, SketchValue k => k.Sketch, _ => null };
        if (given is null || i["reverse"] is not BooleanValue reverse)
        {
            return [];
        }

        var course = SpaceCurves.CourseOf(given, reverse.Boolean);
        var (from, to) = (course.At(0), course.At(course.Length));
        return !course.Closed && Math.Abs(Length(Minus(to, from)) - course.Length) < 1e-9 * Math.Max(1, course.Length) && Unit(Minus(to, from)) is { } way
            ? [new Grip(GripKind.Along, from, way)]
            : [];
    });

    /// <summary>
    /// A Hole's Depth: from the first point the holes go at, into the target square to the face that point is on, as the
    /// hole itself goes (<see cref="Holes.Locations"/>, the node's own rule: so the arrow runs down the hole whether At is a
    /// sketch, a point or a list). None where the point can't take a hole: the node says why, and no handle is guessed.
    /// </summary>
    public static IReadOnlyList<Grip> HoleDepth(GripInputs i) => Safely(() =>
    {
        if (i["at"] is not { } at || i["target"] is not PartValue { Part: var target } || Holes.PointsOf(at) is not ({ Count: > 0 } points, null) ||
            Holes.Locations(target, [points[0]], at) is not ([var place], null))
        {
            return [];
        }

        // A hole goes down its location's −Z, into the material: inside the part wherever it is seen, so asked for.
        var into = Axis3D.Through(place.Frame.Origin, place.Frame.ZDirection).Direction;
        return [new Grip(GripKind.Along, points[0], new Vector3D(-into.X, -into.Y, -into.Z)) { Asked = true }];
    });

    /// <summary>
    /// A Place against's adjustments (<see cref="Placing"/>): its Turn, a ring about the other face's normal (the axis)
    /// where the face's centre lands, nought along that face's own X, snapping where edges line up; its Slides, arrows
    /// along that face's X and Y, snapping to centred and to edges in line; its Gap, an arrow along the normal, snapping
    /// to touching; its Along, an arrow along the axis, snapping to centred and to ends in line. Worked out from the
    /// faces and the other adjustments as given, so each handle stands where the part is.
    /// </summary>
    public static IReadOnlyList<Grip> Placement(GripInputs i, string which) => Safely(() =>
    {
        if (i["face"] is not FacesValue { Faces.Count: 1 } face || i["against"] is not FacesValue { Faces.Count: 1 } against || i["how"] is not ChoiceValue { Choice: var how })
        {
            return [];
        }

        double Number(string name) => i[name] is NumberValue n ? n.Number : 0;
        var flip = i["flip"] is BooleanValue { Boolean: true };
        var landing = Placing.Land(face.Faces, against.Faces, how, Number("turn"), Number("slide-x"), Number("slide-y"), Number("along"), Number("gap"), flip,
            (i["face-points"] as ChoiceValue)?.Choice, (i["against-points"] as ChoiceValue)?.Choice);
        var at = landing.At;
        static IReadOnlyList<GripSnap> Named(IEnumerable<(double Value, string Name)> named) => [.. named.Select(n => new GripSnap(n.Value, n.Name))];
        Grip Arrow(Vector3D way, double value, IReadOnlyList<GripSnap> snaps) => new(GripKind.Along, Plus(at, Times(way, -value)), way) { Snaps = snaps };
        var turnSnaps = landing.Square.Select(a => new GripSnap(a, how == "axes" ? "square" : "edges in line")).ToList();
        if (!landing.Square.Contains(0))
        {
            turnSnaps.Add(new GripSnap(0, "as it sits"));
        }

        return which switch
        {
            "turn" => [new Grip(GripKind.Turn, at, landing.Normal) { Zero = landing.X, Radius = Math.Max(landing.Size / 2, 1), Snaps = turnSnaps }],
            "slide-x" when how != "axes" => [Arrow(landing.X, Number("slide-x"), Named(landing.AlongX)) with { Called = "along the face's X" }],
            "slide-y" when how != "axes" => [Arrow(landing.Y, Number("slide-y"), Named(landing.AlongY)) with { Called = "along the face's Y" }],
            "gap" when how != "axes" => [Arrow(landing.Normal, Number("gap"), [new GripSnap(0, "touching")])],
            "along" when how == "axes" => [Arrow(landing.Normal, Number("along"), Named(landing.Ends))],
            _ => [],
        };
    });
}
