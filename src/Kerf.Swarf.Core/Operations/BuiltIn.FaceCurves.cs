using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

// Kerf has a Figure of its own, a number and how sure it is; this is Swarf's, a line said to a maker.
using Figure = Kerf.Swarf.Core.Values.Figure;

/// <summary>
/// Curves taken from faces and from other curves (steps 25 to 27 of docs/kerf-features.md): the opening left in faces, a bridge
/// between two curves, a curve laid on faces, where two faces meet, and one from two views. Each gives the curve a Helix gives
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
                        "Where there are several openings the node lists them until you choose which. The outer edge of a surface is an opening too. Faces that close all " +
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
        Takes = ["faces", "which", "near"],
        Evaluate = i =>
        {
            try
            {
                var which = i.Choice("which");
                Selection.Expectation? took = null;
                return Curved(FaceCurves.Opening(Plain(i["faces"]), which, which == NearestOne ? i.Vector("near").ToVector() : null, Taking(t => took = t, null, null))) with { Took = took };
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, refused.Code switch { "swarf.opening-several" => "which", "swarf.opening-either" when i.Choice("which") == NearestOne => "near", "swarf.opening-either" => "which", _ => "faces" });
            }
        },
        Export = e =>
        {
            var which = Chosen(e.Literal("which")) ?? OnlyOne;
            return $"FaceCurves.Kept(FaceCurves.Opening({e["faces"]}, {Results.String(which)}{(which == NearestOne ? $", {e["near"]}" : "")}{(which == OnlyOne ? "" : Taking(e, null, null))}))";
        },
    };

    public const string BridgeId = "curve.bridge", OnFacesId = "curve.on-faces", FacesMeetId = "curve.where-faces-meet", ViewsId = "curve.from-views";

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

    private static Parameter WhichCurve(string where) => ChoiceOf("which", "Which", [new(OnlyOne, "The only one"), new(NearestOne, "Nearest a point")], OnlyOne) with
    {
        Documentation = $"Which curve, where {where}. With The only one, several are an error that lists them.",
    };

    // Kerf may take many seconds on a freeform surface of many control points, so longer is usual, as for a Patch.
    private static Parameter TryForCurve() => TryForInput(null, "Kerf may take to trace the curve", "a curve", TryForLonger);

    private static string CurveSeconds(ExportInputs e) => $", {Results.CSharp(SecondsOf(e.Given(TryFor) && Chosen(e.Literal(TryFor)) is { } chosen ? chosen : TryForLonger))}";

    private static string NearGiven(ExportInputs e) => (Chosen(e.Literal("which")) ?? OnlyOne) == NearestOne ? $", {e["near"]}" : ", null";

    private static Kerf.Geometry.Vector3D? NearGiven(Inputs i) => i.Choice("which") == NearestOne ? i.Vector("near").ToVector() : null;

    private static ErrorValue RefusedCurve(Refused refused, string input) => RefusedAt(refused, refused.Code switch { "swarf.several-curves" => "which", "swarf.curve-either" => "near", _ => input });

    private static Operation CurveOnFaces() => new()
    {
        Id = OnFacesId, DisplayName = "Curve on faces", Category = CurvesCategory, Icon = "pen-line", NameStem = "oncurve",
        Documentation = "A curve laid on faces, flat or curved, so that it lies on them all along: a groove's path over a body, or a line to split or pattern along. It is moved straight " +
                        "along a direction, as a shadow falls, or square to the faces. Where it falls in several pieces, on the near and the far side say, the node lists them " +
                        "until you choose. It lies on them to within a hundred-thousandth of their size, and the node says how close.",
        Parameters =
        [
            CurveInput("curve", "Curve") with { Picking = "to lay on the faces", Documentation = "What is laid on them: a sketch of one curve, a curve, or edges that join end to end." },
            new Parameter("faces", "Faces", ValueKind.Faces)
            {
                AlsoAccepts = [ValueKind.Surface, ValueKind.List], Picking = "to lay it on",
                Documentation = "The faces it is to lie on: picked on a solid, a surface, or a List of these. Pick only those on the side you mean.",
                WhenMissing = "Choose A selector for the Curve on faces' Faces, then click the faces it is to lie on.",
            },
            ChoiceOf("way", "Moved", [new(AlongEnd, "Along a direction"), new(SquareEnd, "Square to the faces")], AlongEnd) with
            {
                Documentation = "Along a direction keeps its shape as seen that way. Square to the faces takes each place of it to the nearest place on them.",
            },
            new Parameter("direction", "Direction", ValueKind.Vector)
            {
                Default = At(0, 0, -1), OnlyWhen = new UsedWhen("way", [AlongEnd]),
                Documentation = "The way it is moved: (0, 0, -1) is straight down. Only its direction counts, and it is moved either way along it.",
            },
            WhichCurve("it falls in several pieces"),
            NearPoint("A point on or near the piece meant."),
            TryForCurve(),
        ],
        Output = ValueKind.Curve,
        Chain = Chain.None,
        Takes = ["curve", "faces", "which", "near"],
        Evaluate = i =>
        {
            try
            {
                Selection.Expectation? took = null;
                return Curved(FaceCurves.OnFaces(Along(i["curve"]), Plain(i["faces"]), i.Choice("way") == AlongEnd ? i.Vector("direction").ToVector() : null, NearGiven(i), TryForSeconds(i, TryForLonger),
                    Taking(t => took = t, i["curve"], i["curve"]))) with { Took = took };
            }
            catch (Refused refused)
            {
                return RefusedCurve(refused, refused.Code switch { "swarf.not-one-curve" => "curve", "swarf.no-direction" => "direction", _ => "faces" });
            }
        },
        Export = e => $"FaceCurves.Kept(FaceCurves.OnFaces({e["curve"]}, {e["faces"]}, {((Chosen(e.Literal("way")) ?? AlongEnd) == AlongEnd ? e["direction"] : "null")}{NearGiven(e)}{CurveSeconds(e)}{Taking(e, "curve", "curve")}))",
    };

    private static Operation WhereFacesMeet() => new()
    {
        Id = FacesMeetId, DisplayName = "Curve where faces meet", Category = CurvesCategory, Icon = "route", NameStem = "meeting",
        Documentation = "The curve in which two faces pass through each other, or meet: the line where a deck crosses a hull. Each ends at its edges; neither is carried on to meet the other. " +
                        "Where they meet in several curves the node lists them until you choose. Faces that only touch, or that lie on each other, have none.",
        Parameters =
        [
            new Parameter("first", "First face", ValueKind.Faces)
            {
                AlsoAccepts = [ValueKind.Surface], Picking = "that meets the other", Documentation = "One face, flat or curved, picked on a solid; or a surface of one face.",
                WhenMissing = "Choose A selector for the First face, then click it.",
            },
            new Parameter("second", "Second face", ValueKind.Faces)
            {
                AlsoAccepts = [ValueKind.Surface], Picking = "that meets the first", Documentation = "The other face, usually of another solid, or another surface.",
                WhenMissing = "Choose A selector for the Second face, then click it.",
            },
            WhichCurve("they meet in several"),
            NearPoint("A point on or near the curve meant."),
            TryForCurve(),
        ],
        Output = ValueKind.Curve,
        Chain = Chain.None,
        Takes = ["first", "second", "which", "near"],
        Evaluate = i =>
        {
            try
            {
                Selection.Expectation? took = null;
                return Curved(FaceCurves.Meeting(Plain(i["first"]), Plain(i["second"]), NearGiven(i), TryForSeconds(i, TryForLonger), Taking(t => took = t, null, null))) with { Took = took };
            }
            catch (Refused refused)
            {
                return RefusedCurve(refused, refused.Said.StartsWith("Second", StringComparison.Ordinal) ? "second" : "first");
            }
        },
        Export = e => $"FaceCurves.Kept(FaceCurves.Meeting({e["first"]}, {e["second"]}{NearGiven(e)}{CurveSeconds(e)}{((Chosen(e.Literal("which")) ?? OnlyOne) == NearestOne ? Taking(e, null, null) : "")}))",
    };

    private static Operation CurveFromViews() => new()
    {
        Id = ViewsId, DisplayName = "Curve from two views", Category = CurvesCategory, Icon = "corner-up-right", NameStem = "viewed",
        Documentation = "One curve in space from two drawings of it: a plan, seen from above, and an elevation, seen from the side. It looks like the first from the one way and like the " +
                        "second from the other, as a pipe's run or a handrail is drawn. Where the drawings overlap over only part of their length it is the shorter, with a warning.",
        Parameters =
        [
            CurveInput("first", "First view") with { WhenMissing = "Draw the view as a sketch of one curve, and choose it here.", Picking = "seen one way", Documentation = "The curve as it looks one way: a sketch of one curve, such as a plan on XY; a curve; or edges that join end to end." },
            new Parameter("first-along", "First seen along", ValueKind.Vector)
            {
                Default = At(0, 0, 1), Documentation = "The way the first is looked at, square to the plane it is drawn on: (0, 0, 1) for XY.",
            },
            CurveInput("second", "Second view") with { WhenMissing = "Draw the view as a sketch of one curve, and choose it here.", Picking = "seen the other way", Documentation = "The same curve as it looks another way: a sketch of one curve, such as an elevation on XZ; a curve; or edges that join end to end." },
            new Parameter("second-along", "Second seen along", ValueKind.Vector)
            {
                Default = At(0, 1, 0), Documentation = "The way the second is looked at, square to the plane it is drawn on: (0, 1, 0) for XZ, (1, 0, 0) for YZ.",
            },
            WhichCurve("the views agree in several"),
            NearPoint("A point on or near the curve meant."),
            TryForCurve(),
        ],
        Output = ValueKind.Curve,
        Chain = Chain.None,
        Takes = ["first", "which", "near"],
        Evaluate = i =>
        {
            try
            {
                Selection.Expectation? took = null;
                return Curved(FaceCurves.FromViews(Along(i["first"]), i.Vector("first-along").ToVector(), Along(i["second"]), i.Vector("second-along").ToVector(), NearGiven(i), TryForSeconds(i, TryForLonger),
                    Taking(t => took = t, i["first"], i["first"]))) with { Took = took };
            }
            catch (Refused refused)
            {
                return RefusedCurve(refused, refused.Said.StartsWith("Second", StringComparison.Ordinal) || refused.Code == "swarf.views-one-way" || refused.Said.StartsWith("The second", StringComparison.Ordinal) ? "second-along"
                    : refused.Code == "swarf.not-one-curve" ? "first" : "first-along");
            }
        },
        Export = e => $"FaceCurves.Kept(FaceCurves.FromViews({e["first"]}, {e["first-along"]}, {e["second"]}, {e["second-along"]}{NearGiven(e)}{CurveSeconds(e)}{Taking(e, "first", "first")}))",
    };
}
