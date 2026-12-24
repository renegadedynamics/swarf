using System.Collections.Immutable;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Curves in space (step 11 of docs/kerf-features.md): a line, a polyline and a spline through points, and edges picked on a
/// solid as one curve. Each gives the curve a Helix gives (<see cref="CurveValue"/>): one connected run, whose start, end and
/// way Swarf states (<see cref="SpaceCurves"/>, which the C# export writes with them), so whatever follows one (a sweep, a
/// pattern, a point along it) has nothing left to guess.
/// </summary>
public static partial class BuiltIn
{
    private const string CurvesCategory = "Curves";

    private static IEnumerable<Operation> SpaceCurveOperations() => [CurveLine(), CurvePolyline(), CurveSpline(), CurveOfEdges(), Bridge(), CurveOnFaces(), WhereFacesMeet(), CurveFromViews(), Opening()];

    /// <summary>The warning of a curve that crosses, touches or runs over itself.</summary>
    public const string CrossesItself = "swarf.curve-crosses-itself";

    /// <summary>The warning of a curve made without points that are off.</summary>
    public const string PointOff = "swarf.curve-item-off";

    private static VectorValue At(double x, double y, double z) => new(x, y, z);

    // A curve's points, in order: written in one by one, or a list made elsewhere (a loop's).
    private static Parameter CurvePoints(string what) => new("points", "Points", ValueKind.List)
    {
        Item = new Parameter("point", "Point", ValueKind.Vector),
        Default = new ListValue([At(0, 0, 0), At(0, 0, 20), At(20, 0, 20)]),
        Documentation = $"The points the {what} goes through, in order, from its start: each three lengths, which may be expressions, or a node that gives a " +
                        "point; or a list of points a loop makes.",
    };

    private static ImmutableList<object> PointsGiven(Value points) =>
        [.. ((ListValue)points).Items.Select(p => p is VectorValue v ? (object)v.ToVector() : p)];

    private static string PointsLeftOut(ExportInputs e) => e.LeftOut("points") is { } off ? $", off: {off}" : "";

    // The same, with what the list was made without.
    private static ImmutableList<object> PointsKept(Value points) => Lists.Without(PointsGiven(points), [.. ((ListValue)points).LeftOut]);

    private static CurveValue Curved(IReadOnlyList<int> off, (ImmutableList<Curve> Curve, string? Doubt) made) => new(made.Curve)
    {
        Warnings =
        [
            .. SpaceCurves.PointsOff(off) is { } without ? [new Notice(PointOff, without) { Try = Lists.TurnOn }] : Array.Empty<Notice>(),
            .. made.Doubt is null ? Array.Empty<Notice>() : [new Notice(CrossesItself, made.Doubt) { Try = "Check the points and their order. A sweep along it would run into itself there." }],
        ],
    };

    private static Operation CurveLine() => new()
    {
        Id = "curve.line", DisplayName = "Line in space", Category = CurvesCategory, Icon = "pen-line", NameStem = "line",
        Documentation = "A straight line between two points anywhere in space, running from its Start to its End: a path to sweep along, or a line to put points on.",
        Parameters =
        [
            new Parameter("start", "Start", ValueKind.Vector) { Default = At(0, 0, 0), Grips = i => GripsOf.PointAt(i, "start"), Documentation = "Where it starts: a point, from the model's origin." },
            new Parameter("end", "End", ValueKind.Vector) { Default = At(0, 0, 20), Grips = i => GripsOf.PointAt(i, "end"), Documentation = "Where it ends: another point." },
        ],
        Output = ValueKind.Curve,
        Chain = Chain.None,
        Evaluate = i =>
        {
            try
            {
                return new CurveValue(SpaceCurves.Line(i.Vector("start").ToVector(), i.Vector("end").ToVector()));
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, "end");
            }
        },
        Export = e => $"SpaceCurves.Line({e["start"]}, {e["end"]})",
    };

    private static Operation CurvePolyline() => new()
    {
        Id = "curve.polyline", DisplayName = "Polyline", Category = CurvesCategory, Icon = "corner-up-right", NameStem = "polyline",
        Documentation = "Straight lines from point to point, anywhere in space: a pipe's run or a wire frame's rail, to sweep along. It runs through the points in order. " +
                        "One that crosses itself is made, with a warning saying where.",
        Parameters =
        [
            CurvePoints("polyline"),
            ChoiceOf("ends", "Ends", [new("open", "Open"), new("closed", "Closed")], "open") with
            {
                Documentation = "Open stops at the last point. Closed goes back to the first in a straight line: don't give the first point again.",
            },
        ],
        Output = ValueKind.Curve,
        Chain = Chain.None,
        Evaluate = i =>
        {
            try
            {
                var off = ((ListValue)i["points"]).LeftOut;
                return Curved(off, SpaceCurves.Lines(PointsGiven(i["points"]), i.Choice("ends"), off));
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, "points");
            }
        },
        Export = e => $"SpaceCurves.Polyline({e["points"]}, {Results.String((e.Literal("ends") as ChoiceValue)?.Choice ?? "open")}{PointsLeftOut(e)})",
    };

    private static ChoiceOption[] SplineEnds =>
        [new("open", "Free"), new("leaves", "Start along a direction"), new("arrives", "End along a direction"), new("both", "Both along directions"), new("closed", "Closed")];

    private static Operation CurveSpline() => new()
    {
        Id = "curve.spline", DisplayName = "Curve through points", Category = CurvesCategory, Icon = "spline", NameStem = "spline",
        Documentation = "A smooth curve through points anywhere in space, in order, passing exactly through each. Between them it swings wider the further apart and the " +
                        "sharper the turn: add a point where it should be held in. Two points alone give a straight line, unless an end is given a direction. One that " +
                        "crosses itself is made, with a warning saying where.",
        Parameters =
        [
            CurvePoints("spline"),
            ChoiceOf("ends", "Ends", SplineEnds, "open") with
            {
                Documentation = "Free leaves each end to go the smoothest way; the start, the end or both can be set along a direction, so the curve carries on from " +
                                "something else without a corner; Closed comes back smoothly to the first point: don't give it again.",
            },
            new Parameter("leaves", "Starts along", ValueKind.Vector)
            {
                Default = At(0, 0, 1), OnlyWhen = new UsedWhen("ends", ["leaves", "both"]),
                Documentation = "The way the curve sets off from its first point: only its direction counts, not its length.",
            },
            new Parameter("arrives", "Ends along", ValueKind.Vector)
            {
                Default = At(1, 0, 0), OnlyWhen = new UsedWhen("ends", ["arrives", "both"]),
                Documentation = "The way the curve is going as it reaches its last point: only its direction counts, not its length.",
            },
        ],
        Output = ValueKind.Curve,
        Chain = Chain.None,
        Evaluate = i =>
        {
            var ends = i.Choice("ends");
            var (leaves, arrives) = (ends is "leaves" or "both", ends is "arrives" or "both");
            try
            {
                var off = ((ListValue)i["points"]).LeftOut;
                return Curved(off, SpaceCurves.Smooth(PointsGiven(i["points"]), ends, leaves ? i.Vector("leaves").ToVector() : null, arrives ? i.Vector("arrives").ToVector() : null, off));
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, refused.Code == "swarf.no-direction" ? refused.Said.StartsWith("Starts", StringComparison.Ordinal) ? "leaves" : "arrives" : "points");
            }
        },
        Export = e =>
        {
            var ends = (e.Literal("ends") as ChoiceValue)?.Choice ?? "open";
            var ways = (ends is "leaves" or "both" ? $", leaves: {e["leaves"]}" : "") + (ends is "arrives" or "both" ? $", arrives: {e["arrives"]}" : "");
            return $"SpaceCurves.Spline({e["points"]}, {Results.String(ends)}{ways}{PointsLeftOut(e)})";
        },
    };

    private static Operation CurveOfEdges() => new()
    {
        Id = "curve.of-edges", DisplayName = "Curve from edges", Category = CurvesCategory, Icon = "route", NameStem = "curve",
        Documentation = "Edges of a solid that join end to end, as one curve that follows them as the solid changes: a rail along a rim, a path round a lip. Edges " +
                        "that don't join, or that branch, are refused, saying where. Give it a Start to choose where it starts: a sweep, copies or text along " +
                        "it then start there too. With none given: " + StartsAt,
        Parameters =
        [
            new Parameter("edges", "Edges", ValueKind.Edges)
            {
                AlsoAccepts = [ValueKind.Sketch, ValueKind.Curve], Picking = "the curve runs along",
                WhenMissing = "Pick the edges in the view: one, or several that join end to end.",
                Documentation = "The edges, picked in any order; or a sketch of one curve; or a curve, to start it somewhere else.",
            },
            new Parameter("start", "Start", ValueKind.Edges)
            {
                AlsoAccepts = [ValueKind.Vector], Optional = true, NotGiven = "not given: by Swarf's rule", Picking = "that meet at the corner to start from, or the corner itself", CornerOf = "edges",
                Documentation = "Where the curve starts: a corner of it, by an edge that ends there and nowhere else on the curve (one standing up from a rim's " +
                                "corner), or by several that meet only there, which are remembered and followed as the solid changes; or a point on it, from " +
                                "a node such as Point along a curve. A point a little off it, by up to a hundredth of the curve's size, is moved to the nearest " +
                                "place on it, with a warning. By a point, a closed curve may start anywhere, part-way along an " +
                                "edge too; an open one starts only at one of its ends, and runs to the other. Anything else is an " +
                                "error saying why, never another start.",
            },
            new Parameter("reverse", "Run the other way", ValueKind.Boolean)
            {
                Default = new BooleanValue(false),
                Documentation = "Start from its other end; a closed one, from the same start the other way round. An open one given a Start already says which " +
                                "way it runs, so this is refused with it.",
            },
        ],
        Output = ValueKind.Curve,
        Chain = Chain.None,
        Takes = ["edges", "start", "reverse"],
        Evaluate = i =>
        {
            try
            {
                Expectation? took = null;
                var (curve, doubt) = SpaceCurves.Started(Along(i["edges"]), ((BooleanValue)i["reverse"]).Boolean, Taking(t => took = t, i["edges"], i["edges"]), StartOf(i));
                // On the plane of the sketch it is of, which text along it stands on.
                return new CurveValue(curve)
                {
                    Took = took, Frame = i["edges"] switch { SketchValue k => k.Frame, SelectionValue s => s.Frame, CurveValue c => c.Frame, _ => null },
                    Warnings = doubt is null ? [] : [new Notice("swarf.start-moved", doubt) { Try = "Give a point on the curve, such as one from Point along a curve, if it should start exactly there." }],
                };
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, refused.Code == "swarf.start-and-reverse" ? "reverse" : refused.Code.StartsWith("swarf.start-", StringComparison.Ordinal) ? "start" : "edges");
            }
        },
        Export = e => $"SpaceCurves.OfEdges({e["edges"]}, {e["reverse"]}{Taking(e, "edges", "edges")}{(e.Given("start") ? $", start: {e["start"]}" : "")})",
    };

    // Where the maker says a curve starts, as SpaceCurves takes it; null where they don't.
    private static object? StartOf(Inputs i) => !i.Given("start") ? null : i["start"] switch
    {
        VectorValue v => v.ToVector(),
        EdgesValue e => e.Edges,
        var other => throw new ArgumentException($"A curve starts at a point or where edges meet, not {other.Worded}."),
    };
}
