using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

// Kerf has a Figure of its own, a number and how sure it is; this is Swarf's, a line said to a maker.
using Figure = Kerf.Swarf.Core.Values.Figure;

/// <summary>
/// Curves taken from faces and from other curves (step 27 of docs/kerf-features.md): the opening left in faces. Each gives the curve a Helix gives
/// (<see cref="CurveValue"/>), so a sweep, a loft's rail, a pattern or a Patch takes it with nothing of its own. Their rules are
/// <see cref="FaceCurves"/>, which the C# export writes with them.
/// </summary>
public static partial class BuiltIn
{
    public const string OpeningId = "curve.opening";

    private const string OnlyOne = "only", LargestOne = "largest", NearestOne = "near";

    private static CurveValue Curved(FaceCurves.Made made) => new(made.Curve)
    {
        Figures = [.. made.Found.Select(f => new Figure(f.Name, f.Said, [.. f.Lengths.Select(mm => new NumberValue(mm, Dimension.Length))]) { Basis = f.Measured ? Kerf.FigureBasis.Measured : null })],
        Warnings = [.. made.Said.Select(s => new Notice(s.Code, s.Said) { Try = s.Try })],
    };

    private static Parameter NearPoint(string documentation) => new("near", "Nearest point", ValueKind.Vector)
    {
        Default = At(0, 0, 0), OnlyWhen = new UsedWhen("which", [NearestOne]), Grips = i => GripsOf.PointAt(i, "near"), Documentation = documentation,
    };

    private static Operation Opening() => new()
    {
        Id = OpeningId, DisplayName = "Opening in faces", Category = CurvesCategory, Icon = "circle-dot", NameStem = "opening",
        Documentation = "The edge round a hole left between faces that join, as one closed curve that follows them: ready for a Patch to fill, or to sweep a bead round. " +
                        "Where there are several openings the node lists them until you choose which. The outer edge of a sheet is an opening too. Faces that close all " +
                        "round have none, and neither has a solid.",
        Parameters =
        [
            new Parameter("faces", "Faces", ValueKind.Faces)
            {
                AlsoAccepts = [ValueKind.Surface, ValueKind.List, ValueKind.Part], Picking = "round the hole",
                Documentation = "The faces the hole is in, joined edge to edge: picked on a solid, a surface, or a List of these.",
                WhenMissing = "Choose A selector for the Opening's Faces, then click the faces round the hole; or choose a surface, or a List of them.",
            },
            ChoiceOf("which", "Which", [new(OnlyOne, "The only one"), new(LargestOne, "The largest"), new(NearestOne, "Nearest a point")], OnlyOne) with
            {
                Documentation = "Which opening, where there are several. The largest is the longest way round.",
            },
            NearPoint("A point on or near the edge of the opening meant."),
        ],
        Output = ValueKind.Curve,
        Chain = Chain.None,
        Evaluate = i =>
        {
            try
            {
                var which = i.Choice("which");
                return Curved(FaceCurves.Opening(Plain(i["faces"]), which, which == NearestOne ? i.Vector("near").ToVector() : null));
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, refused.Code switch { "swarf.opening-several" => "which", "swarf.opening-either" when i.Choice("which") == NearestOne => "near", "swarf.opening-either" => "which", _ => "faces" });
            }
        },
        Export = e =>
        {
            var which = Chosen(e.Literal("which")) ?? OnlyOne;
            return $"FaceCurves.Kept(FaceCurves.Opening({e["faces"]}, {Results.String(which)}{(which == NearestOne ? $", {e["near"]}" : "")}))";
        },
    };
}
