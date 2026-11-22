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

    private static IEnumerable<Operation> PlanesAndAxes() => [PlaneOffset(), PlaneOfFace(), AxisOfEdge(), AxisOfFace(), AxisThrough()];

    /// <summary>A plane parameter, a standard plane by default (D10): one flat face may be given instead.</summary>
    private static Parameter PlaneInput(string name, string display, string key) =>
        new(name, display, ValueKind.Plane) { Default = PlaneValue.Named(key) };

    /// <summary>An axis parameter, a standard axis by default (D10): a straight edge or a round face may be given.</summary>
    private static Parameter AxisInput(string name, string display, string key) =>
        new(name, display, ValueKind.Axis) { Default = AxisValue.Named(key) };

    /// <summary>What the guide says of the way a turn about an axis goes, and which way a derived axis points (D10):
    /// stated, so a maker who wants the other way knows to give a negative angle.</summary>
    internal const string Turning = "A positive angle turns anticlockwise, seen from the axis's tip. X, Y and Z point along +X, +Y and +Z; an " +
                                    "axis from an edge or a round face points up (+Z), or for a level one towards +X, or else +Y, however the " +
                                    "model was built. For the other way, give a negative angle.";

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
        Id = "axis.of-edge", DisplayName = "Axis of an edge", Category = PlanesCategory, Icon = "move-right", NameStem = "axis",
        Documentation = "The axis along one straight edge. Where an axis goes an edge can be given as it is; this names it once, to use in " +
                        "several nodes. " + Turning,
        Parameters = [new Parameter("edge", "Edge", ValueKind.Edges) { Documentation = "One straight edge: pick it in the view." }],
        Output = ValueKind.Axis,
        Chain = Chain.None,
        Evaluate = i => About(Planes.AxisOfEdges(i.Edges("edge").Edges, "Edge"), "edge"),
        Export = e => $"EdgeAxis({e["edge"]})",
    };

    private static Operation AxisOfFace() => new()
    {
        Id = "axis.of-face", DisplayName = "Axis of a round face", Category = PlanesCategory, Icon = "circle-dot", NameStem = "axis",
        Documentation = "The axis of one cylinder's or cone's face: a hole's, a boss's, a shaft's. Where an axis goes a round face can be given " +
                        "as it is; this names it once, to use in several nodes. " + Turning,
        Parameters = [new Parameter("face", "Face", ValueKind.Faces) { Documentation = "One cylinder's or cone's face: pick it in the view." }],
        Output = ValueKind.Axis,
        Chain = Chain.None,
        Evaluate = i => About(Planes.AxisOfFaces(i.Faces("face").Faces, "Face"), "face"),
        Export = e => $"FaceAxis({e["face"]})",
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
            return new AxisValue(i.Axis("axis").WithPosition(new Point3D(p.X, p.Y, p.Z)));
        },
        Export = e => $"AxisThrough({e["axis"]}, {e["point"]})",
    };
}
