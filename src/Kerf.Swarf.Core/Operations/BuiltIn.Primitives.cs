using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The primitives (D13 of docs/format-4.md): each stands on the XY plane, centred over the origin, unless its Origin says
/// centre, so a new one sits on the bed rather than half through it; and round ones are sized by diameter, the size
/// calipers measure and screws are named by. Kerf takes radii and aligns by its own <see cref="Alignment"/>, which does
/// both placings, so the export writes the same call.
/// </summary>
public static partial class BuiltIn
{
    /// <summary>Where a primitive is put (D13), by key: standing on the XY plane, centred over the origin; or centred on it.</summary>
    public static ChoiceOption[] PrimitiveOrigins => [new(OnBase, "Base"), new(Centre, "Centre")];

    /// <summary>The Origin a new primitive has: standing on the bed, not half through it.</summary>
    public const string OnBase = "base";

    private static Parameter OriginInput() => ChoiceOf("origin", "Origin", PrimitiveOrigins, OnBase) with
    {
        Documentation = "Where it sits: Base stands it on the XY plane, centred over the origin, as a part stands on a printer's bed; " +
                        "Centre puts its middle on the origin, as for a tool that should go through a part both ways.",
    };

    private static bool Centred(Inputs i) => i.Choice("origin") == Centre;

    private static bool Centred(ExportInputs e) => (e.Literal("origin") as ChoiceValue)?.Choice == Centre;

    // Kerf's alignment: centred on every axis, or centred across and standing on the least Z.
    private static Alignment AlignmentOf(bool centred) =>
        centred ? new Alignment(Align.Center, Align.Center, Align.Center) : new Alignment(Align.Center, Align.Center, Align.Min);

    private static string AlignmentOf(ExportInputs e) =>
        Centred(e) ? "new Alignment(Align.Center, Align.Center, Align.Center)" : "new Alignment(Align.Center, Align.Center, Align.Min)";

    private static Operation Box() => new()
    {
        Id = "part.box", DisplayName = "Box", Category = "Primitives", Icon = "box", NameStem = "box",
        Documentation = "A box, standing on the XY plane and centred over the origin, or centred on it.",
        Parameters =
        [
            Length("length", "Length", 10) with { Documentation = "The size along X." },
            Length("width", "Width", 10) with { Documentation = "The size along Y." },
            Length("height", "Height", 10) with { Documentation = "The size along Z." },
            OriginInput(),
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => new PartValue(new Box(i.Number("length"), i.Number("width"), i.Number("height"), align: AlignmentOf(Centred(i)))),
        Export = e => $"new Box({e["length"]}, {e["width"]}, {e["height"]}, align: {AlignmentOf(e)})",
    };

    private static Operation Cylinder() => new()
    {
        Id = "part.cylinder", DisplayName = "Cylinder", Category = "Primitives", Icon = "cylinder", NameStem = "cylinder",
        Documentation = "A cylinder along Z, standing on the XY plane and centred over the origin, or centred on it.",
        Parameters =
        [
            Length("diameter", "Diameter", 10) with { Documentation = "The diameter of its round faces: what calipers measure across it." },
            Length("height", "Height", 10) with { Documentation = "The size along Z." },
            OriginInput(),
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => new PartValue(new Cylinder(i.Number("diameter") / 2, i.Number("height"), align: AlignmentOf(Centred(i)))),
        Export = e => $"new Cylinder({Halved(e["diameter"])}, {e["height"]}, align: {AlignmentOf(e)})",
    };

    private static Operation Sphere() => new()
    {
        Id = "part.sphere", DisplayName = "Sphere", Category = "Primitives", Icon = "circle", NameStem = "sphere",
        Documentation = "A sphere, resting on the XY plane over the origin, or centred on it.",
        Parameters =
        [
            Length("diameter", "Diameter", 10) with { Documentation = "The sphere's diameter." },
            OriginInput(),
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => new PartValue(new Sphere(i.Number("diameter") / 2, align: AlignmentOf(Centred(i)))),
        Export = e => $"new Sphere({Halved(e["diameter"])}, align: {AlignmentOf(e)})",
    };

    private static Operation Cone() => new()
    {
        Id = "part.cone", DisplayName = "Cone", Category = "Primitives", Icon = "cone", NameStem = "cone",
        Documentation = "A cone along Z, standing on the XY plane and centred over the origin, or centred on it: a top diameter of 0 comes " +
                        "to a point; more makes a frustum.",
        Parameters =
        [
            Length("bottom", "Bottom diameter", 20) with { Documentation = "The diameter at the bottom." },
            SignedLength("top", "Top diameter", 0) with { Minimum = 0, Documentation = "The diameter at the top: 0 comes to a point." },
            Length("height", "Height", 20) with { Documentation = "The size along Z." },
            OriginInput(),
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => i.Number("bottom") == 0 && i.Number("top") == 0
            ? new ErrorValue("swarf.wrong-argument", "A cone needs a diameter at one end at least.")
            : new PartValue(new Kerf.Modeling.Cone(i.Number("bottom") / 2, i.Number("top") / 2, i.Number("height"), align: AlignmentOf(Centred(i)))),
        Export = e => $"new Cone({Halved(e["bottom"])}, {Halved(e["top"])}, {e["height"]}, align: {AlignmentOf(e)})",
    };

    private static Operation Torus() => new()
    {
        Id = "part.torus", DisplayName = "Torus", Category = "Primitives", Icon = "donut", NameStem = "torus",
        Documentation = "A ring round Z, lying on the XY plane over the origin, or centred on it: the ring's diameter, through the middle " +
                        "of the tube, and the tube's own.",
        Parameters =
        [
            Length("ring", "Ring diameter", 40) with { Documentation = "Across the ring, through the middle of the tube." },
            Length("tube", "Tube diameter", 8) with { Documentation = "The tube's diameter, less than the ring's." },
            OriginInput(),
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => i.Number("tube") >= i.Number("ring")
            ? new ErrorValue("swarf.wrong-argument", "The tube's diameter must be less than the ring's, or the ring would pass through itself.")
            : new PartValue(new Kerf.Modeling.Torus(i.Number("ring") / 2, i.Number("tube") / 2, align: AlignmentOf(Centred(i)))),
        Export = e => $"new Torus({Halved(e["ring"])}, {Halved(e["tube"])}, align: {AlignmentOf(e)})",
    };

    /// <summary>A ramp, Z up: Kerf's Wedge, which narrows along Y, turned so it narrows towards Z. Kerf aligns before it
    /// turns, so standing on the XY plane is the least Y before the turn, which becomes the least Z.</summary>
    private static Operation Wedge() => new()
    {
        Id = "part.wedge", DisplayName = "Wedge", Category = "Primitives", Icon = "triangle-right", NameStem = "wedge",
        Documentation = "A ramp, standing on the XY plane and centred over the origin, or centred on it: length along X, width along Y, " +
                        "height along Z, its top the top length long, from the -X end (0 for a sharp ramp, the length for a box).",
        Parameters =
        [
            Length("length", "Length", 40) with { Documentation = "The size along X: the bottom's length." },
            Length("width", "Width", 10) with { Documentation = "The size along Y." },
            Length("height", "Height", 20) with { Documentation = "The size along Z." },
            SignedLength("top", "Top length", 0) with { Minimum = 0, Documentation = "How long the top is, from the -X end: 0 comes to an edge." },
            OriginInput(),
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => i.Number("top") > i.Number("length")
            ? new ErrorValue("swarf.wrong-argument", "The top can't be longer than the length.")
            : new PartValue(new Kerf.Modeling.Wedge(i.Number("length"), i.Number("height"), i.Number("width"), 0, 0, i.Number("top"), i.Number("width"),
                new Rotation(90, 0, 0), Centred(i) ? AlignmentOf(true) : new Alignment(Align.Center, Align.Min, Align.Center))),
        Export = e => $"new Wedge({e["length"]}, {e["height"]}, {e["width"]}, 0, 0, {e["top"]}, {e["width"]}, new Rotation(90, 0, 0), " +
                      $"{(Centred(e) ? AlignmentOf(e) : "new Alignment(Align.Center, Align.Min, Align.Center)")})",
    };

    /// <summary>Half a C# expression, readably: the radius Kerf takes, from a diameter.</summary>
    private static string Halved(string expression) =>
        double.TryParse(expression, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
            ? Results.CSharp(x / 2)
            : expression.All(c => char.IsLetterOrDigit(c) || c is '.' or '_') ? $"{expression} / 2" : $"({expression}) / 2";
}
