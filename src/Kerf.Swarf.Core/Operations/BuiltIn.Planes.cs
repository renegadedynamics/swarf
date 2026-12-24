using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Planes and axes (D10 of docs/format-4.md): operations that make them, written in where a plane or an axis goes, or as
/// nodes of their own (a work plane is a named <c>plane.…</c> node). Where a plane goes a flat face may be given, and
/// where an axis goes a straight edge or a round face (<see cref="Planes.Convert"/>), so these are for what that can't
/// say: a plane moved along its normal, a face's plane with its origin at the face's centre, an axis moved to pass
/// through a point. Each is a source: it has no lead and no base (D1).
/// </summary>
public static partial class BuiltIn
{
    /// <summary>The palette's category for planes and axes.</summary>
    public const string PlanesCategory = "Planes and axes";

    private static IEnumerable<Operation> PlanesAndAxes() =>
        [PlaneOffset(), PlaneOfFace(), PlaneBetween(), PlaneOfSketch(), AxisOfEdge(), AxisOfFace(), AxisThrough(), AxisAlong(), AxisOfSketch()];

    private static Operation PlaneBetween() => new()
    {
        Id = "plane.between", DisplayName = "Plane between two faces", Category = PlanesCategory, Icon = "layers-2", NameStem = "plane",
        Documentation = "The plane midway between two flat faces that are parallel: a plate's top and bottom, a slot's two sides. Mirror a half " +
                        "part about it to make it symmetric, or split it there. It faces as the first face does, and follows both faces as the " +
                        "model changes.",
        Parameters =
        [
            new Parameter("faces", "Faces", ValueKind.Faces) { Picking = "the plane lies midway between", Documentation = "Two flat, parallel faces: pick both in the view." },
        ],
        Output = ValueKind.Plane,
        Chain = Chain.None,
        Evaluate = i => About(Planes.PlaneBetween(i.Faces("faces").Faces, "Faces"), "faces"),
        Export = e => $"PlaneBetween({e["faces"]})",
    };

    private static Operation PlaneOfSketch() => new()
    {
        Id = "plane.of-sketch", DisplayName = "Plane of a sketch", Category = PlanesCategory, Icon = "square-dashed", NameStem = "plane",
        Documentation = "The plane a sketch is drawn on, with its origin and its X and Y, carried with the sketch wherever it goes (placed, moved " +
                        "or turned), so what is mirrored about it follows the sketch.",
        Parameters = [SketchInput("sketch", "Sketch") with { Documentation = "The sketch whose plane it is." }],
        Output = ValueKind.Plane,
        Chain = Chain.None,
        Evaluate = i => i["sketch"] is SketchValue { Frame: { } plane } ? new PlaneValue(plane) : NoOwnPlane("plane"),
        Export = e => e.Frame("sketch") ?? throw new Kerf.Swarf.Core.Export.ExportException(Kerf.Swarf.Core.Export.ExportException.Unwritten, FrameNotFollowed("Plane of a sketch")),
    };

    // A sketch made of sketches on different planes, or regions of curves that are no sketch, has no plane of its own (D10).
    private static ErrorValue NoOwnPlane(string what) =>
        new(NoSketchPlane, $"The sketch has no plane of its own to take its {what} from: it is made of sketches on different planes, or of curves whose " +
                           "own planes aren't kept.")
        {
            Input = "sketch",
            Try = "Give a sketch drawn on one plane (a Sketch, or one placed, moved or turned), or give the plane or the axis itself.",
        };

    private static string FrameNotFollowed(string what) =>
        $"{what}: the C# export can't follow the sketch's plane here: it follows a Sketch's or a Text's, through Place, Move, Rotate, Offset, Round " +
        "corners, Regions and a Join, Cut or Intersect of two sketches, and through a group's or a list's own nodes, but not a function's input or result, " +
        "a loop's pass or a branch. Give the plane or the axis itself to export it.";

    private static ChoiceOption[] SketchParts => [new("vertical", "Its vertical"), new("horizontal", "Its horizontal")];

    private static Operation AxisOfSketch() => new()
    {
        Id = "axis.of-sketch", DisplayName = "Axis of a sketch", Category = PlanesCategory, Icon = "pencil", NameStem = "axis",
        Documentation = "One of a sketch's own axes: its vertical (its Y through its origin) or its horizontal (its X), worked out from the sketch's " +
                        "plane as it is now, so a pattern turned about it follows the sketch onto another plane. " + Turning,
        Parameters =
        [
            SketchInput("sketch", "Sketch") with { Documentation = "The sketch whose axis it is." },
            ChoiceOf("part", "Which", SketchParts, "vertical") with { Documentation = "Its vertical, along its Y, or its horizontal, along its X." },
        ],
        Output = ValueKind.Axis,
        Chain = Chain.None,
        Evaluate = i => i["sketch"] is SketchValue { Frame: { } plane }
            ? new AxisValue(Planes.OwnAxis(plane, i.Choice("part") == "vertical" ? Graphs.SketchFrame.VerticalName : Graphs.SketchFrame.HorizontalName))
            : NoOwnPlane("axis"),
        Export = e => $"SketchAxis({e.Frame("sketch") ?? throw new Kerf.Swarf.Core.Export.ExportException(Kerf.Swarf.Core.Export.ExportException.Unwritten, FrameNotFollowed("Axis of a sketch"))}, vertical: " +
                      $"{((e.Literal("part") as ChoiceValue)?.Choice == "horizontal" ? "false" : "true")})",
    };

    private static Operation AxisAlong() => new()
    {
        Id = "axis.along", DisplayName = "Axis along a direction", Category = PlanesCategory, Icon = "arrow-right", NameStem = "axis",
        Documentation = "The line through a point along a direction: (1, 1, 0) through the origin, to pattern along a diagonal, or to turn copies " +
                        "about a line no edge gives. It points the way the direction is given. " + Turning,
        Parameters =
        [
            new Parameter("point", "Point", ValueKind.Vector) { Default = new VectorValue(0, 0, 0), Documentation = "A point it passes through, from the origin." },
            new Parameter("direction", "Direction", ValueKind.Vector) { Default = new VectorValue(1, 1, 0), Documentation = "Which way it runs; only its way counts, not its length." },
        ],
        Output = ValueKind.Axis,
        Chain = Chain.None,
        Evaluate = i =>
        {
            var (p, d) = (i.Vector("point"), i.Vector("direction"));
            return Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z) < 1e-9
                ? new ErrorValue("swarf.no-direction", "The Direction is (0, 0, 0), which points no way.") { Input = "direction", Try = "Give the way the axis runs: (1, 0, 0) along X." }
                : new AxisValue(Axis3D.Through(new Point3D(p.X, p.Y, p.Z), d.ToVector()));
        },
        Export = e => $"AxisAlong({e["point"]}, {e["direction"]})",
    };

    /// <summary>A plane parameter, a standard plane by default (D10): one flat face may be given instead.</summary>
    private static Parameter PlaneInput(string name, string display, string key) =>
        new(name, display, ValueKind.Plane) { Default = PlaneValue.Named(key) };

    /// <summary>An axis parameter, a standard axis by default (D10): a straight edge or a round face may be given.</summary>
    private static Parameter AxisInput(string name, string display, string key) =>
        new(name, display, ValueKind.Axis) { Default = AxisValue.Named(key) };

    /// <summary>What the guide says of the way a turn about an axis goes, and which way a derived axis points (D10):
    /// stated, so a maker who wants the other way knows how to have it.</summary>
    internal const string Turning = "A positive angle turns anticlockwise, seen from the axis's tip. X, Y and Z point along +X, +Y and +Z; an " +
                                    "axis picked from an edge or a face points up (+Z), or for a level one towards +X, or else +Y, and keeps that way " +
                                    "when the model changes. For the other way, turn it round or give a negative angle.";

    /// <summary>The operations that take an axis from an edge and from a face, and say which way along it is meant.</summary>
    public const string AxisOfEdgeId = "axis.of-edge", AxisOfFaceId = "axis.of-face";

    /// <summary>The input of those that says which way.</summary>
    public const string AxisPoints = "points";

    /// <summary>What an axis of an edge or a face is taken from: the input's name; null for any other operation.</summary>
    public static string? AxisFrom(string operation) => operation switch
    {
        AxisOfEdgeId => "edge",
        AxisOfFaceId => "face",
        _ => null,
    };

    /// <summary>
    /// The input that says which way along its line an edge or a face given for another input points, on an operation that has one
    /// (<see cref="KeptWays"/>): an Axis of an edge's or of a face's Points, and Place against's two for Axes in line. Null where the
    /// input's way isn't asked. An axis input itself has none: an edge given there is written in as an Axis of an edge.
    /// </summary>
    public static string? WayBeside(string operation, string? input) => (operation, input) switch
    {
        (AxisOfEdgeId, "edge") or (AxisOfFaceId, "face") => AxisPoints,
        (PlaceAgainst, "face") => PlaceFacePoints,
        (PlaceAgainst, "against") => PlaceAgainstPoints,
        _ => null,
    };

    // Filled when the edge or the face is picked, and never guessed where it isn't: without it the axis is refused, by what the line is
    // now, so it can't be one of the inputs that are simply missing.
    private static Parameter AxisWay(string what) => new(AxisPoints, "Points", ValueKind.Choice)
    {
        Choices = WayChoices, Optional = true, NotGiven = "not given: refused, saying which to choose",
        Documentation = $"Which of the two ways along it the axis points: the one nearer X, Y or Z, plus or minus. Picking {what} sets it, and it is kept as the " +
                        $"model changes. Where the line comes within {NumberValue.Format(KeptWays.Least)}° of square to it, it can't be told any more, and the axis says so.",
    };

    // The axis refused by its way is refused at Points; by what it was given, there.
    private static Value WayOf(Value axis, string input) => axis is ErrorValue error ? error with { Input = error.Code == KeptWays.BadAxis ? AxisPoints : input } : axis;

    private static string? Way(Inputs i) => i.Given(AxisPoints) ? i.Choice(AxisPoints) : null;

    private static string Way(ExportInputs e, string input = AxisPoints) =>
        e.Literal(input) is ChoiceValue { Choice: var way } ? Results.String(way) : e.Given(input) ? e[input] : "null";

    /// <summary>What the guide and the inspector say of a plane parameter's normals, which are Kerf's.</summary>
    private const string Normals = "XY's normal is +Z, XZ's is −Y and YZ's is +X, as Kerf has them; a face's is out of the solid.";

    private static Operation PlaneOffset() => new()
    {
        Id = "plane.offset", DisplayName = "Offset plane", Category = PlanesCategory, Icon = "layers", NameStem = "plane",
        Documentation = "A plane moved along its normal by a distance: XY + 5 mm, or a face's plane moved off it. Name it to use it as a work " +
                        "plane in several nodes. " + Normals,
        Parameters =
        [
            PlaneInput("plane", "Plane", "XY") with { Documentation = "The plane to move: a standard plane, a plane node, or one flat face." },
            SignedLength("distance", "Distance", 10) with { Documentation = "How far along its normal; negative goes the other way." },
        ],
        Output = ValueKind.Plane,
        Chain = Chain.None,
        Evaluate = i => new PlaneValue(i.Plane("plane").Offset(i.Number("distance"))),
        Export = e => $"{e["plane"]}.Offset({e["distance"]})",
    };

    private static ChoiceOption[] Origins => [new("model", "The model's origin"), new(Centre, "The face's centre")];

    private static Operation PlaneOfFace() => new()
    {
        Id = "plane.of-face", DisplayName = "Plane of a face", Category = PlanesCategory, Icon = "scan-line", NameStem = "plane",
        Documentation = "The plane of one flat face, by Swarf's rule for a face's frame: its normal out of the solid; X along the model's X on a " +
                        "face nearer flat than upright, else Y up the model's Z. Its origin is the model's origin dropped onto the plane, or the " +
                        "face's centre. Where a plane goes a face can be given as it is; this is for the face's centre, or a work plane named once.",
        Parameters =
        [
            new Parameter("face", "Face", ValueKind.Faces) { Documentation = "One flat face: pick it in the view." },
            ChoiceOf("origin", "Origin", Origins, "model") with
            {
                Documentation = "Where the plane's origin is: the model's origin dropped onto the plane, which doesn't move when the face is resized, " +
                                "or the face's centre, which does.",
            },
        ],
        Output = ValueKind.Plane,
        Chain = Chain.None,
        Evaluate = i =>
        {
            var faces = i.Faces("face").Faces;
            var plane = About(Planes.PlaneOf(faces, "Face"), "face");
            return plane is PlaneValue frame && i.Choice("origin") == Centre ? new PlaneValue(frame.Plane.WithOrigin(faces[0].Center())) : plane;
        },
        Export = e => (e.Literal("origin") as ChoiceValue)?.Choice == Centre ? $"FaceCentre({e["face"]})" : $"FaceFrame({e["face"]})",
    };

    // A refusal of what an input was given, said to be about that input (by its name), so the inspector shows it there.
    private static Value About(Value value, string input) => value is ErrorValue error ? error with { Input = input } : value;

    private static Operation AxisOfEdge() => new()
    {
        Id = AxisOfEdgeId, DisplayName = "Axis of an edge", Category = PlanesCategory, Icon = "move-right", NameStem = "axis",
        Documentation = "The axis along one straight edge. An edge picked where an axis goes is one of these, written in there; as a node it has a name, to use in " +
                        "several. " + Turning,
        Parameters = [new Parameter("edge", "Edge", ValueKind.Edges) { Documentation = "One straight edge: pick it in the view." }, AxisWay("the edge")],
        Output = ValueKind.Axis,
        Chain = Chain.None,
        Evaluate = i => WayOf(Planes.AxisOfEdges(i.Edges("edge").Edges, "Edge", Way(i)), "edge"),
        Export = e => $"EdgeAxis({e["edge"]}, {Way(e)})",
    };

    private static Operation AxisOfFace() => new()
    {
        Id = AxisOfFaceId, DisplayName = "Axis of a face", Category = PlanesCategory, Icon = "circle-dot", NameStem = "axis",
        Documentation = "The axis of one cylinder's or cone's face (a hole's, a boss's, a shaft's), or one flat face's normal, the line square to " +
                        "it through its centre. A face picked where an axis goes is one of these, written in there; as a node it has a name, to use in several. " + Turning,
        Parameters = [new Parameter("face", "Face", ValueKind.Faces) { Documentation = "One cylinder's or cone's face, or one flat face: pick it in the view." }, AxisWay("the face")],
        Output = ValueKind.Axis,
        Chain = Chain.None,
        Evaluate = i => WayOf(Planes.AxisOfFaces(i.Faces("face").Faces, "Face", Way(i)), "face"),
        Export = e => $"FaceAxis({e["face"]}, {Way(e)})",
    };

    private static Operation AxisThrough() => new()
    {
        Id = "axis.through", DisplayName = "Axis through a point", Category = PlanesCategory, Icon = "move-3d", NameStem = "axis",
        Documentation = "An axis moved, keeping its direction, to pass through a point: Z through (20, 0, 0) mm, to turn a part about a line " +
                        "beside it. " + Turning,
        Parameters =
        [
            AxisInput("axis", "Axis", "Z") with { Documentation = "The axis to move: a standard axis, an axis node, a straight edge or a round face." },
            new Parameter("point", "Point", ValueKind.Vector)
            {
                Default = new VectorValue(10, 0, 0),
                Documentation = "A point it passes through, from the origin.",
            },
        ],
        Output = ValueKind.Axis,
        Chain = Chain.None,
        Evaluate = i =>
        {
            var p = i.Vector("point");
            return new AxisValue(i.Axis("axis").WithOrigin(new Point3D(p.X, p.Y, p.Z)));
        },
        Export = e => $"AxisThrough({e["axis"]}, {e["point"]})",
    };
}
