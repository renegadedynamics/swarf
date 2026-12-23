using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// How far an Extrude goes and how its sides lean (phase 3's feature depth, 21 November 2026): a distance one way, as it
/// always went; symmetric about the profile; up to a face; or through the target; and a taper. Each is what Kerf 0.9.0
/// does exactly, and what it can't do is refused, saying so, never done some other way.
/// </summary>
public static partial class BuiltIn
{
    /// <summary>The Extent that goes up to a chosen face.</summary>
    public const string UpToFace = "up-to-face";

    /// <summary>How far an extrusion goes (D13), by key: the distance one way; symmetric, the distance in all, half on each
    /// side; up to a face; up to a solid's next or last face; or through, right through the target, as a Hole's Through goes.</summary>
    public static ChoiceOption[] Extents =>
    [
        new("distance", "One way"), new("symmetric", "Symmetric"), new(UpToFace, "Up to a face"), new(UpToNextFace, "Up to the next face"),
        new(UpToLastFace, "Up to the last face"), new(Through, "Through"),
    ];

    /// <summary>The Extent that goes until a solid begins, or, from inside it, until it ends (step 2 of docs/kerf-features.md;
    /// proposed, 22 December 2026).</summary>
    public const string UpToNextFace = "up-to-next";

    /// <summary>The Extent that goes to where a solid ends for good (proposed, 22 December 2026).</summary>
    public const string UpToLastFace = "up-to-last";

    /// <summary>The way an extrusion goes: straight out of its profile, or slanted, along an axis (proposed, 22 December 2026).</summary>
    public static ChoiceOption[] ExtrudeDirections => [new(StraightOut, "Straight"), new(Slanted, "Slanted")];

    private const string StraightOut = "straight";

    /// <summary>How a taper goes round a corner it opens (the last of step 2 of docs/kerf-features.md; proposed, 22 December
    /// 2026): sharp, as every taper went, or rounded. The keys are a Shell's, whose default is the other.</summary>
    public static ChoiceOption[] TaperedCorners => [new(SharpCorners, "Sharp"), new(RoundedCorners, "Rounded")];

    /// <summary>Which way a taper leans the profile's holes (proposed, 22 December 2026).</summary>
    public static ChoiceOption[] HoleLeans => [new(HolesOtherWay, "Lean the other way"), new(HolesWithOutside, "Lean with the outside")];

    /// <summary>Holes that widen as the outside narrows, so that every wall leans one way, as a mould needs.</summary>
    public const string HolesOtherWay = "other-way";

    /// <summary>Holes that narrow as the outside narrows, and widen as it widens.</summary>
    public const string HolesWithOutside = "with-outside";

    /// <summary>The note of a taper whose Corners are Rounded where it opens none.</summary>
    public const string TaperRoundsNothing = "swarf.taper-rounds-nothing";

    /// <summary>The note of a taper whose Holes lean with the outside where the profile has none.</summary>
    public const string TaperNoHoles = "swarf.taper-no-holes";

    /// <summary>The Direction that goes along an axis, at a slant to the profile.</summary>
    public const string Slanted = "slanted";

    /// <summary>The error of an Extrude up to a face that hasn't one face to go up to.</summary>
    public const string UpToOneFace = "swarf.up-to-one-face";

    /// <summary>The error of an Extrude up to a face that lies nowhere in the profile's way, either way.</summary>
    public const string UpToNotReached = "swarf.up-to-not-reached";

    /// <summary>The error of an Extrude up to a face that doesn't lie across the whole of the profile's path.</summary>
    public const string UpToPastTheFace = "swarf.up-to-past-the-face";

    /// <summary>The error of an Extrude through the target that only cuts or intersects can do.</summary>
    public const string ThroughNeedsACut = "swarf.through-needs-a-cut";

    /// <summary>The error of a taper Kerf can't make here: up to a face, which Kerf extrudes only straight.</summary>
    public const string TaperUpToFace = "swarf.taper-up-to-face";

    /// <summary>The error of a taper that closes the profile before the distance is reached, or makes its sides cross.</summary>
    public const string TaperCloses = "swarf.taper-closes";

    private static Operation Extrude() => new()
    {
        Id = "op.extrude", DisplayName = "Extrude", Category = "Features", Icon = "arrow-up-from-line", NameStem = "extrusion",
        Documentation = "Extrudes a sketch along its plane's normal, or faces picked on a solid along theirs: a new solid, or joined to the target, " +
                        "cut from it or intersected with it. Cutting or intersecting goes into the material; a negative distance goes the other " +
                        "way. Symmetric goes half the distance each way, so the solid is the distance long; Up to a face goes as far as a face you " +
                        "pick; Up to the next face or the last goes to where a solid begins or ends; Through cuts right through the target. A taper " +
                        "leans the sides in or out as they go, and a slanted Direction leans the whole extrusion over, along an axis.",
        Parameters =
        [
            new Parameter("profile", "Profile", ValueKind.Sketch)
            {
                AlsoAccepts = [ValueKind.Faces], NothingChosen = "nothing is extruded", Picking = "to extrude",
                Documentation = "What to extrude: a sketch, placed where the solid should start (on a plane or a face), or faces of a solid, picked in the view.",
            },
            SignedLength("distance", "Distance", 10) with
            {
                OnlyWhen = new UsedWhen("extent", ["distance", "symmetric"]), Grips = GripsOf.ExtrudeDistance,
                Documentation = "How far, along the normal; negative goes the other way. Cut and intersect go into the material. Symmetric, the whole length. " +
                                "Slanted, it is measured along the slant, so the solid stands less high than it is long.",
            },
            ChoiceOf("extent", "Extent", Extents, "distance") with
            {
                Documentation = "One way, the distance from the profile; symmetric, half the distance each side of it, so the solid is the distance long; " +
                                "up to a face, as far as the face you pick, whichever way it is; up to the next face, each point of the " +
                                "profile until it meets a solid (or, starting inside one, until it comes out); up to the last face, each to where it leaves that solid for good; or through, right through " +
                                "the target, for a cut.",
            },
            new Parameter("face", "Face", ValueKind.Faces)
            {
                OnlyWhen = new UsedWhen("extent", [UpToFace]), OfSolid = true, Picking = "to extrude up to",
                Documentation = "The face it goes up to: one face of any solid, picked in the view, flat, slanted or curved, in front of the sketch " +
                                "or behind it, the first face in the way or one beyond it. The solid ends on the face where the face is, and the face " +
                                "must lie across the whole of the profile's path: where the profile is wider than it, it says so.",
                WhenMissing = "Choose A selector for its Face, then click the face to extrude up to in the view.",
            },
            Solid("of", "Of") with
            {
                OnlyWhen = new UsedWhen("extent", [UpToNextFace, UpToLastFace]), Optional = true, NotGiven = "not given: the Target", MeshAsSolid = true,
                Documentation = "The solid whose next or last face it goes up to. Left out, it is the Target it is joined to, cut from or intersected with; a " +
                                "new solid has no Target, so it needs one here. The solid must lie across the whole of the profile's path.",
            },
            ChoiceOf("direction", "Direction", ExtrudeDirections, StraightOut) with
            {
                Tucked = true,
                Documentation = "Straight goes square out of the profile. Slanted goes along an axis instead, so the sides lean over together and " +
                                "the far end stays the same shape, moved across.",
            },
            AxisInput("along", "Along", "Z") with
            {
                OnlyWhen = new UsedWhen("direction", [Slanted]),
                Documentation = "The axis a slanted extrusion runs along: X, Y or Z, an axis node, a straight edge, or a face. Only its lean counts: it goes to the " +
                                "side the profile faces, whichever way the axis points, and a negative distance goes the other way. It must cross the " +
                                "profile's plane.",
            },
            TryForInput(new UsedWhen("extent", [UpToNextFace, UpToLastFace]),
                "Swarf may take to leave out what is hidden behind the solid's overhangs", "an extrusion"),
            new Parameter("taper", "Taper", ValueKind.Number)
            {
                // Kerf tapers no extrusion that ends on a solid's next or last face, so there it is hidden, never ignored.
                OnlyWhen = new UsedWhen("extent", [UpToNextFace, UpToLastFace]) { Unless = true },
                Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle), Minimum = -89, Maximum = 89, Tucked = true,
                Documentation = "How far the sides lean as they go: a positive angle leans them in, so the solid narrows away from the profile (a " +
                                "boss that comes out of a mould, a pocket narrower at the bottom); negative leans them out. Holes in the profile " +
                                "lean the other way, unless you choose otherwise for Holes. 0° is straight. A taper goes only as far as the profile keeps its shape: where a side " +
                                "would shrink to nothing or a gap close, Swarf can't yet taper past it, and says how far it can go. Kerf drafts or rules " +
                                "each side exactly out to its edge's offset copy: lines and arcs, and other curves too (an ellipse, a spline, a letter's " +
                                "curve). Where it can't rule one exactly it lofts it instead, which is near but not exact, and says how far it strays: " +
                                "Swarf checks a taper's volume wherever its profile can be offset, and refuses one built wrongly, saying so (round a corner, " +
                                "taper less, or extrude it straight), and says where it couldn't check one. Some of a font's letters' curves can't be " +
                                "offset, so some text can't be tapered: the node says which faces.",
            },
            ChoiceOf("corners", "Corners", TaperedCorners, SharpCorners) with
            {
                OnlyWhen = UsedWhen.NotNought("taper"), Tucked = true,
                Documentation = "How a taper goes round a corner it opens: an outside corner as the sides lean out, an inside one (the crook of an L) as " +
                                "they lean in, and a hole's as the hole widens. Sharp carries the two sides on until they meet. Rounded starts sharp at the profile and " +
                                "rounds the corner more the further it goes; it also builds where a curve meets a corner so tightly that its sides, " +
                                "carried on, would never meet. A corner that closes as the sides lean stays sharp either way.",
            },
            ChoiceOf("holes", "Holes", HoleLeans, HolesOtherWay) with
            {
                OnlyWhen = UsedWhen.NotNought("taper"), Tucked = true,
                Documentation = "Which way the profile's holes lean. The other way: a hole widens as the outside narrows, so that every wall leans one " +
                                "way and the part comes off a mould. With the outside: a hole narrows as the outside narrows, and widens as it widens, so " +
                                "the walls keep their thickness, as a funnel's do.",
            },
            .. Combining("extrusion"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("profile", carriesOn: null).OrCarriesOn("target"),
        Evaluate = EvaluateExtrude,
        Export = ExportExtrude,
    };

    /// <summary>The warning of a Through that cut one side of the sketch, where the target has material on both.</summary>
    public const string ThroughOneSide = "swarf.through-one-side";

    private static Value EvaluateExtrude(Inputs i)
    {
        var extent = i.Choice("extent");
        var next = extent is UpToNextFace or UpToLastFace;
        var taper = next ? 0 : i.Number("taper");
        if (i["profile"] is SketchValue s && NoFaces(s.Sketch, "extrude") is { } empty)
        {
            return empty;
        }

        var faces = ProfileOf(i);
        try
        {
            Vector3D? along = i.Choice("direction") == Slanted ? FeatureDepth.Slant(faces, i.Axis("along")) : null;
            if (next)
            {
                return UpToNext(i, faces, extent == UpToLastFace, along);
            }

            if (extent == UpToFace)
            {
                return UpTo(i, faces, taper, along);
            }

            if (extent == Through)
            {
                return ThroughTarget(i, faces, taper, along);
            }

            var symmetric = extent == "symmetric";
            var distance = symmetric ? i.Number("distance") / 2 : Into(i) ? -i.Number("distance") : i.Number("distance");
            if (NotZero(i, "distance") is { } zero)
            {
                return zero;
            }

            if (along is { } slant)
            {
                return Combined(i, "extrusion", FeatureDepth.Slanted(faces, distance, symmetric, taper, slant));
            }

            // Straight, as an Extrude always was: Kerf's own call, its result and warnings as they were.
            if (taper == 0)
            {
                var options = new Kerf.Modeling.ModelExtrudeOptions { BothDirections = symmetric };
                return Combined(i, "extrusion", i["profile"] is SketchValue sketch
                    ? Kerf.Modeling.Operations.Extrude(sketch.Sketch, distance, options)
                    : Kerf.Modeling.Operations.Extrude(faces, distance, options));
            }

            var (rounded, holesWith) = Manner(i);
            var tapered = FeatureDepth.Tapered(faces, distance, symmetric, taper, out var doubt, rounded: rounded, holesWith: holesWith);
            return Idle(Unchecked(Combined(i, "extrusion", tapered), doubt), faces, taper, rounded, holesWith);
        }
        catch (Refused refused)
        {
            return Refusal(refused);
        }
    }

    // A taper's Corners and Holes, as FeatureDepth takes them. Neither is given where the taper is 0, however it came to be.
    private static (bool Rounded, bool HolesWith) Manner(Inputs i) =>
        (i.Given("corners") && i.Choice("corners") == RoundedCorners, i.Given("holes") && i.Choice("holes") == HolesWithOutside);

    // The same as C#: nothing, where a taper goes as it always did.
    private static string Manner(ExportInputs e) =>
        ((e.Literal("corners") as ChoiceValue)?.Choice == RoundedCorners ? ", rounded: true" : "") + ((e.Literal("holes") as ChoiceValue)?.Choice == HolesWithOutside ? ", holesWith: true" : "");

    // Corners or Holes that changed nothing, said as a note: the graph can't tell before it runs whether a profile has a hole,
    // or a corner that opens, so they are shown for any taper, and nothing is wrong with the solid.
    private static Value Idle(Value result, IReadOnlyList<Face> faces, double taper, bool rounded, bool holesWith)
    {
        if (result is ErrorValue || !rounded && !holesWith || taper == 0)
        {
            return result;
        }

        var (noCorner, noHole) = FeatureDepth.Idle(faces, taper, rounded, holesWith);
        var leans = taper > 0 ? "in" : "out";
        return result with
        {
            Warnings =
            [
                .. result.Warnings,
                .. noCorner ? [new Notice(TaperRoundsNothing, $"Corners is Rounded, and this profile has no corner that opens as its sides lean {leans}, so none is rounded: a corner that closes stays sharp.")
                {
                    Note = true, Try = "To round the solid's upright edges, fillet them, or round the corners in the sketch; or set Corners back to Sharp.",
                }] : Array.Empty<Notice>(),
                .. noHole ? [new Notice(TaperNoHoles, "Holes is Lean with the outside, and this profile has no holes, so it changed nothing.")
                {
                    Note = true, Try = "Set Holes back to Lean the other way; or, if there should be a hole, check that its loop closes and lies inside the outline.",
                }] : Array.Empty<Notice>(),
            ],
        };
    }

    /// <summary>The warning of a taper whose volume Swarf couldn't check, or not closely enough (FeatureDepth's second
    /// guard: where curves meet at corners, or where the profile can't be offset to compare with): the solid is given, and
    /// said to be unchecked, never refused in untrue words nor quietly taken as right.</summary>
    public const string TaperUnchecked = "swarf.taper-unchecked";

    private static Value Unchecked(Value result, string? doubt) => doubt is null || result is ErrorValue ? result : result with
    {
        Warnings = [.. result.Warnings, new Notice(TaperUnchecked, doubt) { Try = "Check the solid in the view; a smaller taper or a shorter extrusion may be checked." }],
    };

    /// <summary>A rule of feature depth's that refused, as the node's error (Refused): its code, words and what to try.</summary>
    private static ErrorValue Refusal(Refused refused) => ErrorValue.Of(refused);

    // The faces to extrude: a sketch's, or faces picked on a solid.
    private static IReadOnlyList<Face> ProfileOf(Inputs i) => i["profile"] switch
    {
        SketchValue s => s.Sketch.Faces(),
        var faces => ((FacesValue)faces).Faces,
    };

    /// <summary>
    /// Through: right through the target, as a Hole's Through goes, for a cut or an intersection only, judged by the
    /// target's own material in line with the profile (<see cref="FeatureDepth.ThroughDistance"/>). Where there is material
    /// on both sides of the sketch, it cuts the side the sketch faces and warns, saying how to cut the other or both.
    /// </summary>
    private static Value ThroughTarget(Inputs i, IReadOnlyList<Face> faces, double taper, Vector3D? along)
    {
        // How the material in line was judged comes back with the cut, worked out once: judging it again would ask Kerf's
        // Boolean again, and say its warning twice.
        var (rounded, holesWith) = Manner(i);
        var made = FeatureDepth.Through(i.All.FirstOrDefault(v => v.Key == "target").Value is PartValue target ? target.Part : null!, faces, taper, Into(i), out var doubt,
            out var judged, along, rounded, holesWith);
        var result = Idle(Unchecked(Combined(i, "extrusion", made), doubt), faces, taper, rounded, holesWith);
        if (result is ErrorValue)
        {
            return result;
        }

        var (ahead, both, behind, doubted) = judged;

        // Judged from a Boolean Kerf left in doubt: there is no safe side to take of which way the material lies, so the cut
        // is made as judged, and said to be unsure.
        if (doubted)
        {
            result = result with
            {
                Warnings = [.. result.Warnings, new Notice(FeatureDepth.ThroughUnsure, FeatureDepth.ThroughUnsureSaid) { Try = "Or choose One way and give the distance, which needs no judging." }],
            };
        }

        if (!both)
        {
            return result;
        }

        var deep = ahead - 1;
        return result with
        {
            Warnings =
            [
                .. result.Warnings,
                new Notice(ThroughOneSide,
                    $"The target has material on both sides of the sketch: Through went the way the sketch faces, {InWords.Figure(deep, NumberValue.Format(Math.Round(deep, 3)), 3)} mm, " +
                    $"and left the other side, {InWords.Figure(behind, NumberValue.Format(Math.Round(behind, 3)), 3)} mm deep, as it was.")
                {
                    Try = $"To go the other way instead, choose One way with a Distance of {InWords.Figure(Math.Ceiling(behind + 1), NumberValue.Format(Math.Ceiling(behind + 1)))} mm (a cut goes into the material); " +
                          $"to go both ways, choose Symmetric with a Distance of {InWords.Figure(2 * Math.Ceiling(Math.Max(deep, behind) + 1), NumberValue.Format(2 * Math.Ceiling(Math.Max(deep, behind) + 1)))} mm.",
                },
            ],
        };
    }

    /// <summary>Up to a face (<see cref="FeatureDepth.UpTo"/>): one face of a solid, the prism between the profile and it.</summary>
    private static Value UpTo(Inputs i, IReadOnlyList<Face> faces, double taper, Vector3D? along)
    {
        var chosen = i.Faces("face");
        if (chosen.NoRule || chosen.Count != 1)
        {
            return new ErrorValue(UpToOneFace, chosen.NoRule || chosen.Count == 0
                ? "No face chosen yet to extrude up to."
                : $"Up to a face goes up to one face, and {chosen.Count} are chosen.")
            {
                Try = "Click the one face to extrude up to in the view, or choose a rule that selects one face.",
            };
        }

        if (chosen.Of is not Part)
        {
            return new ErrorValue("swarf.wrong-argument", "The face to extrude up to is a sketch's, and an extrusion goes up to a solid's face.")
            {
                Try = "Select the face of a solid.",
            };
        }

        var made = FeatureDepth.UpTo(faces, chosen.Faces[0], Into(i), taper, out var doubted, along);
        var result = Combined(i, "extrusion", made);
        // Judged from a prism or a split Kerf left in doubt: made as judged, and said to be unsure.
        return !doubted || result is ErrorValue ? result : result with
        {
            Warnings = [.. result.Warnings, new Notice(FeatureDepth.UpToUnsure, FeatureDepth.UpToUnsureSaid) { Try = "Or choose One way and give the distance, which needs no judging." }],
        };
    }

    /// <summary>Up to a solid's next or last face (<see cref="FeatureDepth.UpToNext"/>): the solid given for Of, or the Target.</summary>
    private static Value UpToNext(Inputs i, IReadOnlyList<Face> faces, bool last, Vector3D? along)
    {
        var solid = i.Given("of") ? i.Part("of") : i.Given("target") ? i.Part("target") : FeatureDepth.NoSolid();
        var made = FeatureDepth.UpToNext(faces, solid, last, Into(i), out var doubt, along, TryForSeconds(i));
        var result = Combined(i, "extrusion", made);
        return doubt is null || result is ErrorValue ? result : result with
        {
            Warnings = [.. result.Warnings, new Notice(FeatureDepth.UpToUnsure, doubt) { Try = "Or choose One way and give the distance, which needs no judging." }],
        };
    }

    /// <summary>The Extrude as C#: Kerf's own call for a straight one, as it always was; up to a face, through and a taper
    /// by Swarf's own rules, written into the class (<see cref="FeatureDepth.ExportedCode"/>), which throw what the node refuses.</summary>
    private static string ExportExtrude(ExportInputs e)
    {
        var extent = (e.Literal("extent") as ChoiceValue)?.Choice ?? "distance";
        // One only the running code can tell (an item of a mixed list, a function's result) is taken for a sketch: anything else fails there.
        var profile = e.Kind("profile") == ValueKind.Any ? $"((Sketch){e["profile"]})" : e["profile"];
        var faces = e.Kind("profile") == ValueKind.Faces ? profile : $"{profile}.Faces()";
        var into = Into(e) ? "true" : "false";
        var slant = (e.Literal("direction") as ChoiceValue)?.Choice == Slanted ? $"FeatureDepth.Slant({faces}, {e["along"]})" : null;
        var along = slant is null ? "" : $", {slant}";
        if (extent is UpToNextFace or UpToLastFace)
        {
            var solid = e.Given("of") ? e["of"] : Into(e) || (e.Literal("result") as ChoiceValue)?.Choice == "join" ? e["target"] : "FeatureDepth.NoSolid()";
            var seconds = TryForSeconds(e) is { } limit ? $", seconds: {limit}" : "";
            return Combined(e, "extrusion", $"FeatureDepth.UpToNext({faces}, {solid}, {(extent == UpToLastFace ? "true" : "false")}, {into}{along}{seconds})");
        }

        var straight = e.Literal("taper") is NumberValue { Number: 0 };
        if (extent == UpToFace)
        {
            return Combined(e, "extrusion", $"FeatureDepth.UpTo({faces}, {e["face"]}.First(), {into}, {e["taper"]}{along})");
        }

        if (extent == Through)
        {
            return Combined(e, "extrusion", $"FeatureDepth.Through({(Into(e) ? e["target"] : "default!")}, {faces}, {e["taper"]}, {into}{along}{Manner(e)})");
        }

        var symmetric = extent == "symmetric";
        // A distance of 0 makes nothing: refused as the node refuses it, where it isn't a figure the export has seen.
        var given = e.Literal("distance") is NumberValue { Number: not 0 } ? e["distance"] : $"Checks.NotZero({e["distance"]})";
        var distance = symmetric ? Halved(given) : Into(e) ? Negated(given) : given;
        return slant is not null
            ? Combined(e, "extrusion", $"FeatureDepth.Slanted({faces}, {distance}, {(symmetric ? "true" : "false")}, {e["taper"]}, {slant})")
            : straight
            ? Combined(e, "extrusion", $"Warned.Kept(Extrude({profile}, {distance}{(symmetric ? ", new ModelExtrudeOptions { BothDirections = true }" : "")})).Value")
            : Combined(e, "extrusion", $"FeatureDepth.Tapered({faces}, {distance}, {(symmetric ? "true" : "false")}, {e["taper"]}{Manner(e)})");
    }
}
