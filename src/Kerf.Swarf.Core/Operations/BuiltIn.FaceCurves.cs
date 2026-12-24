using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

// Kerf has a Figure of its own, a number and how sure it is; this is Swarf's, a line said to a maker.
using Figure = Kerf.Swarf.Core.Values.Figure;

/// <summary>
/// Curves taken from faces and from other curves (steps 25 and 27 of docs/kerf-features.md): the opening left in faces, a bridge
/// between two curves. Each gives the curve a Helix gives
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

    public const string BridgeId = "curve.bridge";

    private const string PartWay = "part";

    private static IEnumerable<Parameter> BridgeEnd(string name, string display, string other) =>
    [
        CurveInput(name, display) with
        {
            Picking = $"to bridge {name}",
            Documentation = $"The curve the bridge runs {name}: an edge of a solid, or several that join end to end; a curve; or a sketch of one curve.",
        },
        ChoiceOf($"{name}-where", $"{display} where", [new("nearer", "Nearer end"), new("start", "Its start"), new("end", "Its end"), new(PartWay, "Part-way along")], "nearer") with
        {
            Documentation = $"Nearer end takes the end nearer the {other} curve, and is an error where both are about as near. From an end the bridge carries on outwards, as the " +
                            "curve was going. Part-way along is for the middle of a curve, and for a closed one, which has no ends.",
        },
        new Parameter($"{name}-part", $"{display} part", ValueKind.Number)
        {
            Dimension = Dimension.None, Default = new NumberValue(0.5, Dimension.None), Minimum = 0, Maximum = 1, OnlyWhen = new UsedWhen($"{name}-where", [PartWay]),
            Documentation = "How much of the curve's length, from its start: 0 is the start, 0.5 half way, 1 the end. " + StartsAt,
        },
        new Parameter($"{name}-other-way", $"{display} the other way", ValueKind.Boolean)
        {
            Default = new BooleanValue(false), OnlyWhen = new UsedWhen($"{name}-where", [PartWay]),
            Documentation = "Part-way along, the bridge goes the way the curve goes; this turns it to go against it. At the very end of an open curve it always carries on outwards.",
        },
    ];

    private static Parameter BridgeReach(string name, string display) => new($"{name}-reach", $"{display} reach", ValueKind.Number)
    {
        Dimension = Dimension.None, Default = new NumberValue(1, Dimension.None), Minimum = 0, MinimumExclusive = true, Maximum = 20, Tucked = true,
        Documentation = "How far it carries on as that curve was going before it turns, against the usual 1: more swings wider, less turns tighter.",
    };

    private static Operation Bridge() => new()
    {
        Id = BridgeId, DisplayName = "Bridge", Category = CurvesCategory, Icon = "spline", NameStem = "bridge",
        Documentation = "A curve that joins two others smoothly: it leaves the first as that was going, and arrives at the second as that goes on, with no corner at either, " +
                        "and bending as each bends there unless you choose otherwise. Sweep along it, use it as a loft's rail, or as an edge for a Patch between faces.",
        Parameters =
        [
            .. BridgeEnd("from", "From", "second"),
            .. BridgeEnd("to", "To", "first"),
            ChoiceOf("meets", "Meets them", [new("bending", "Smoothly, bending as they do"), new("smooth", "Smoothly")], "bending") with
            {
                Documentation = "Bending as they do, a reflection on a surface made with it runs on across the join. Smoothly alone has no corner, but may start to bend suddenly.",
            },
            BridgeReach("from", "From"),
            BridgeReach("to", "To"),
        ],
        Output = ValueKind.Curve,
        Chain = Chain.None,
        Evaluate = i =>
        {
            FaceCurves.End End(string name)
            {
                var where = i.Choice($"{name}-where");
                return new(Along(i[name]), where, where == PartWay ? i.Number($"{name}-part") : 0.5, where == PartWay && ((BooleanValue)i[$"{name}-other-way"]).Boolean, i.Number($"{name}-reach"));
            }

            try
            {
                return Curved(FaceCurves.Bridge(End("from"), End("to"), i.Choice("meets") == "bending"));
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, refused.Code == "swarf.bridge-either-end" ? "from-where" : refused.Code == "swarf.bridge-picked-edges" ? (refused.Said.StartsWith("To ", StringComparison.Ordinal) ? "to-where" : "from-where") : refused.Said.StartsWith("To ", StringComparison.Ordinal) ? "to" : "from");
            }
        },
        Export = e =>
        {
            string End(string name)
            {
                var where = Chosen(e.Literal($"{name}-where")) ?? "nearer";
                return $"new FaceCurves.End({e[name]}, {Results.String(where)}{(where == PartWay ? $", Part: {e[$"{name}-part"]}, OtherWay: {e[$"{name}-other-way"]}" : "")}, Reach: {e[$"{name}-reach"]})";
            }

            return $"FaceCurves.Kept(FaceCurves.Bridge({End("from")}, {End("to")}{((Chosen(e.Literal("meets")) ?? "bending") == "bending" ? "" : ", curvature: false")}))";
        },
    };
}
