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

    // Whether it runs from its first section to its last, or on round to the first again. Kerf's ring has no ends to shape, follows
    // nothing and closes to no point, so all of that hangs from this one choice.
    private const string OpenLoft = "open", RingLoft = "ring";

    private static ChoiceOption[] LoftCloses => [new(OpenLoft, "Open"), new(RingLoft, "Joined in a ring")];

    // What it follows besides its sections.
    private const string FollowNothing = "sections", FollowRails = "rails", FollowCentreline = "centreline", FollowBoth = "both";

    private static ChoiceOption[] LoftFollows =>
        [new(FollowNothing, "The sections alone"), new(FollowRails, "Rails"), new(FollowCentreline, "A centreline"), new(FollowBoth, "Rails and a centreline")];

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
                              InWords.Fixed("each on a plane of its own (such as XY + 15 mm). Then choose the List as the Loft's Sections in the inspector."),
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
            ChoiceOf("ends", "Ends", LoftCloses, OpenLoft) with
            {
                Tucked = true,
                Documentation = "Open: it runs from the first section to the last, and each closes an end of the solid. Joined in a ring: the last section " +
                                "runs on to the first, as a handle or a frame goes all the way round, so it needs three sections or more, each given " +
                                "once. A ring has no Start or End, follows no rails or centreline, and can't be Don't bulge. If its sections turn on as " +
                                "they go round, so that the corners don't come back to where they started, name a corner on each to say which runs to which.",
            },
            ChoiceOf("follow", "Follow", LoftFollows, FollowNothing) with
            {
                Tucked = true, OnlyWhen = new UsedWhen("ends", [OpenLoft]),
                Documentation = "What shapes it between its sections besides the sections. Rails: curves its sides run along, such as the edge of a " +
                                "bottle seen from the side. A centreline: a curve it keeps square to all the way, so it bends as a pipe does.",
            },
            new Parameter("rails", "Rails", ValueKind.List)
            {
                OnlyWhen = new UsedWhen("follow", [FollowRails, FollowBoth]),
                Item = new Parameter("rail", "Rail", ValueKind.Curve) { AlsoAccepts = [ValueKind.Edges, ValueKind.Sketch] },
                Documentation = "The curves the loft's sides run along, exactly: each a curve, a sketch of one open curve, or edges (a Curve from edges). Each " +
                                "must cross the edge of every section, once, and turn no corner between them; it may run on past the first and the last, " +
                                "and may be drawn either way. At a point, it must pass through the point, and the point be over the middle of the sections: for a " +
                                "boat's bow, end on a small section instead. Between rails the sections are turned " +
                                "and scaled to reach them. A rail can't run along a hole.",
                WhenMissing = "Add a curve to the Loft's Rails, in the inspector: one that crosses the edge of every section, such as a Curve through points.",
            },
            new Parameter("centreline", "Centreline", ValueKind.Curve)
            {
                AlsoAccepts = [ValueKind.Edges, ValueKind.Sketch], OnlyWhen = new UsedWhen("follow", [FollowCentreline, FollowBoth]),
                Documentation = "The curve the loft is kept square to: a curve, a sketch's open curves, or edges, turning smoothly. It must pass through every " +
                                "section's plane, in the sections' order; it needn't pass through the sections themselves. A section that isn't square " +
                                "to it leans the loft beside it, and the node says so. On a closed curve, the loft goes round the way the sections' order does.",
                WhenMissing = "Choose the curve the Loft is to keep square to: a sketch's open curves, or a curve such as Curve through points, then choose it as the Loft's Centreline in the inspector.",
            },
            .. LoftEnd("start", "Start", "leaves the first section"),
            .. LoftEnd("end", "End", "arrives at the last section"),
            // Kerf times nothing but the proof of a curvature end.
            TryForInput(new UsedWhen("start", [CurvatureEnd]) { Or = new UsedWhen("end", [CurvatureEnd]) },
                "Kerf may take to prove that the loft bends as the faces do", "a loft"),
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
            if (Chosen(e.Literal("ends")) == RingLoft)
            {
                set.Add("Closed = true");
            }

            foreach (var (name, property) in new[] { ("start", "Start"), ("end", "End") })
            {
                if (ExportedEnd(e, name) is { } end)
                {
                    set.Add($"{property} = {end}");
                }
            }

            if (TryForSeconds(e) is { } seconds)
            {
                set.Add($"TimeLimit = TimeSpan.FromSeconds({seconds})");
            }

            var more = new List<string>();
            foreach (var (name, given) in new[] { ("rails", e.Given("rails")), ("centreline", e.Given("centreline")) }.Where(x => x.Item2))
            {
                more.Add($"{name}: {e[name]}");
            }

            foreach (var name in new[] { "sections", "rails" }.Where(e.Given))
            {
                if (e.LeftOut(name) is { } off)
                {
                    more.Add($"{name}Off: {off}");
                }
            }

            if (Chosen(e.Literal("joins")) == NamedJoins)
            {
                more.Insert(0, "named: true");
                more.Add("gone: PointNames.GoneFrom");
            }

            return Combined(e, "loft", $"Lofts.Made({e["sections"]}.Cast<object>(), new ModelLoftOptions {{ {string.Join(", ", set)} }}{string.Concat(more.Select(m => $", {m}"))})");
        },
    };

    // What the loft says of what it was given: the items of its Lists that are off, and the names its sections lost.
    private static IEnumerable<Notice> LoftSaid(Inputs i, params string[] lists)
    {
        foreach (var name in lists.Where(i.Given))
        {
            if (Lofts.LeftOut(name, ((ListValue)i[name]).LeftOut) is { } words)
            {
                yield return new Notice(Lofts.ItemOff, words) { Try = "If that isn't meant, turn it on again; if it is, take it out of the list." };
            }
        }

        if (i.Choice("joins") == NamedJoins && Lofts.Without(((ListValue)i["sections"]).Items.OfType<SketchValue>().SelectMany(s => s.NamesGone)) is { } gone)
        {
            yield return new Notice(Lofts.NamesDropped, gone)
            {
                Try = "If the loft is to join there too, name the point again after that step, with Name a point. If it isn't, take the name away before the step.",
            };
        }
    }

    private static string? Chosen(Value? value) => (value as ChoiceValue)?.Choice;

    // One end's inputs: how, and what that way needs. Alike at both ends, so a maker learns them once.
    private static Parameter[] LoftEnd(string name, string display, string does) =>
    [
        ChoiceOf(name, display, LoftEnds, FreeEnd) with
        {
            // A straight loft has no ends to shape: its sides are set by the sections alone (Kerf refuses the two together).
            // A ring has none at all.
            OnlyWhen = new UsedWhen("between", [SmoothLoft, NoBulgeLoft]) { And = new UsedWhen("ends", [OpenLoft]) },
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
            // A centreline sets how fast the loft leaves its ends, and Kerf takes no weight with one.
            OnlyWhen = new UsedWhen(name, [FreeEnd]) { Unless = true, And = new UsedWhen("follow", [FollowCentreline, FollowBoth]) { Unless = true } },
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
                    return new ErrorValue("swarf.wrong-argument", $"Sections must all be sketches, or a point first or last; item {n} is {items[n].Worded}.");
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
                Closed = i.Choice("ends") == RingLoft,
                Start = EndOf(i, "start"),
                End = EndOf(i, "end"),
                TimeLimit = TimeSpan.FromSeconds(TryForSeconds(i)),
            };
            // Lofts.Made's steps, as the exported code runs them, but keeping Kerf's own refusal, and its infos, for the node.
            var shapes = Lofts.SectionsOf(sections, options.Closed);
            if (i.Given("rails"))
            {
                options = At("rails", () => Lofts.Following(options, rails: ((ListValue)i["rails"]).Items.Select(Followed)));
            }

            if (i.Given("centreline"))
            {
                options = At("centreline", () => Lofts.Following(options, centreline: Along(i["centreline"])));
            }

            var named = i.Choice("joins") == NamedJoins;
            var made = Lofts.Joining(sections, shapes, options, named);
            if (!made.TryGetValue(out var lofted))
            {
                return ErrorValue.From(made);
            }

            var loft = Combined(i, "loft", Result<Part>.Success(lofted.Part, [.. made.Diagnostics, .. Lofts.Held(lofted, shapes, options), .. named ? [] : Lofts.Unjoined(sections, shapes)]));
            loft = loft is PartValue solid ? solid with { Loft = new LoftFound(lofted.Part, lofted.Report, shapes, options) } : loft;
            return loft is ErrorValue ? loft : loft with { Warnings = [.. loft.Warnings, .. LoftSaid(i, "sections", "rails")] };
        }
        catch (RefusedInput refused)
        {
            return RefusedAt(refused.Refused, refused.Input);
        }
        catch (Refused refused)
        {
            return Refusal(refused);
        }

        // A list's item as Lofts takes one: what is no curve is left as it is, for Lofts to refuse by its number.
        static object Followed(Value rail) => rail is CurveValue or EdgesValue or SketchValue ? Along(rail) : rail;

        static ModelLoftOptions At(string input, Func<ModelLoftOptions> following)
        {
            try
            {
                return following();
            }
            catch (Refused refused)
            {
                throw new RefusedInput(refused, input);
            }
        }
    }

    // A refusal, with the input it is of.
    private sealed class RefusedInput(Refused refused, string input) : Exception(refused.Message)
    {
        public Refused Refused { get; } = refused;

        public string Input { get; } = input;
    }

    private static SectionCondition EndOf(Inputs i, string end)
    {
        // A straight loft has no ends, and a weight may be left out.
        if (!i.Given(end))
        {
            return new SectionCondition.Free();
        }

        double? weight = i.Given($"{end}-weight") ? i.Number($"{end}-weight") : null;
        return i.Choice(end) switch
        {
            FreeEnd => new SectionCondition.Free(),
            SquareEnd => new SectionCondition.Perpendicular(weight ?? 1, i.Given($"{end}-taper") ? Angle.FromDegrees(i.Number($"{end}-taper")) : default), // a surface's has none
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
            SquareEnd => $"new SectionCondition.Perpendicular({weight ?? "1"}{(e.Given($"{end}-taper") ? $", Angle.FromDegrees({e[$"{end}-taper"]})" : "")})",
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
