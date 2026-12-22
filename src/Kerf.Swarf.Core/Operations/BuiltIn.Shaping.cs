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

    private static ChoiceOption[] Thickenings => [new("out", "Out"), new("in", "In"), new(EachSide, "Each side"), new(OneSide, "To one side"), new(OtherSide, "To the other side")];

    /// <summary>Thicken's choice that sends every face the same way, whichever way each faces (step 3 of
    /// docs/kerf-features.md; proposed, 22 December 2026): the side its Towards points to.</summary>
    public const string OneSide = "one-side";

    /// <summary>The same, against the way Towards points: a Thickness is never negative, and an axis is never reversed, so
    /// without it nothing could be sent down.</summary>
    public const string OtherSide = "other-side";

    /// <summary>Thicken's choice that puts the whole thickness on each side of the faces: named for what it does (F10's
    /// review), where "both ways" sat beside Extrude's Symmetric, which puts half on each side.</summary>
    public const string EachSide = "each-side";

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
                Documentation = "Where the faces keep their place: they turn about it. XY, the bottom of a part standing on the bed, so the part " +
                                "narrows from its base; moved up (XY + 5 mm) to keep the faces' place higher; or a flat face of the solid.",
            },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("faces", carriesOn: "faces"),
        Evaluate = i =>
        {
            if (i.Number("angle") == 0)
            {
                return new ErrorValue("swarf.zero-angle", Checks.NoAngle);
            }

            // A face Kerf can't draft (a sphere's, a spline's) is Kerf's failure, modeling.draft-failed naming the faces
            // (Kerf 0.10.0; it threw with no code before), which Explain says in Swarf's words.
            return OfSolid(i.Faces("faces"), "A draft tilts",
                solid => Results.From(Kerf.Modeling.Operations.Draft(solid, i.Faces("faces").Faces, i.Plane("plane"), Angle.FromDegrees(i.Number("angle")))));
        },
        // Kerf's Draft, checked as the node checks it (Checks.Draft): no angle refused alike; Kerf's own failure stays Kerf's.
        Export = e => $"Checks.Draft({e.Of("faces")}, {e["faces"]}, {e["plane"]}, {e["angle"]})",
    };

    /// <summary>
    /// Faces made solid by giving them a thickness: a sketch made a plate, a solid's curved face made a skin. Kerf's
    /// Thicken; out is along the faces' normals (a sketch's face up, a solid's outwards).
    /// </summary>
    private static Operation Thicken() => new()
    {
        Id = "op.thicken", DisplayName = "Thicken", Category = "Features", Icon = "layers-2", NameStem = "thickened",
        Documentation = "Makes faces, or a surface, solid by giving them a thickness, out along their normals, in against them, the thickness on each " +
                        "side (so twice as thick in all), or all to one side, whichever way each face faces: a sketch made a plate, or a solid's faces, curved ones too, made a skin over it. A surface goes out to the side it faces, the plain side in the view. A new solid, or joined to " +
                        "the target, cut from it or intersected with it.",
        Parameters =
        [
            new Parameter("faces", "Faces", ValueKind.Faces)
            {
                AlsoAccepts = [ValueKind.Sketch, ValueKind.Surface], NothingChosen = "nothing is thickened", Picking = "to thicken",
                Documentation = "A sketch, a surface (a Surface loft's), or faces picked on a solid.",
            },
            Length("thickness", "Thickness", 2) with { Documentation = "How thick the new solid is; with Each side, this much on each side." },
            ChoiceOf("direction", "Direction", Thickenings, "out") with
            {
                Documentation = "Out along the faces' normals (a sketch's up, a solid's outwards), in against them, or each side: the thickness " +
                                "on each side, unlike Extrude's Symmetric, which puts half its distance on each side. To one side sends every face " +
                                "the way Towards points, so faces that face different ways (a plate's top and its bottom) all go the same way; To the other side, " +
                                "against it.",
            },
            AxisInput("towards", "Towards", "Z") with
            {
                OnlyWhen = new UsedWhen("direction", [OneSide, OtherSide]),
                Documentation = "The side they all go to: the way this axis points (up, for Z), or against it for To the other side. Each face still thickens square to itself, out or in, " +
                                "whichever is nearer that way. A face that lies along it, or curves right round, has no such side, and is refused.",
            },
            .. Combining("thickening"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("faces", carriesOn: null).OrCarriesOn("target"),
        Evaluate = i =>
        {
            var direction = i.Choice("direction");
            var amount = direction is "in" or OtherSide ? -i.Number("thickness") : i.Number("thickness");
            if (i["faces"] is SketchValue faceless && NoFaces(faceless.Sketch, "thicken") is { } none)
            {
                return none;
            }

            if (i["faces"] is SurfaceValue surface)
            {
                try
                {
                    string? meets;
                    var walls = Combined(i, "thickening", direction is OneSide or OtherSide
                        ? Surfaces.ThickenedTowards(surface.Shell, amount, i.Axis("towards"), out meets)
                        : Surfaces.Thickened(surface.Shell, amount, direction == EachSide, out meets));
                    return meets is null || walls is ErrorValue ? walls
                        : walls with { Warnings = [.. walls.Warnings, new Notice(Surfaces.WallsMeet, meets) { Try = "Give a smaller Thickness, or move the walls of the surface apart, if they were meant to be separate." }] };
                }
                catch (Refused refused)
                {
                    return Refusal(refused);
                }
            }

            if (direction is OneSide or OtherSide)
            {
                try
                {
                    return Combined(i, "thickening", FaceRules.ThickenedTowards(i["faces"] is SketchValue drawn ? drawn.Sketch.Faces() : i.Faces("faces").Faces, amount, i.Axis("towards")));
                }
                catch (Refused refused)
                {
                    return Refusal(refused);
                }
            }

            var options = new Kerf.Modeling.ModelThickenOptions { BothDirections = direction == EachSide };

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
            var amount = direction is "in" or OtherSide ? Negated(e["thickness"]) : e["thickness"];
            if (e.Kind("faces") is ValueKind.Surface or ValueKind.Any)
            {
                return Combined(e, "thickening", $"Surfaces.Thicken({e["faces"]}, {amount}{(direction == EachSide ? ", eachSide: true" : direction is OneSide or OtherSide ? $", towards: {e["towards"]}" : "")})");
            }

            // A sketch or faces, which C# tells apart when it runs: both are thickened face by face.
            // A switch expression keeps its pattern's name to itself, so two thickenings can share a statement.
            var faces = $"((object){e["faces"]} switch {{ Sketch sketch => (System.Collections.Generic.IEnumerable<Face>)sketch.Faces(), var faces => (System.Collections.Generic.IEnumerable<Face>)faces }})";
            return Combined(e, "thickening", direction is OneSide or OtherSide
                ? $"Warned.Kept(FaceRules.ThickenedTowards({faces}, {amount}, {e["towards"]})).Value"
                : $"Warned.Kept(Thicken({faces}, {amount}, new ModelThickenOptions {{ BothDirections = {(direction == EachSide ? "true" : "false")} }})).Value");
        },
    };

    /// <summary>
    /// A solid cut in two by a plane, or along faces, keeping one side or both: Kerf's Split. Nothing on the side kept is an
    /// error, not an empty solid; a plane that doesn't cross the solid at all is a warning, as the whole solid comes back. One
    /// flat face is its whole plane, as it always was; a curved face, or several, cut where they are
    /// (<see cref="FaceRules.SplitAlong"/>; step 1 of docs/kerf-features.md, proposed, 22 December 2026).
    /// </summary>
    private static Operation Split() => new()
    {
        Id = "op.split", DisplayName = "Split", Category = "Features", Icon = "scissors", NameStem = "split",
        Documentation = "Cuts a solid with a plane (a standard plane, moved along its normal if need be, a plane node, or a flat face), or along " +
                        "curved faces picked on another solid, or a surface, and keeps " +
                        "the top, the bottom or both (two solids, as for a box and its lid). The top is the side the plane or the faces point to: +Z for XY, -Y " +
                        "for XZ, +X for YZ, out of its own solid for a face, the plain side in the view for a surface. A new Split's plane starts through the middle of the solid.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "split", Documentation = "The solid to cut in two." },
            PlaneInput("plane", "Plane", "XY") with
            {
                Documentation = "The plane that cuts it: XY moved up (XY + 18 mm cuts the top 2 mm off a 20 mm tall box standing on the bed); " +
                                "a plane node, or a flat face, cuts there, right across. A curved face, or several faces joined edge to edge, cut " +
                                "along themselves, and must reach right through the solid, as a surface (a Surface loft's) must. A new node's starts through the middle of the solid.",
                StartsThroughMiddle = true, TakesFaces = true, AlsoAccepts = [ValueKind.Surface],
            },
            ChoiceOf("keep", "Keep", Keeps, "top") with { Documentation = "The side the plane or the faces point to, the other, or both as two solids." },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape"),
        Evaluate = i =>
        {
            var keep = KeepOf(i.Choice("keep"));
            if (i["plane"] is FacesValue faces)
            {
                return SplitByFaces(i.Part("shape"), faces.Faces, keep);
            }

            if (i["plane"] is SurfaceValue surface)
            {
                return SplitByFaces(i.Part("shape"), [], keep, surface.Shell);
            }

            var plane = i.Plane("plane");
            try
            {
                var part = FaceRules.SplitAt(i.Part("shape"), plane, keep, out var nothing);
                return nothing
                    ? new PartValue(part)
                    {
                        Warnings =
                        [
                            new Notice(SplitNothing, $"The plane, {Planes.Describe(plane, NumberUnit.Millimetre)}, doesn't cross the solid, so nothing was split off: " +
                                                     (keep == Keep.Both ? "it is still one piece, not two." : "the whole solid is kept."))
                            {
                                Try = FaceRules.MoveThePlane,
                            },
                        ],
                    }
                    : new PartValue(part);
            }
            catch (Refused refused)
            {
                return Refusal(refused);
            }
        },
        Export = e => $"FaceRules.Split({e["shape"]}, {e["plane"]}, Keep.{KeepOf((e.Literal("keep") as ChoiceValue)?.Choice ?? "top")})",
    };

    // A split along faces that aren't one flat face: the rule the exported code runs too, its refusals the node's errors.
    private static Value SplitByFaces(Part shape, IReadOnlyList<Face> faces, Keep keep, Shell? surface = null)
    {
        try
        {
            var part = FaceRules.SplitAlong(shape, faces, keep, out var nothing, surface);
            return nothing
                ? new PartValue(part) { Warnings = [new Notice(SplitNothing, FaceRules.SplitNothingSaid) { Try = FaceRules.ReachAcross }] }
                : new PartValue(part);
        }
        catch (Refused refused)
        {
            return Refusal(refused);
        }
    }

    /// <summary>The warning of a split whose plane doesn't cross the solid, so the whole of it comes back.</summary>
    public const string SplitNothing = "swarf.split-nothing";

    /// <summary>
    /// How far a plane must be moved along its normal to pass through the middle of a solid, across its extent along the
    /// normal: where a new split's plane starts (<see cref="Parameter.StartsThroughMiddle"/>), as the view's section
    /// starts through the middle of the model. Null for a solid with nothing in it.
    /// </summary>
    public static double? ThroughMiddle(Frame3D plane, Part part)
    {
        var box = Boxes.Of(part).Box;
        if (box.IsEmpty)
        {
            return null;
        }

        var (n, o) = (plane.ZDirection, plane.Origin);
        var centre = box.Center;
        return (centre.X - o.X) * n.X + (centre.Y - o.Y) * n.Y + (centre.Z - o.Z) * n.Z;
    }
}
