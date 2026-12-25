using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Kerf.Geometry;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The Chamfer (phase 3's feature depth, 21 November 2026): one length on both faces, as it always was; two lengths; or a
/// length and an angle; or the radius of a ball. Kerf 0.9.0 takes both, with a face the first length is measured on. Without one, Kerf puts it on
/// whichever face of each edge it meets first, which a maker can't see or control, so a Chamfer of two lengths takes
/// the face by a selector, as any face is given, which survives the model changing; and the sides are swapped by
/// swapping the lengths.
/// </summary>
public static partial class BuiltIn
{
    private const string EqualLengths = "equal";
    private const string TwoLengths = "two-lengths";
    private const string LengthAndAngle = "angle";

    /// <summary>A chamfer by the radius of a ball rolled along the edge (step 23 of docs/kerf-features.md; proposed, 24 December 2026): the
    /// bevel joins the two lines a fillet of that radius would touch the faces along.</summary>
    public const string ByBall = "ball";

    private static ChoiceOption[] ChamferKinds => [new(EqualLengths, "Equal lengths"), new(TwoLengths, "Two lengths"), new(LengthAndAngle, "Length and angle"), new(ByBall, "By a ball's radius")];

    /// <summary>The error of a chamfer of two lengths, or a length and an angle, that hasn't one first face.</summary>
    public const string ChamferOneFace = "swarf.chamfer-one-face";

    /// <summary>The error of a chamfer of two lengths with an edge that isn't one of its first face's: which side each
    /// length goes on would be Kerf's guess.</summary>
    public const string ChamferEdgeOffFace = "swarf.chamfer-edge-off-face";

    private static Operation Chamfer() => new()
    {
        Id = "op.chamfer", DisplayName = "Chamfer", Category = "Features", Icon = "diamond", NameStem = "chamfer",
        Documentation = "Bevels edges of a solid: the solid the edges are selected of. Equal lengths cut back the same along both faces; two " +
                        "lengths, or a length and an angle, say which face the first is on. By a ball's radius, it takes the place of the fillet of that radius, " +
                        "flat instead of round.",
        Parameters =
        [
            new Parameter("edges", "Edges", ValueKind.Edges)
            {
                Verb = "bevel", NothingChosen = "nothing is bevelled",
                Documentation = "The edges to bevel, and so the solid: pick them in the view, or write a selector of the solid's edges.",
            },
            ChoiceOf("kind", "Kind", ChamferKinds, EqualLengths) with
            {
                Documentation = "Equal lengths, the same along both faces; two lengths, one along each face; or a length and the bevel's angle to " +
                                "the first face. By a ball's radius, it reaches as far along each face as a fillet of that radius does: the same as equal lengths " +
                                "where the faces meet square, further where they meet at a sharper corner, less at a blunter one.",
            },
            Length("length", "Length", 1) with
            {
                OnlyWhen = new UsedWhen("kind", [EqualLengths, TwoLengths, LengthAndAngle]),
                Grips = i => GripsOf.AcrossEdges(i, rounded: false),
                Documentation = "How far the bevel cuts back along each face from the edge; with two lengths, or a length and an angle, along the " +
                                "first face. Too long is an error that says the most that fits.",
            },
            Length("second", "Second length", 2) with
            {
                OnlyWhen = new UsedWhen("kind", [TwoLengths]),
                Documentation = "How far the bevel cuts back along the other face. To swap the sides, swap the two lengths.",
            },
            Length("radius", "Ball radius", 1) with
            {
                Grips = i => GripsOf.AcrossEdges(i, rounded: true), OnlyWhen = new UsedWhen("kind", [ByBall]),
                Documentation = "The radius of a ball rolled along the edge, touching both faces: the bevel joins where it touches them. Too large is an error.",
            },
            new Parameter("angle", "Angle", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(45, Dimension.Angle), Minimum = 0, MinimumExclusive = true, Maximum = 89,
                OnlyWhen = new UsedWhen("kind", [LengthAndAngle]),
                Documentation = "The bevel's angle to the first face, where the faces meet square: 45° is equal lengths; less is shallower.",
            },
            new Parameter("face", "First face", ValueKind.Faces)
            {
                OnlyWhen = new UsedWhen("kind", [TwoLengths, LengthAndAngle]), OfSolid = true, Picking = "the first length is measured on",
                Documentation = "The face the Length is measured along: every edge must be one of its edges. The second length, or the angle, is " +
                                "on the other face at each edge.",
                WhenMissing = "Choose A selector for its First face, then click the face the first length lies on in the view.",
            },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("edges", carriesOn: "edges"),
        Evaluate = i => OfSolid(i.Edges("edges"), "A chamfer bevels", solid => Lost(solid, i.Edges("edges").Edges, Chamfered(i, solid))),
        Export = e => (e.Literal("kind") as ChoiceValue)?.Choice switch
        {
            // The names begin with an underscore, as none of a model's own does.
            TwoLengths => $"Losses.Cut({e.Of("edges")}, {e["edges"]}, (_solid, _edges) => Warned.Kept(FeatureDepth.Chamfered(_solid, _edges, FeatureDepth.FirstFace({e["face"]}, _edges, \"two lengths\"), {e["length"]}, {e["second"]}, null)).Value)",
            LengthAndAngle => $"Losses.Cut({e.Of("edges")}, {e["edges"]}, (_solid, _edges) => Warned.Kept(FeatureDepth.Chamfered(_solid, _edges, FeatureDepth.FirstFace({e["face"]}, _edges, \"a length and an angle\"), {e["length"]}, " +
                              $"{e["length"]} * Math.Tan({e["angle"]} * Math.PI / 180), {e["angle"]})).Value)",
            ByBall => $"Losses.BallChamfer({e.Of("edges")}, {e["edges"]}, {e["radius"]})",
            _ => $"Losses.Chamfer({e.Of("edges")}, {e["edges"]}, {e["length"]})",
        },
    };

    private static Value Chamfered(Inputs i, Part solid)
    {
        var edges = i.Edges("edges").Edges;
        var kind = i.Choice("kind");
        if (kind == EqualLengths)
        {
            return Results.From(Kerf.Modeling.Operations.Chamfer(solid, edges, i.Number("length")));
        }

        if (kind == ByBall)
        {
            return Results.From(Kerf.Modeling.Operations.Chamfer(solid, edges, i.Number("radius"), new global::Kerf.Fillets.ChamferOptions { Mode = global::Kerf.Fillets.ChamferMode.RollingBall }));
        }

        Face face;
        try
        {
            face = FeatureDepth.FirstFace(i.Faces("face").Faces, edges, kind == TwoLengths ? "two lengths" : "a length and an angle");
        }
        catch (Refused refused)
        {
            return Refusal(refused);
        }

        var length = i.Number("length");
        var second = kind == TwoLengths ? i.Number("second") : length * Math.Tan(i.Number("angle") * Math.PI / 180);
        double? angle = kind == TwoLengths ? null : i.Number("angle");
        Result<Part> made;
        try
        {
            made = FeatureDepth.Chamfered(solid, edges, face, length, second, angle);
        }
        catch (Refused tooLong)
        {
            // Said by the figure that doesn't fit, with Kerf's words and its edges kept beneath.
            var failed = angle is { } a ? Kerf.Modeling.Operations.Chamfer(solid, edges, length, Angle.FromDegrees(a), face) : Kerf.Modeling.Operations.Chamfer(solid, edges, length, second, face);
            return ErrorValue.From(failed) with { Message = tooLong.Carrying.Said, Try = tooLong.Carrying.Try, Unexplained = false };
        }

        // From Kerf 0.11 a chamfer by a length and an angle is at that angle to the first face wherever its faces meet, or
        // is refused (Kerf's modeling.no-solution): Swarf's warning that it was only so where they met square is gone.
        return Results.From(made);
    }
}
