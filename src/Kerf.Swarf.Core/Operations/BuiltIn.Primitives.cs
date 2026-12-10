using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The primitives (D13 of docs/format-4.md): each stands on the XY plane, centred over the origin, unless its Align says
/// centre, so a new one sits on the bed rather than half through it; and round ones are sized by diameter, the size
/// callipers measure and screws are named by. Kerf takes radii and aligns by its own <see cref="Alignment"/>, which does
/// both placings, so the export writes the same call.
/// </summary>
public static partial class BuiltIn
{
    /// <summary>How a primitive is put against the origin (D13), by key: standing on the XY plane, centred over the origin;
    /// or centred on it.</summary>
    public static ChoiceOption[] PrimitiveAlignments => [new(OnBase, "Base"), new(Centre, "Centre")];

    /// <summary>The Align a new primitive has: standing on the bed, not half through it.</summary>
    public const string OnBase = "base";

    // Align, not Origin (F11): a sketch's origin is a point, and Plane of a face's Origin says where a plane's origin is;
    // this says how the solid sits against the origin, which is another idea, so it has another word (D14). The old name
    // is refused, naming this one (RenamedParameter).
    private static Parameter AlignInput() => ChoiceOf("align", "Align", PrimitiveAlignments, OnBase) with
    {
        Documentation = "Where it sits: Base stands it on the XY plane, centred over the origin, as a part stands on a printer's bed; " +
                        "Centre puts its middle on the origin, as for a tool that should come out of a part on both sides.",
    };

    private static bool Centred(Inputs i) => i.Choice("align") == Centre;

    private static bool Centred(ExportInputs e) => (e.Literal("align") as ChoiceValue)?.Choice == Centre;

    // Kerf's alignment: centred on every axis, or centred across and standing on the least Z.
    private static Alignment AlignmentOf(bool centred) =>
        centred ? new Alignment(Align.Center, Align.Center, Align.Center) : new Alignment(Align.Center, Align.Center, Align.Minimum);

    private static string AlignmentOf(ExportInputs e) =>
        Centred(e) ? "new Alignment(Align.Center, Align.Center, Align.Center)" : "new Alignment(Align.Center, Align.Center, Align.Minimum)";

    private static Operation Box() => new()
    {
        Id = "part.box", DisplayName = "Box", Category = "Primitives", Icon = "box", NameStem = "box",
        Documentation = "A box, standing on the XY plane and centred over the origin, or centred on it.",
        Parameters =
        [
            Length("length", "Length", 10) with { Documentation = "The size along X.", Grips = i => GripsOf.BoxSize(i, "length") },
            Length("width", "Width", 10) with { Documentation = "The size along Y.", Grips = i => GripsOf.BoxSize(i, "width") },
            Length("height", "Height", 10) with { Documentation = "The size along Z.", Grips = i => GripsOf.BoxSize(i, "height") },
            AlignInput(),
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
            Length("diameter", "Diameter", 10) with { Documentation = "The diameter of its round faces: what callipers measure across it." },
            Length("height", "Height", 10) with { Documentation = "The size along Z." },
            AlignInput(),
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
            AlignInput(),
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => new PartValue(new Sphere(i.Number("diameter") / 2, align: AlignmentOf(Centred(i)))),
        Export = e => $"new Sphere({Halved(e["diameter"])}, align: {AlignmentOf(e)})",
    };

    // The Cone's and the Torus's sizes are named for what they now are (F10's review): bottom and top held radii in
    // earlier drafts, and a parameter that changes its meaning changes its name, so text written for the old one is
    // refused, naming the new (BuiltIn.RenamedParameter), and never makes a part half the size.

    private static Operation Cone() => new()
    {
        Id = "part.cone", DisplayName = "Cone", Category = "Primitives", Icon = "cone", NameStem = "cone",
        Documentation = "A cone along Z, standing on the XY plane and centred over the origin, or centred on it: sized by its diameter at the " +
                        "bottom and its tip's diameter at the top; a tip of 0 comes to a point, more makes a frustum.",
        Parameters =
        [
            Length("diameter", "Diameter", 20) with { Documentation = "The diameter at the bottom, where it stands: what callipers measure across its base." },
            SignedLength("tip", "Tip diameter", 0) with { Minimum = 0, Documentation = "The diameter at the top: 0 comes to a point; more cuts it off flat." },
            Length("height", "Height", 20) with { Documentation = "The size along Z." },
            AlignInput(),
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => i.Number("diameter") == 0 && i.Number("tip") == 0
            ? new ErrorValue("swarf.wrong-argument", "A cone needs a diameter at one end at least.")
            : new PartValue(new Kerf.Modeling.Cone(i.Number("diameter") / 2, i.Number("tip") / 2, i.Number("height"), align: AlignmentOf(Centred(i)))),
        Export = e => $"new Cone({Halved(e["diameter"])}, {Halved(e["tip"])}, {e["height"]}, align: {AlignmentOf(e)})",
    };

    private static Operation Torus() => new()
    {
        Id = "part.torus", DisplayName = "Torus", Category = "Primitives", Icon = "donut", NameStem = "torus",
        Documentation = "A ring round Z, lying on the XY plane over the origin, or centred on it: sized as callipers measure it, by its " +
                        "outside diameter and its tube's diameter.",
        Parameters =
        [
            Length("diameter", "Diameter", 48) with { Documentation = "The outside diameter: across the whole ring, from outside edge to outside edge." },
            Length("tube", "Tube diameter", 8) with { Documentation = "The tube's diameter: how thick the ring is. Less than half the outside diameter, so there is a hole." },
            AlignInput(),
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => i.Number("tube") * 2 >= i.Number("diameter")
            ? new ErrorValue("swarf.wrong-argument", $"A tube {NumberValue.Format(i.Number("tube"))} mm across is too thick for a ring " +
                                                     $"{NumberValue.Format(i.Number("diameter"))} mm across: it would fill the hole in the middle.")
            {
                Try = $"Make the outside diameter more than twice the tube's ({NumberValue.Format(i.Number("tube") * 2)} mm), or the tube thinner. " +
                      "For a ring with no hole, a Sphere or a Cylinder with rounded edges may be what you want.",
            }
            // Kerf's radii: to the middle of the tube, and the tube's own.
            : new PartValue(new Kerf.Modeling.Torus((i.Number("diameter") - i.Number("tube")) / 2, i.Number("tube") / 2, align: AlignmentOf(Centred(i)))),
        Export = e => $"new Torus({TorusMajor(e["diameter"], e["tube"])}, {Halved(e["tube"])}, align: {AlignmentOf(e)})",
    };

    /// <summary>Kerf's major radius, from the middle of a torus to the middle of its tube, from its outside diameter and
    /// its tube's, readably: a figure where both are figures.</summary>
    private static string TorusMajor(string diameter, string tube)
    {
        static double? Figure(string x) =>
            double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;
        static string Term(string x) => x.All(c => char.IsLetterOrDigit(c) || c is '.' or '_') ? x : $"({x})";
        return Figure(diameter) is { } d && Figure(tube) is { } t ? Results.CSharp((d - t) / 2) : $"({Term(diameter)} - {Term(tube)}) / 2";
    }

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
            AlignInput(),
        ],
        Output = ValueKind.Part,
        Chain = Chain.None,
        Evaluate = i => i.Number("top") > i.Number("length")
            ? new ErrorValue("swarf.wrong-argument", "The top can't be longer than the length.")
            : new PartValue(new Kerf.Modeling.Wedge(i.Number("length"), i.Number("height"), i.Number("width"), (0, 0), (i.Number("top"), i.Number("width")),
                Placement.Rotation(Angle.FromDegrees(90), Angle.FromDegrees(0), Angle.FromDegrees(0)), Centred(i) ? AlignmentOf(true) : new Alignment(Align.Center, Align.Minimum, Align.Center))),
        Export = e => $"new Wedge({e["length"]}, {e["height"]}, {e["width"]}, (0, 0), ({e["top"]}, {e["width"]}), Placement.Rotation(Angle.FromDegrees(90), Angle.FromDegrees(0), Angle.FromDegrees(0)), " +
                      $"{(Centred(e) ? AlignmentOf(e) : "new Alignment(Align.Center, Align.Minimum, Align.Center)")})",
    };

    /// <summary>Half a C# expression, readably: the radius Kerf takes, from a diameter.</summary>
    private static string Halved(string expression) =>
        double.TryParse(expression, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
            ? Results.CSharp(x / 2)
            : expression.All(c => char.IsLetterOrDigit(c) || c is '.' or '_') ? $"{expression} / 2" : $"({expression}) / 2";
}
