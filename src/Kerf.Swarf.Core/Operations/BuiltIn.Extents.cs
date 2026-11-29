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
    /// side; up to a face; or through, right through the target, as a Hole's Through goes.</summary>
    public static ChoiceOption[] Extents => [new("distance", "One way"), new("symmetric", "Symmetric"), new(UpToFace, "Up to a face"), new(Through, "Through")];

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
                        "pick; Through cuts right through the target. A taper leans the sides in or out as they go.",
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
                Documentation = "How far, along the normal; negative goes the other way. Cut and intersect go into the material. Symmetric, the whole length.",
            },
            ChoiceOf("extent", "Extent", Extents, "distance") with
            {
                Documentation = "One way, the distance from the profile; symmetric, half the distance each side of it, so the solid is the distance long; " +
                                "up to a face, as far as the face you pick, whichever way it is; or through, right through the target, for a cut.",
            },
            new Parameter("face", "Face", ValueKind.Faces)
            {
                OnlyWhen = new UsedWhen("extent", [UpToFace]), OfSolid = true, Picking = "to extrude up to",
                Documentation = "The face it goes up to: one face of any solid, picked in the view, flat, slanted or curved, in front of the sketch " +
                                "or behind it, the first face in the way or one beyond it. The solid ends on the face where the face is, and the face " +
                                "must lie across the whole of the profile's path: where the profile is wider than it, it says so.",
                WhenMissing = "Choose A selector for its Face, then click the face to extrude up to in the view.",
            },
            new Parameter("taper", "Taper", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle), Minimum = -89, Maximum = 89, Tucked = true,
                Documentation = "How far the sides lean as they go: a positive angle leans them in, so the solid narrows away from the profile (a " +
                                "boss that comes out of a mould, a pocket narrower at the bottom); negative leans them out. Holes in the profile " +
                                "lean the other way. 0° is straight. A taper goes only as far as the profile keeps its shape: where a side " +
                                "would shrink to nothing or a gap close, Swarf can't yet taper past it, and says how far it can go. Kerf drafts or rules " +
                                "each side exactly out to its edge's offset copy: lines and arcs, and other curves too (an ellipse, a spline, a letter's " +
                                "curve). Where it can't rule one exactly it lofts it instead, which is near but not exact, and says how far it strays: " +
                                "Swarf checks a taper's volume wherever its profile can be offset, and refuses one built wrongly, saying so (round a corner, " +
                                "taper less, or extrude it straight), and says where it couldn't check one. Some of a font's letters' curves can't be " +
                                "offset, so some text can't be tapered: the node says which faces.",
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
        var taper = i.Number("taper");
        if (i["profile"] is SketchValue s && NoFaces(s.Sketch, "extrude") is { } empty)
        {
            return empty;
        }

        var faces = ProfileOf(i);
        try
        {
            if (extent == UpToFace)
            {
                return UpTo(i, faces, taper);
            }

            if (extent == Through)
            {
                return ThroughTarget(i, faces, taper);
            }

            var symmetric = extent == "symmetric";
            var distance = symmetric ? i.Number("distance") / 2 : Into(i) ? -i.Number("distance") : i.Number("distance");
            if (NotZero(i, "distance") is { } zero)
            {
                return zero;
            }

            // Straight, as an Extrude always was: Kerf's own call, its result and warnings as they were.
            if (taper == 0)
            {
                var options = new Kerf.Modeling.Operations.ExtrudeOptions { Both = symmetric };
                return Combined(i, "extrusion", i["profile"] is SketchValue sketch
                    ? Kerf.Modeling.Operations.Extrude(sketch.Sketch, distance, options)
                    : Kerf.Modeling.Operations.Extrude(faces, distance, options));
            }

            var tapered = FeatureDepth.Tapered(faces, distance, symmetric, taper, out var doubt);
            return Unchecked(Combined(i, "extrusion", tapered), doubt);
        }
        catch (Refused refused)
        {
            return Refusal(refused);
        }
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
    private static ErrorValue Refusal(Refused refused) => new(refused.Code, refused.Said) { Try = refused.Try, Detail = refused.Detail };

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
    private static Value ThroughTarget(Inputs i, IReadOnlyList<Face> faces, double taper)
    {
        // How the material in line was judged comes back with the cut, worked out once: judging it again would ask Kerf's
        // Boolean again, and say its warning twice.
        var made = FeatureDepth.Through(i.All.FirstOrDefault(v => v.Key == "target").Value is PartValue target ? target.Part : null!, faces, taper, Into(i), out var doubt,
            out var judged);
        var result = Unchecked(Combined(i, "extrusion", made), doubt);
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
                    $"The target has material on both sides of the sketch: Through went the way the sketch faces, {NumberValue.Format(Math.Round(deep, 3))} mm, " +
                    $"and left the other side, {NumberValue.Format(Math.Round(behind, 3))} mm deep, as it was.")
                {
                    Try = $"To go the other way instead, choose One way with a Distance of {NumberValue.Format(Math.Ceiling(behind + 1))} mm (a cut goes into the material); " +
                          $"to go both ways, choose Symmetric with a Distance of {NumberValue.Format(2 * Math.Ceiling(Math.Max(deep, behind) + 1))} mm.",
                },
            ],
        };
    }

    /// <summary>Up to a face (<see cref="FeatureDepth.UpTo"/>): one face of a solid, the prism between the profile and it.</summary>
    private static Value UpTo(Inputs i, IReadOnlyList<Face> faces, double taper)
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

        var made = FeatureDepth.UpTo(faces, chosen.Faces[0], Into(i), taper, out var doubted);
        var result = Combined(i, "extrusion", made);
        // Judged from a prism or a split Kerf left in doubt: made as judged, and said to be unsure.
        return !doubted || result is ErrorValue ? result : result with
        {
            Warnings = [.. result.Warnings, new Notice(FeatureDepth.UpToUnsure, FeatureDepth.UpToUnsureSaid) { Try = "Or choose One way and give the distance, which needs no judging." }],
        };
    }

    /// <summary>The Extrude as C#: Kerf's own call for a straight one, as it always was; up to a face, through and a taper
    /// by Swarf's own rules, written into the class (<see cref="FeatureDepth.ExportedCode"/>), which throw what the node refuses.</summary>
    private static string ExportExtrude(ExportInputs e)
    {
        var extent = (e.Literal("extent") as ChoiceValue)?.Choice ?? "distance";
        var straight = e.Literal("taper") is NumberValue { Number: 0 };
        var faces = e.Kind("profile") == ValueKind.Faces ? e["profile"] : $"{e["profile"]}.Faces()";
        var into = Into(e) ? "true" : "false";
        if (extent == UpToFace)
        {
            return Combined(e, "extrusion", $"FeatureDepth.UpTo({faces}, {e["face"]}.First(), {into}, {e["taper"]})");
        }

        if (extent == Through)
        {
            return Combined(e, "extrusion", $"FeatureDepth.Through({(Into(e) ? e["target"] : "default!")}, {faces}, {e["taper"]}, {into})");
        }

        var symmetric = extent == "symmetric";
        // A distance of 0 makes nothing: refused as the node refuses it, where it isn't a figure the export has seen.
        var given = e.Literal("distance") is NumberValue { Number: not 0 } ? e["distance"] : $"Checks.NotZero({e["distance"]})";
        var distance = symmetric ? Halved(given) : Into(e) ? Negated(given) : given;
        return straight
            ? Combined(e, "extrusion", $"Warned.Kept(Extrude({e["profile"]}, {distance}{(symmetric ? ", new ExtrudeOptions { Both = true }" : "")})).Value")
            : Combined(e, "extrusion", $"FeatureDepth.Tapered({faces}, {distance}, {(symmetric ? "true" : "false")}, {e["taper"]})");
    }
}
