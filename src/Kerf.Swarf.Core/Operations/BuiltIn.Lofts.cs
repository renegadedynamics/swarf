using Kerf.Modeling;
using Kerf.Geometry;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>Loft: a solid through sections, how it goes between them, and how it leaves the first and arrives at the last.</summary>
public static partial class BuiltIn
{
    // How a loft goes between its sections: one choice, as Kerf's three ways are (it was a yes-or-no, Ruled, before 0.13).
    private const string SmoothLoft = "smooth", NoBulgeLoft = "no-bulge", StraightLoft = "straight";

    private static ChoiceOption[] LoftBetween => [new(SmoothLoft, "Smooth"), new(NoBulgeLoft, "Don't bulge"), new(StraightLoft, "Straight")];

    private static ChoiceOption[] LoftJoins => [new("shape", "By shape"), new("drawn", "In drawing order"), new(NamedJoins, "At named points")];

    private const string NamedJoins = "named";

    private const string FreeEnd = "free", SquareEnd = "square", AlongEnd = "along", TangentEnd = "tangent", CurvatureEnd = "curvature";

    private static ChoiceOption[] LoftEnds =>
    [
        new(FreeEnd, "Free"), new(SquareEnd, "Square to the section"), new(AlongEnd, "Along a direction"),
        new(TangentEnd, "Carry on faces"), new(CurvatureEnd, "Carry on faces, curvature too"),
    ];

    // How long Kerf may take to prove a curvature end, in seconds, by the choice's key. No "for ever": Kerf's proof can't be
    // stopped once begun, so a loft that never finished would hold its part of the computer until Swarf closed.
    private static readonly IReadOnlyDictionary<string, double> LoftTimes =
        new Dictionary<string, double>(StringComparer.Ordinal) { ["20-seconds"] = 20, ["2-minutes"] = 120, ["10-minutes"] = 600 };

    private static ChoiceOption[] LoftTries => [new("20-seconds", "20 seconds"), new("2-minutes", "2 minutes"), new("10-minutes", "10 minutes")];

    /// <summary>
    /// A solid through sketches placed one above another (a funnel, a transition from square to round): Kerf's Loft.
    /// Smooth by default; straight joins neighbouring sections with straight sides.
    /// </summary>
    private static Operation Loft() => new()
    {
        Id = "op.loft", DisplayName = "Loft", Category = "Features", Icon = "layers", NameStem = "loft",
        Documentation = "A solid through a list of sketches, in order, each drawn where it belongs, its Plane one such as XY + 15 mm: a funnel, a " +
                        "square becoming round. The first or the last may be a point, where the solid closes to a tip. Start and End say how it " +
                        "leaves the first section and arrives at the last, such as carrying on the faces of the solid it grows from. Every " +
                        "section must have the same number of holes.",
        Parameters =
        [
            new Parameter("sections", "Sections", ValueKind.List)
            {
                Documentation = "The sketches to loft through, in order. The first or the last may be a point instead: a Vector, or a sketch " +
                                "of one point.",
                // A list is what it takes, and a sketch alone isn't one: say how to make it, as the guide's loft does.
                WhenMissing = "Add a List (under Structure) above the Loft and put the sketches to loft through in its block, in order: two or more, " +
                              "each on a plane of its own (such as XY + 15 mm). Then choose the List as the Loft's Sections in the inspector.",
            },
            ChoiceOf("between", "Between sections", LoftBetween, SmoothLoft) with
            {
                Documentation = "How it goes from each section to the next. Smooth: curved through them all, which may bulge past them. Don't " +
                                "bulge: curved, but kept between the sections (where it can't be, the node says how far it strays). Straight: " +
                                "straight sides from each to the next, with an edge at each section between, and no choice of Start or End.",
            },
            ChoiceOf("joins", "Join corners", LoftJoins, "shape") with
            {
                // Kerf 0.12 matches corners by shape; the owner wants drawing order still to be had (15 December 2026).
                Documentation = "How each section's corners join the next's: by shape (a corner to the one most like it, never a reflex corner to " +
                                "a convex one, whichever vertex each was drawn from), or in drawing order (vertex to vertex from the vertex each " +
                                "section was drawn from, as Swarf joined them before 0.12); or at named points, from each point with a name on one " +
                                "section to the point of that name on the next, and the corners between in order. One name on each section says where " +
                                "to start. Name a point in its sketch, or with Name a point; every section needs every name.",
            },
            .. LoftEnd("start", "Start", "leaves the first section"),
            .. LoftEnd("end", "End", "arrives at the last section"),
            ChoiceOf("try-for", "Try for", LoftTries, "20-seconds") with
            {
                // Kerf times nothing but the proof of a curvature end.
                OnlyWhen = new UsedWhen("start", [CurvatureEnd]) { Or = new UsedWhen("end", [CurvatureEnd]) },
                Tucked = true,
                Documentation = "How long Kerf may take to prove that the loft bends as the faces do. Most take a moment. One that runs out is " +
                                "refused, never shown unproved; a busy computer takes longer, so try for longer if a loft that built is refused, or " +
                                "try the same again when the computer is quiet.",
            },
            .. Combining("loft"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("sections", carriesOn: null).OrCarriesOn("target"),
        Evaluate = EvaluateLoft,
        // Swarf's own rules round Kerf's Loft (Lofts), as the node runs them: a failure is Kerf's or theirs, in the code as in the graph.
        Export = e =>
        {
            var set = new List<string>
            {
                $"Interpolation = LoftInterpolation.{Chosen(e.Literal("between")) switch { StraightLoft => "Straight", NoBulgeLoft => "NoOvershoot", _ => "Smooth" }}",
                $"CornerPairing = CornerPairing.{((e.Literal("joins") as ChoiceValue)?.Choice == "drawn" ? "DrawingOrder" : "Matched")}", // for named points, how an outline without one joins
            };
            foreach (var (name, property) in new[] { ("start", "Start"), ("end", "End") })
            {
                if (ExportedEnd(e, name) is { } end)
                {
                    set.Add($"{property} = {end}");
                }
            }

            if (e.Given("try-for") && LoftTimes[((ChoiceValue)e.Literal("try-for")!).Choice] is var seconds && seconds != 20)
            {
                set.Add($"TimeLimit = TimeSpan.FromSeconds({Results.CSharp(seconds)})");
            }

            return Combined(e, "loft", $"Lofts.Made({e["sections"]}.Cast<object>(), new ModelLoftOptions {{ {string.Join(", ", set)} }}{(Chosen(e.Literal("joins")) == NamedJoins ? ", named: true" : "")})");
        },
    };

    private static string? Chosen(Value? value) => (value as ChoiceValue)?.Choice;

    // One end's inputs: how, and what that way needs. Alike at both ends, so a maker learns them once.
    private static Parameter[] LoftEnd(string name, string display, string does) =>
    [
        ChoiceOf(name, display, LoftEnds, FreeEnd) with
        {
            // A straight loft has no ends to shape: its sides are set by the sections alone (Kerf refuses the two together).
            OnlyWhen = new UsedWhen("between", [SmoothLoft, NoBulgeLoft]),
            Documentation = $"How the loft {does}. Free: as the sections alone shape it. Square to the section: straight out of its plane, or " +
                            "leaning by a taper. Along a direction: all of it one way. Carry on faces: running on from the faces beside the section " +
                            "with no crease, as a handle grows from a boss; or with their curvature too, so a reflection runs on across the edge. At a " +
                            "point, Free makes a sharp tip, and Square or Along a rounded nose: Square points it along the line from the middle of " +
                            "the section beside it, so it leans where the point isn't over that middle; Along a direction, such as Z, points it that way.",
        },
        new Parameter($"{name}-taper", $"{display} taper", ValueKind.Number)
        {
            OnlyWhen = new UsedWhen(name, [SquareEnd]), Tucked = true,
            Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle), Minimum = -89, Maximum = 89, Grips = i => LoftTaper(i, name),
            Documentation = "How far the sides lean off square beside the section: a positive angle leans them in, so the loft is narrower just " +
                            "past the section than at it; negative leans them out. The same at both ends. A hole's sides lean the other way. 0° is square.",
        },
        AxisInput($"{name}-direction", $"{display} direction", "Z") with
        {
            OnlyWhen = new UsedWhen(name, [AlongEnd]),
            Documentation = "The line the loft runs along there: a standard axis, an axis node, a straight edge, or a face for its normal. Which way " +
                            "along it doesn't matter: the loft always runs on from its first section towards its last. It can't lie in the section's plane.",
        },
        new Parameter($"{name}-faces", $"{display} faces", ValueKind.Faces)
        {
            OnlyWhen = new UsedWhen(name, [TangentEnd, CurvatureEnd]), OfSolid = true, Picking = "the loft carries on",
            Documentation = "The faces beside the section that the loft carries on, whose edges the section lies along: the sides of the solid it " +
                            "grows from. Every part of the section's edge must lie on one of them. Faces it doesn't touch are passed over.",
            WhenMissing = $"Choose A selector for its {display} faces, then click the faces beside the section, which the loft is to carry on.",
        },
        new Parameter($"{name}-weight", $"{display} weight", ValueKind.Number)
        {
            OnlyWhen = new UsedWhen(name, [FreeEnd]) { Unless = true },
            Dimension = Dimension.None, Minimum = 0, MinimumExclusive = true, Optional = true, EmptyIsDriven = true,
            NotGiven = "not given: 1, or less for a curvature end that would balloon, which the node says",
            Documentation = "How far the loft goes on that way before it turns towards the next section: 1 is its usual pace, 2 carries on twice as " +
                            "hard, 0.5 turns sooner. At a point, how full the nose is. Too much folds the loft, and it is refused with the most that builds; " +
                            "under 0.1 it turns so soon that the edge looks like a crease, and the node says so.",
        },
    ];

    private static Value EvaluateLoft(Inputs i)
    {
        var items = ((ListValue)i["sections"]).Items;
        var sections = new List<object>();
        for (var n = 0; n < items.Count; n++)
        {
            switch (items[n])
            {
                case VectorValue v:
                    sections.Add(new Vector3D(v.X, v.Y, v.Z));
                    break;
                case SketchValue { Sketch: var sketch }:
                    // A sketch of one point is that point; any other with no faces has nothing to loft through.
                    if (!(sketch.Edges().Count == 0 && Holes.PointsOf(sketch).Count == 1) && NoFaces(sketch, $"loft through (section {n + 1})") is { } faceless)
                    {
                        return faceless;
                    }

                    sections.Add(sketch);
                    break;
                default:
                    return new ErrorValue("swarf.wrong-argument", $"Sections must all be sketches, or a point first or last; item {n} is {items[n].Summary}.");
            }
        }

        try
        {
            var between = i.Choice("between");
            var options = new ModelLoftOptions
            {
                Interpolation = between switch
                {
                    SmoothLoft => LoftInterpolation.Smooth,
                    NoBulgeLoft => LoftInterpolation.NoOvershoot,
                    StraightLoft => LoftInterpolation.Straight,
                    _ => throw new ArgumentOutOfRangeException(nameof(i), between, "Not a way for a loft to go between its sections."),
                },
                CornerPairing = i.Choice("joins") switch
                {
                    "shape" or NamedJoins => CornerPairing.Matched, // named: how an outline with no named point joins
                    "drawn" => CornerPairing.DrawingOrder,
                    var other => throw new ArgumentOutOfRangeException(nameof(i), other, "Not a way to join a loft's corners."),
                },
                Start = EndOf(i, "start"),
                End = EndOf(i, "end"),
                TimeLimit = TimeSpan.FromSeconds(Given(i, "try-for") ? LoftTimes[i.Choice("try-for")] : 20),
            };
            // Lofts.Made's steps, as the exported code runs them, but keeping Kerf's own refusal, and its infos, for the node.
            var shapes = Lofts.SectionsOf(sections);
            var named = i.Choice("joins") == NamedJoins;
            var made = named ? Lofts.AtNames(sections, shapes, options) : Lofts.Lofted(shapes, options);
            return made.TryGetValue(out var lofted)
                ? Combined(i, "loft", Result<Part>.Success(lofted.Part, [.. made.Diagnostics, .. Lofts.Held(lofted, shapes), .. named ? [] : Lofts.Unjoined(sections, shapes)]))
                : ErrorValue.From(made);
        }
        catch (Refused refused)
        {
            return Refusal(refused);
        }
    }

    // An input the node's choices use, and has: a straight loft has no ends, and a weight may be left out.
    private static bool Given(Inputs i, string name) => i.All.Any(kv => kv.Key == name);

    private static SectionCondition EndOf(Inputs i, string end)
    {
        if (!Given(i, end))
        {
            return new SectionCondition.Free();
        }

        double? weight = Given(i, $"{end}-weight") ? i.Number($"{end}-weight") : null;
        return i.Choice(end) switch
        {
            FreeEnd => new SectionCondition.Free(),
            SquareEnd => new SectionCondition.Perpendicular(weight ?? 1, Angle.FromDegrees(i.Number($"{end}-taper"))),
            AlongEnd => new SectionCondition.Along(DirectionOf(i.Axis($"{end}-direction")), weight ?? 1),
            TangentEnd => new SectionCondition.Tangent(((FacesValue)i[$"{end}-faces"]).Faces, weight ?? 1),
            // No weight is Kerf's own case: it shortens an end that would balloon, and says so. One given is kept.
            CurvatureEnd => new SectionCondition.Curvature(((FacesValue)i[$"{end}-faces"]).Faces, weight),
            var other => throw new ArgumentOutOfRangeException(nameof(i), other, "Not a way for a loft to meet its end."),
        };
    }

    private static Vector3D DirectionOf(Axis3D axis) => new(axis.Direction.X, axis.Direction.Y, axis.Direction.Z);

    // The same as C#, or null for a free end, which is Kerf's default.
    private static string? ExportedEnd(ExportInputs e, string end)
    {
        if (!e.Given(end))
        {
            return null;
        }

        var weight = e.Given($"{end}-weight") ? e[$"{end}-weight"] : null;
        return Chosen(e.Literal(end)) switch
        {
            SquareEnd => $"new SectionCondition.Perpendicular({weight ?? "1"}, Angle.FromDegrees({e[$"{end}-taper"]}))",
            AlongEnd => $"new SectionCondition.Along(DirectionOf({e[$"{end}-direction"]}){Weighted(weight)})",
            TangentEnd => $"new SectionCondition.Tangent({e[$"{end}-faces"]}{Weighted(weight)})",
            CurvatureEnd => $"new SectionCondition.Curvature({e[$"{end}-faces"]}{Weighted(weight)})",
            _ => null,
        };

        static string Weighted(string? weight) => weight is null ? "" : $", {weight}";
    }

    /// <summary>
    /// An end's taper: a ring at the middle of the section's edge furthest from its middle, turned about that edge, nought
    /// straight out of the section into the loft and a positive angle towards the section's inside, as the sides lean. None
    /// at a point, or where the sections aren't known.
    /// </summary>
    private static IReadOnlyList<Grip> LoftTaper(GripInputs i, string end) => GripsOf.Safely(() =>
    {
        if (i["sections"] is not ListValue { Items: { Count: >= 2 } items })
        {
            return [];
        }

        var (section, next) = end == "start" ? (items[0], items[1]) : (items[^1], items[^2]);
        if (section is not SketchValue { Sketch: var sketch } || sketch.Faces() is not [var face] ||
            (next is VectorValue tip ? new Point3D(tip.X, tip.Y, tip.Z) : GripsOf.CentreOf(next)) is not { } towards || GripsOf.Unit(face.NormalAt()) is not { } normal)
        {
            return [];
        }

        var centre = face.Center();
        var (edge, at) = face.Edges().Select(e => (Edge: e, At: e.PositionAt(0.5))).MaxBy(e => GripsOf.Length(GripsOf.Minus(e.At, centre)));
        var into = GripsOf.Dot(normal, GripsOf.Minus(towards, centre)) < 0 ? GripsOf.Times(normal, -1) : normal;
        if (GripsOf.Unit(GripsOf.Cross(edge.TangentAt(0.5), normal)) is not { } inwards)
        {
            return [];
        }

        // Towards the inside: at the outline's furthest edge that is towards the middle.
        inwards = GripsOf.Dot(inwards, GripsOf.Minus(centre, at)) < 0 ? GripsOf.Times(inwards, -1) : inwards;
        return [new Grip(GripKind.Turn, at, GripsOf.Cross(into, inwards)) { Zero = into, Radius = Math.Max(GripsOf.Length(GripsOf.Minus(at, centre)) / 2, 1) }];
    });
}
