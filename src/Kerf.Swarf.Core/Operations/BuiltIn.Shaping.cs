using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Draft, thicken and split (owner's order, 16 November 2026): Kerf's operations that reshape a solid or make one from
/// faces. Draft and split change the solid they're given, as fillet does; thicken makes a new solid, with C22's Result
/// and Target.
/// </summary>
public static partial class BuiltIn
{
    private static IEnumerable<Operation> Shaping() => [Draft(), Thicken(), Split()];

    private static ChoiceOption[] Thickenings => [new("out", "Out"), new("in", "In"), new("both-ways", "Both ways")];

    private static ChoiceOption[] Keeps => [new("top", "Top"), new("bottom", "Bottom"), new("both", "Both")];

    private static Keep KeepOf(string key) => key switch
    {
        "top" => Keep.Top,
        "bottom" => Keep.Bottom,
        "both" => Keep.Both,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Not a side to keep."),
    };

    /// <summary>
    /// Faces of a solid tilted by an angle about where they cross a neutral plane, so a mould lets go of the part: Kerf's
    /// Draft. A positive angle narrows the solid going the way the plane faces (up, for XY).
    /// </summary>
    private static Operation Draft() => new()
    {
        Id = "op.draft", DisplayName = "Draft", Category = "Features", Icon = "triangle-dashed", NameStem = "drafted",
        Documentation = "Tilts faces of a solid by an angle, so it comes out of a mould or a print bed: each face turns about where it crosses " +
                        "the neutral plane (a standard plane, moved along its normal if need be, a plane node, or a flat face). A positive angle " +
                        "narrows the solid going the way the plane faces: up for XY, -Y for XZ, +X for YZ, out of the solid for a face. Flat, " +
                        "cylindrical and conical faces only.",
        Parameters =
        [
            new Parameter("faces", "Faces", ValueKind.Faces)
            {
                Verb = "draft", NothingChosen = "nothing is drafted",
                Documentation = "The faces to tilt, and so the solid: pick a solid's sides. A new node has none chosen; the faces halfway up (a block's sides) are offered first.",
                Suggestions = [Selection.SelectorSteps.Of([Selection.GroupStep.AlongAxis(Selection.SelectorStep.Axis("Z"), 1)])],
            },
            new Parameter("angle", "Angle", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(3, Dimension.Angle), Minimum = -89, Maximum = 89,
                Documentation = "How far each face tilts; negative widens instead.",
            },
            PlaneInput("plane", "Neutral plane", "XY") with
            {
                Documentation = "Where the faces keep their place: they turn about it. XY, moved up or down (XY - 5 mm), or the solid's bottom face.",
            },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("faces", carriesOn: "faces"),
        Evaluate = i =>
        {
            if (i.Number("angle") == 0)
            {
                return new ErrorValue("swarf.zero-angle", "The angle can't be zero: nothing would be drafted.");
            }

            try
            {
                return OfSolid(i.Faces("faces"), "A draft tilts",
                    solid => Results.From(Kerf.Modeling.Operations.Draft(solid, i.Faces("faces").Faces, i.Plane("plane"), i.Number("angle"))));
            }
            catch (ArgumentException e)
            {
                // A sphere's or a spline's face, which Kerf 0.8.0 refuses with an exception
                // and no code: said in Swarf's words, Kerf's kept as the detail (D17).
                return new ErrorValue("swarf.draft", "Those faces can't be drafted.")
                {
                    Try = "Draft only flat faces and the sides of cylinders and cones.",
                    Detail = e.Message,
                };
            }
        },
        Export = e => $"Draft({e.Of("faces")}, {e["faces"]}, {e["plane"]}, {e["angle"]}).Value",
    };

    /// <summary>
    /// Faces made solid by giving them a thickness: a sketch made a plate, a solid's curved face made a skin. Kerf's
    /// Thicken; out is along the faces' normals (a sketch's face up, a solid's outwards).
    /// </summary>
    private static Operation Thicken() => new()
    {
        Id = "op.thicken", DisplayName = "Thicken", Category = "Features", Icon = "layers-2", NameStem = "thickened",
        Documentation = "Makes faces solid by giving them a thickness, out along their normals, in against them, or both ways (the thickness " +
                        "each way): a sketch made a plate, or a solid's faces, curved ones too, made a skin over it. A new solid, or joined to " +
                        "the target, cut from it or intersected with it.",
        Parameters =
        [
            new Parameter("faces", "Faces", ValueKind.Faces)
            {
                AlsoAccepts = [ValueKind.Sketch],
                Documentation = "A sketch, or faces picked on a solid.",
            },
            Length("thickness", "Thickness", 2) with { Documentation = "How thick the new solid is; both ways, this much on each side." },
            ChoiceOf("direction", "Direction", Thickenings, "out") with
            {
                Documentation = "Out along the faces' normals (a sketch's up, a solid's outwards), in against them, or both ways.",
            },
            .. Combining("thickening"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("faces", carriesOn: null).OrCarriesOn("target"),
        Evaluate = i =>
        {
            var direction = i.Choice("direction");
            var amount = direction == "in" ? -i.Number("thickness") : i.Number("thickness");
            var options = new Kerf.Modeling.Operations.ThickenOptions { Both = direction == "both-ways" };
            if (i["faces"] is SketchValue faceless && NoFaces(faceless.Sketch, "thicken") is { } none)
            {
                return none;
            }

            var thickened = i["faces"] switch
            {
                SketchValue s => Kerf.Modeling.Operations.Thicken(s.Sketch.Shape, amount, options),
                var f => Kerf.Modeling.Operations.Thicken(((FacesValue)f).Faces, amount, options),
            };
            return Combined(i, "thickening", thickened);
        },
        Export = e =>
        {
            var direction = (e.Literal("direction") as ChoiceValue)?.Choice ?? "out";
            var amount = direction == "in" ? Negated(e["thickness"]) : e["thickness"];
            // A sketch or faces, which C# tells apart when it runs: both are thickened face by face.
            // A switch expression keeps its pattern's name to itself, so two thickenings can share a statement.
            var faces = $"((object){e["faces"]} switch {{ Sketch sketch => (System.Collections.Generic.IEnumerable<Face>)sketch.Faces(), var faces => (System.Collections.Generic.IEnumerable<Face>)faces }})";
            return Combined(e, $"Thicken({faces}, {amount}, new ThickenOptions {{ Both = {(direction == "both-ways" ? "true" : "false")} }}).Value");
        },
    };

    /// <summary>
    /// A solid cut in two by a plane, keeping one side or both: Kerf's Split. Nothing on the side kept is an error, not
    /// an empty solid.
    /// </summary>
    private static Operation Split() => new()
    {
        Id = "op.split", DisplayName = "Split", Category = "Features", Icon = "scissors", NameStem = "split",
        Documentation = "Cuts a solid with a plane (a standard plane, moved along its normal if need be, a plane node, or a flat face) and keeps " +
                        "the top, the bottom or both (two solids, as for a box and its lid). The top is the side the plane faces: +Z for XY, -Y " +
                        "for XZ, +X for YZ, out of the solid for a face.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "split", Documentation = "The solid to cut in two." },
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane that cuts it: XY moved up (XY + 2 mm) cuts a lid off a box; a plane node, or a flat face, cuts there.",
            },
            ChoiceOf("keep", "Keep", Keeps, "top") with { Documentation = "The side the plane faces, the other, or both as two solids." },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = i =>
        {
            var keep = KeepOf(i.Choice("keep"));
            var part = Kerf.Modeling.Operations.Split(i.Part("shape"), i.Plane("plane"), keep);
            // A plane that misses the solid on the side kept leaves nothing: say so rather than show an empty solid.
            return part.Solids().Count == 0
                ? new ErrorValue("swarf.split-empty", $"Nothing of the solid is on the {(keep == Keep.Top ? "top" : "bottom")} side of the plane.")
                : new PartValue(part);
        },
        Export = e => $"Split({e["shape"]}, {e["plane"]}, Keep.{KeepOf((e.Literal("keep") as ChoiceValue)?.Choice ?? "top")})",
    };
}
