using Kerf.Modeling;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Points taken from geometry (step 10 of docs/kerf-features.md): part-way along a curve or an edge, and where one meets a
/// face. Each gives a vector, the kind a point already is, from the model's origin: so a Move, an axis through a point, a
/// Hole's At, a sketch's plane or a list of points takes one with nothing of its own. Their rules are
/// <see cref="SpaceCurves"/>, which the C# export writes with them.
/// </summary>
public static partial class BuiltIn
{
    private static IEnumerable<Operation> Points() => [PointAlong(), PointMeeting()];

    /// <summary>Whether an operation gives a point: a vector that is a place, which the view marks.</summary>
    public static bool IsPoint(string operation) => operation.StartsWith("point.", StringComparison.Ordinal);

    /// <summary>What a curve taken from geometry starts at and which way it goes, as the guide and the inspector say it.</summary>
    internal const string StartsAt = "A curve or a sketch's open curves start where they were made or drawn from. Edges picked on a solid start at the lower " +
                                     "end (level, the end towards −X, else −Y), whatever order they were picked in or the model built them in. A closed loop " +
                                     "of edges, or a closed sketch, starts at its point furthest towards +X (then +Y, then +Z) and runs anticlockwise seen " +
                                     "from above (else from +X, else +Y).";

    // How to start somewhere else, for what is given edges or a curve to go along.
    private const string StartsElsewhere = " To start elsewhere, put a Curve from edges between and give it a Start.";

    /// <summary>One curve to work along: a curve, a sketch's, or edges picked on a solid.</summary>
    private static Parameter CurveInput(string name, string display) => new(name, display, ValueKind.Curve)
    {
        AlsoAccepts = [ValueKind.Edges, ValueKind.Sketch],
        WhenMissing = $"Pick an edge of a solid in the view, or choose a curve or a sketch above this node as its {display} in the inspector.",
    };

    // What a curve's input was given, as SpaceCurves takes it.
    private static object Along(Value value) => value switch
    {
        CurveValue c => c.Segments,
        EdgesValue e => e.Edges,
        SketchValue k => k.Sketch,
        _ => throw new ArgumentException($"A curve is a curve, a sketch's curves or edges, not {value.Worded}."),
    };

    // What a node's rule took, kept with its result for the evaluator to check against what the node remembers: told by the shape
    // its edges, or its face, are of, and by which of their shape's edges the curve is of.
    private static SpaceCurves.Took Taking(Action<Expectation> told, Value? by, Value? curve) =>
        (kind, places, chosen, others, course, among) => told(Expectation.OfPlaces(kind, places, chosen, others, course, among, by is null ? null : ShapeOf(by), curve is null ? null : ShapeOf(curve)));

    private static ModelShape? ShapeOf(Value value) => value switch
    {
        SelectionValue selection => selection.Of,
        SketchValue sketch => sketch.Sketch,
        _ => null,
    };

    // The same in the exported code: what the rule took, checked there against what the node remembers. Nothing, for a node that
    // remembers nothing at all (a graph built without it).
    private static string Taking(ExportInputs e, string? by, string? curve)
    {
        string Shape(string? name) => name is null ? "null" : e.HasShape(name) ? e.Of(name) : e.Kind(name) == ValueKind.Sketch ? e[name] : "null";
        return e.Remembers is not { } check ? "" : $", took: (kind, places, chosen, others, course, among) => {check($"kind, places, chosen, others, course, among, {Shape(by)}, {Shape(curve)}")}";
    }

    // A rule of the curves' and points' own refused: the node's error, on the input it is about.
    private static ErrorValue RefusedAt(Refused refused, string input) => ErrorValue.Of(refused) with { Input = input };

    private static ChoiceOption[] MeasuredAs => [new("part", "Part of the way"), new("distance", "A distance")];

    private static Operation PointAlong() => new()
    {
        Id = "point.along", DisplayName = "Point along a curve", Category = PlanesCategory, Icon = "circle-dot", NameStem = "point",
        Documentation = "The point part-way along an edge or a curve, measured along its true length: half way along a bent edge is half of the bend. " +
                        "It follows the curve as the model changes, and goes wherever a point is taken: a Hole's At, a Move, an axis through a point. " + StartsAt + StartsElsewhere,
        Parameters =
        [
            CurveInput("curve", "Curve") with
            {
                Picking = "the point lies along",
                Documentation = "What the point is on: an edge of a solid, or several that join end to end; a curve; or a sketch of one curve.",
            },
            ChoiceOf("measured", "Measured", MeasuredAs, "part") with { Documentation = "As part of the whole length, or as a distance from the start." },
            new Parameter("part", "Part", ValueKind.Number)
            {
                Dimension = Dimension.None, Default = new NumberValue(0.5, Dimension.None), Minimum = 0, Maximum = 1, OnlyWhen = new UsedWhen("measured", ["part"]),
                Documentation = "How much of the length, from the start: 0 is the start, 0.5 half way, 1 the end.",
            },
            new Parameter("distance", "Distance", ValueKind.Number)
            {
                Dimension = Dimension.Length, Default = new NumberValue(10, Dimension.Length), Minimum = 0, OnlyWhen = new UsedWhen("measured", ["distance"]),
                Grips = GripsOf.AlongCurve,
                Documentation = "How far along the curve from its start.",
            },
            new Parameter("reverse", "From the other end", ValueKind.Boolean)
            {
                Default = new BooleanValue(false),
                Documentation = "Measure from the curve's other end; round a closed one, from the same start the other way.",
            },
        ],
        Output = ValueKind.Vector,
        Chain = Chain.None,
        Takes = ["curve", "reverse"],
        Evaluate = i =>
        {
            var measured = i.Choice("measured");
            try
            {
                Expectation? took = null;
                var at = SpaceCurves.Along(Along(i["curve"]), measured, i.Number(measured), ((BooleanValue)i["reverse"]).Boolean, Taking(t => took = t, i["curve"], i["curve"]));
                return new VectorValue(at.X, at.Y, at.Z) { Took = took };
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, refused.Code == "swarf.past-the-end" ? "distance" : "curve");
            }
        },
        Export = e =>
        {
            var measured = (e.Literal("measured") as ChoiceValue)?.Choice ?? "part";
            return $"SpaceCurves.Along({e["curve"]}, {Results.String(measured)}, {e[measured]}, {e["reverse"]}{Taking(e, "curve", "curve")})";
        },
    };

    private static ChoiceOption[] WhichMeeting => [new("only", "The only one"), new("first", "The first"), new("last", "The last"), new("number", "By number")];

    private static Operation PointMeeting() => new()
    {
        Id = "point.meeting", DisplayName = "Point where a curve meets a face", Category = PlanesCategory, Icon = "circle-dot", NameStem = "point",
        Documentation = "The point where an edge or a curve passes through a face, or ends on it. Where it meets the face more than once, the node says so, " +
                        "with each place numbered from the curve's start, until you choose which. One that lies in the face has no one point there and is " +
                        "refused; one that only touches it is used, with a warning. A face ends at its edges and a curve at its ends. " + StartsAt + StartsElsewhere,
        Parameters =
        [
            CurveInput("curve", "Curve") with
            {
                Picking = "that meets the face",
                Documentation = "An edge of a solid, or several that join end to end; a curve; or a sketch of one curve.",
            },
            new Parameter("face", "Face", ValueKind.Faces)
            {
                Picking = "the curve meets",
                Documentation = "One face, flat or curved, usually of another solid.",
                WhenMissing = "Pick the face the curve meets, in the view.",
            },
            ChoiceOf("which", "Which", WhichMeeting, "only") with
            {
                Documentation = "Which place, where there are several: counted along the curve from its start.",
            },
            new Parameter("number", "Number", ValueKind.Number)
            {
                Dimension = Dimension.None, Default = new NumberValue(1, Dimension.None), Minimum = 1, OnlyWhen = new UsedWhen("which", ["number"]),
                Documentation = "Which place, counted from 1 at the curve's start. Where an edit adds or takes away a meeting, so that the count moves, the node warns.",
            },
        ],
        Output = ValueKind.Vector,
        Chain = Chain.None,
        Takes = ["curve", "face", "which", "number"],
        Evaluate = i =>
        {
            try
            {
                var which = i.Choice("which");
                Expectation? took = null;
                var (at, doubt) = SpaceCurves.Chosen(Along(i["curve"]), i.Faces("face").Faces, which, which == "number" ? i.Number("number") : 1, Taking(t => took = t, i["face"], i["curve"]));
                return new VectorValue(at.X, at.Y, at.Z)
                {
                    Took = took,
                    Warnings = doubt is null ? [] :
                    [
                        new Notice(OnlyTouches, doubt) { Try = "Move the curve or the face so that it passes through, if that is what you meant." },
                    ],
                };
            }
            catch (Refused refused)
            {
                return RefusedAt(refused, refused.Code switch
                {
                    "swarf.not-one-curve" => "curve",
                    "swarf.several-meetings" => "which",
                    "swarf.no-such-meeting" => "number",
                    _ => "face",
                });
            }
        },
        Export = e =>
        {
            var which = (e.Literal("which") as ChoiceValue)?.Choice ?? "only";
            return $"SpaceCurves.Meeting({e["curve"]}, {e["face"]}, {Results.String(which)}{(which == "number" ? $", {e["number"]}" : "")}{Taking(e, "face", "curve")})";
        },
    };

    /// <summary>The warning of a curve that only touches the face it was asked to meet.</summary>
    public const string OnlyTouches = "swarf.only-touches";
}
