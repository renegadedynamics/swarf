using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// The Chamfer (phase 3's feature depth, 21 November 2026): one length on both faces, as it always was; two lengths; or a
/// length and an angle. Kerf 0.9.0 takes both, with a face the first length is measured on. Without one, Kerf puts it on
/// whichever face of each edge it meets first, which a maker can't see or control, so a Chamfer of two lengths takes
/// the face by a selector, as any face is given, which survives the model changing; and the sides are swapped by
/// swapping the lengths.
/// </summary>
public static partial class BuiltIn
{
    private const string EqualLengths = "equal";
    private const string TwoLengths = "two-lengths";
    private const string LengthAndAngle = "angle";

    private static ChoiceOption[] ChamferKinds => [new(EqualLengths, "Equal lengths"), new(TwoLengths, "Two lengths"), new(LengthAndAngle, "Length and angle")];

    /// <summary>The error of a chamfer of two lengths, or a length and an angle, that hasn't one first face.</summary>
    public const string ChamferOneFace = "swarf.chamfer-one-face";

    /// <summary>The error of a chamfer of two lengths with an edge that isn't one of its first face's: which side each
    /// length goes on would be Kerf's guess.</summary>
    public const string ChamferEdgeOffFace = "swarf.chamfer-edge-off-face";

    /// <summary>The warning of a chamfer by a length and an angle at an edge whose faces don't meet square: Kerf makes the
    /// second length the first times the angle's tangent, which is that angle only where they do.</summary>
    public const string ChamferNotSquare = "swarf.chamfer-not-square";

    private static Operation Chamfer() => new()
    {
        Id = "op.chamfer", DisplayName = "Chamfer", Category = "Features", Icon = "diamond", NameStem = "chamfer",
        Documentation = "Bevels edges of a solid: the solid the edges are selected of. Equal lengths cut back the same along both faces; two " +
                        "lengths, or a length and an angle, say which face the first is on.",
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
                                "the first face.",
            },
            Length("length", "Length", 1) with
            {
                Documentation = "How far the bevel cuts back along each face from the edge; with two lengths, or a length and an angle, along the " +
                                "first face. Too long is an error that says the most that fits.",
            },
            Length("second", "Second length", 2) with
            {
                OnlyWhen = new UsedWhen("kind", [TwoLengths]),
                Documentation = "How far the bevel cuts back along the other face. To swap the sides, swap the two lengths.",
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
        Evaluate = i => OfSolid(i.Edges("edges"), "A chamfer bevels", solid => Chamfered(i, solid)),
        Export = e => (e.Literal("kind") as ChoiceValue)?.Choice switch
        {
            TwoLengths => $"Chamfer({e.Of("edges")}, {e["edges"]}, {e["length"]}, {e["second"]}, null, {e["face"]}.First()).Value",
            LengthAndAngle => $"Chamfer({e.Of("edges")}, {e["edges"]}, {e["length"]}, null, {e["angle"]}, {e["face"]}.First()).Value",
            _ => $"Chamfer({e.Of("edges")}, {e["edges"]}, {e["length"]}).Value",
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

        var chosen = i.Faces("face");
        if (chosen.Count != 1)
        {
            return new ErrorValue(ChamferOneFace, $"A chamfer of {(kind == TwoLengths ? "two lengths" : "a length and an angle")} measures its first length on one face, and {chosen.Count} are chosen.")
            {
                Try = "Click the one face the first length lies on in the view, or choose a rule that selects one face.",
            };
        }

        var face = chosen.Faces[0];
        var own = face.Edges();
        for (var n = 0; n < edges.Count; n++)
        {
            if (!own.Any(e => e.IsSame(edges[n])))
            {
                return new ErrorValue(ChamferEdgeOffFace, $"Edge {n} (numbered from 0) isn't one of the first face's edges, so which side each length goes on there isn't said.")
                {
                    Try = "Chamfer only edges round the first face (the edges of that face), or give the edges of another face a Chamfer of their own.",
                };
            }
        }

        var made = kind == TwoLengths
            ? Kerf.Modeling.Operations.Chamfer(solid, edges, i.Number("length"), i.Number("second"), null, face)
            : Kerf.Modeling.Operations.Chamfer(solid, edges, i.Number("length"), null, i.Number("angle"), face);
        var result = Results.From(made);
        return kind == LengthAndAngle && result is PartValue chamfered && NotSquare(solid, edges, face, i.Number("length"), i.Number("angle")) is { } warning
            ? chamfered with { Warnings = [.. chamfered.Warnings, warning] }
            : result;
    }

    /// <summary>
    /// Where a chamfer by a length and an angle isn't at that angle: Kerf makes the second length the first times the
    /// angle's tangent, which puts the bevel at the angle to the first face only where the two faces meet square. The
    /// first edge whose faces meet otherwise, measured at its middle, is said with the angle they meet at.
    /// </summary>
    private static Notice? NotSquare(Part solid, IReadOnlyList<Edge> edges, Face first, double length, double angle)
    {
        for (var n = 0; n < edges.Count; n++)
        {
            var middle = edges[n].Center();
            var beside = solid.Faces().Where(f => !f.IsSame(first) && f.Edges().Any(e => e.IsSame(edges[n]))).ToList();
            if (beside.Count == 0)
            {
                continue;
            }

            var other = beside[0];

            var cos = Math.Clamp(first.NormalAt(middle).Dot(other.NormalAt(middle)), -1, 1);
            if (Math.Abs(cos) > 1e-6)
            {
                // The faces' outward normals at cos; the faces themselves meet at the supplement.
                var meet = 180 - Math.Acos(cos) * 180 / Math.PI;
                var second = length * Math.Tan(angle * Math.PI / 180);
                return new Notice(ChamferNotSquare,
                    $"At edge {n} (numbered from 0) the faces meet at {NumberValue.Format(Math.Round(meet, 2))}°, not square, so the bevel isn't at " +
                    $"{NumberValue.Format(angle)}° to the first face: Kerf cuts back {NumberValue.Format(Math.Round(second, 3))} mm along the other face, " +
                    "the length times the angle's tangent, which gives that angle only where the faces meet square.")
                {
                    Try = "Choose Two lengths and give the length along each face, or chamfer only edges whose faces meet square.",
                };
            }
        }

        return null;
    }
}
