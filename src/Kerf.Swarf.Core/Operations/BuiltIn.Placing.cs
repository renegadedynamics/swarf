using Kerf.Modeling;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Place against (the roadmap's phase 3: "put this on that face"; align): one part placed against another by a face of
/// each, as a maker means "the lid on the box", "the bracket against the wall", "the peg in the hole". Its rules are
/// <see cref="Placing"/>'s, which the C# export writes too. Both faces are selections, held by their rules and what they
/// selected when made, so the part follows the other as it changes, and a face that goes is the selector's own loud
/// failure, never a part left where it was.
/// </summary>
public static partial class BuiltIn
{
    /// <summary>The operation's id.</summary>
    public const string PlaceAgainst = "op.place-against";

    /// <summary>How the two faces go together: the pairs a maker places by.</summary>
    public static ChoiceOption[] PlacePairs =>
    [
        new("on", "On it"), new("flush", "Flush with it"), new("axes", "Axes in line"),
    ];

    /// <summary>The refusal of a placement of a part against itself.</summary>
    public const string PlaceSamePart = Placing.SamePartCode;

    /// <summary>The refusal of a placement against a part made from the part placed (two parts each placed on the other).</summary>
    public const string PlaceCycle = "swarf.place-cycle";

    /// <summary>Which way the axis of the face placed, and of the face it goes against, points, for Axes in line.</summary>
    public const string PlaceFacePoints = "face-points", PlaceAgainstPoints = "against-points";

    // One of those: the axes are put in line pointing the same way, so each face's way is what says which way round the part goes in.
    private static Parameter PlaceWay(string name, string display, string whose) => new(name, display, ValueKind.Choice)
    {
        Choices = WayChoices, Optional = true, NotGiven = "not given: refused, saying which to choose", OnlyWhen = new UsedWhen("how", ["axes"]), Tucked = true,
        Documentation = $"Which of the two ways along it {whose} axis points, as the nearest of X, Y and Z, plus or minus: the two axes are put in line " +
                        $"pointing the same way. Picking the face sets it, and it is kept as the model changes, so the part never turns over by itself. Within " +
                        $"{NumberValue.Format(KeptWays.Least)}° of square to it, it can't be told any more, and the placement says so. To turn the part over, use Flip.",
    };

    private static Operation PlaceAgainstOperation() => new()
    {
        Id = PlaceAgainst, DisplayName = "Place against", Category = "Placing", Icon = "move-3d", NameStem = "placed",
        Documentation = "Places a solid against another by a face of each: On it puts the faces together, facing each other, centre on centre " +
                        "(a lid on its box); Flush with it puts them in one plane, facing the same way, moving the part only along the normal (two " +
                        "parts' tops level); Axes in line puts two round faces' axes on one line, centre on centre (a peg in a hole). The part is " +
                        "turned as little as possible; where it must turn right over (a lid put on by its top), it is turned over about its own X " +
                        "(or Y, where X is along the face). Turn, Slide, Gap and Along adjust it from there, and it follows both faces as the model " +
                        "changes, though it keeps its own way round if the other part turns about that face's normal: Turn sets it. Placed in a " +
                        "List or a Group, it takes the part's place there, and the part as drawn moves to just before the List.",
        Parameters =
        [
            new Parameter("face", "Face", ValueKind.Faces)
            {
                Verb = "place", NothingChosen = "nothing is placed", Picking = "on the part to place",
                Documentation = "One face of the solid to place, and so the solid: flat for On it and Flush with it, round for Axes in line. " +
                                "Pick it first, then the face it goes against.",
            },
            new Parameter("against", "Against", ValueKind.Faces)
            {
                OfSolid = true, Apart = "face", Picking = "it goes against, on the other part",
                WhenMissing = "Pick a face of the part to move, then Shift+click the face it goes against on the other part, and choose Put on that " +
                              "face (or Make flush, or Align axes); or choose the face in the inspector.",
                Documentation = "One face of another solid, which the face goes against. It can't be the placed part's own face, nor of a part " +
                                "made from it.",
            },
            ChoiceOf("how", "How", PlacePairs, "on") with
            {
                Documentation = "On it: the faces meet, facing each other. Flush with it: the faces in one plane, facing the same way. Axes in " +
                                "line: two round faces' axes made one.",
            },
            new Parameter("turn", "Turn", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle), Grips = i => GripsOf.Placement(i, "turn"),
                Documentation = "A turn about the face's normal (the axis, for Axes in line), anticlockwise seen from the face it goes against, " +
                                "from where the rule turns it. Its handle snaps where edges line up.",
            },
            SignedLength("slide-x", "Slide X", 0) with
            {
                OnlyWhen = new UsedWhen("how", ["on", "flush"]), Grips = i => GripsOf.Placement(i, "slide-x"),
                Documentation = "How far the part slides along the other face's own X (its frame's: the model's X on a face nearer flat than " +
                                "upright): from centre on centre for On it, from where it stood for Flush with it. Its handle snaps to centred and edges in line.",
            },
            SignedLength("slide-y", "Slide Y", 0) with
            {
                OnlyWhen = new UsedWhen("how", ["on", "flush"]), Grips = i => GripsOf.Placement(i, "slide-y"),
                Documentation = "How far the part slides along the other face's own Y, as Slide X along its X.",
            },
            SignedLength("along", "Along", 0) with
            {
                OnlyWhen = new UsedWhen("how", ["axes"]), Grips = i => GripsOf.Placement(i, "along"),
                Documentation = "How far the part slides along the axis from centre on centre, the way the other face's axis points. Its " +
                                "handle snaps where the faces' ends line up.",
            },
            SignedLength("gap", "Gap", 0) with
            {
                OnlyWhen = new UsedWhen("how", ["on", "flush"]), Grips = i => GripsOf.Placement(i, "gap"), Tucked = true,
                Documentation = "How far apart the faces are, along the other face's normal; negative pushes the part in.",
            },
            new Parameter("flip", "Flip", ValueKind.Boolean)
            {
                Default = new BooleanValue(false), Tucked = true,
                Documentation = "Turns the part over: On it then faces the same way (into the other part), Flush with it faces the other way, " +
                                "and Axes in line points the part's axis the other way along the line.",
            },
            PlaceWay(PlaceFacePoints, "Face points", "the Face's"),
            PlaceWay(PlaceAgainstPoints, "Against points", "the other face's"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("face", carriesOn: "face"),
        Evaluate = PlaceAgainstEvaluate,
        // A rigid step (C29): the part placed is its Face's solid turned and moved, so what is on it (the face chosen for the
        // bed) is carried by the same transform.
        Rigid = ("face", PlaceAgainstTransform),
        Export = e =>
        {
            var how = (e.Literal("how") as ChoiceValue)?.Choice;
            string Or(string name, bool used) => used ? e[name] : "0.0";
            var faces = how != "axes";
            var axes = how is null or "axes";
            return $"Placing.Placed({e.Of("face")}, {e["face"]}, {e.Of("against")}, {e["against"]}, {(how is null ? e["how"] : Results.String(how))}, {e["turn"]}, " +
                   $"{Or("slide-x", faces)}, {Or("slide-y", faces)}, {Or("along", axes)}, {Or("gap", faces)}, {e["flip"]}{(axes ? $", {Way(e, PlaceFacePoints)}, {Way(e, PlaceAgainstPoints)}" : "")})";
        },
    };

    private static string? PlaceWay(Inputs i, string name) => i.All.FirstOrDefault(p => p.Key == name).Value is ChoiceValue { Choice: var way } ? way : null;

    private static RigidTransform? PlaceAgainstTransform(Inputs i)
    {
        if (i["face"] is not FacesValue face || i["against"] is not FacesValue against)
        {
            return null;
        }

        double Number(string name) => i.All.FirstOrDefault(p => p.Key == name).Value is NumberValue n ? n.Number : 0;
        try
        {
            var landing = Placing.Land(face.Faces, against.Faces, i.Choice("how"), i.Number("turn"), Number("slide-x"), Number("slide-y"), Number("along"),
                Number("gap"), ((BooleanValue)i["flip"]).Boolean, PlaceWay(i, PlaceFacePoints), PlaceWay(i, PlaceAgainstPoints));
            return new RigidTransform(landing.M, landing.T);
        }
        catch (Refused)
        {
            return null;
        }
    }

    private static Value PlaceAgainstEvaluate(Inputs i)
    {
        var (face, against) = (i.Faces("face"), i.Faces("against"));
        if (face.Of is not Part shape || against.Of is not Part target)
        {
            return new ErrorValue("swarf.wrong-argument", $"Place against places a solid against a solid, and {(face.Of is not Part ? "the Face" : "the face it goes against")} is a sketch's.")
            {
                Input = face.Of is not Part ? "face" : "against",
                Try = "Pick a face of a solid: extrude the sketch first.",
            };
        }

        if (Placing.SamePart(shape, target, against.Faces))
        {
            return new ErrorValue(PlaceSamePart, Placing.SamePartSaid) { Input = "against", Try = Placing.SamePartTry };
        }

        double Number(string name) => i.All.FirstOrDefault(p => p.Key == name).Value is NumberValue n ? n.Number : 0;
        Placing.Landing landing;
        try
        {
            landing = Placing.Land(face.Faces, against.Faces, i.Choice("how"), i.Number("turn"), Number("slide-x"), Number("slide-y"), Number("along"),
                Number("gap"), ((BooleanValue)i["flip"]).Boolean, PlaceWay(i, PlaceFacePoints), PlaceWay(i, PlaceAgainstPoints));
        }
        catch (Refused refused)
        {
            return ErrorValue.Of(refused) with
            {
                Input = refused.Code == "swarf.place-one-face" ? "face"
                    : refused.Code == KeptWays.BadAxis ? Placing.Told(face.Faces, PlaceWay(i, PlaceFacePoints)) ? PlaceAgainstPoints : PlaceFacePoints
                    : null,
            };
        }

        var placed = (Part)(landing.Location * shape);
        var warnings = new List<Notice>();
        string? overlap;
        try
        {
            overlap = Placing.Overlap(placed, target);
        }
        catch (KerfFaulted fault)
        {
            // A check after the part was placed met a bug in Kerf: the placed part is kept, the check said unknown, as
            // seriously as an error (the owner's ruling of 1 December 2026).
            overlap = null;
            warnings.Add(Notice.Unchecked(fault, "placement", "whether the placed part goes into the part it is placed against"));
        }

        if (overlap is not null)
        {
            warnings.Add(new Notice(Placing.Overlaps, overlap)
            {
                Try = i.Choice("how") == "axes"
                    ? "If the part should fit in the other, check their sizes; Along slides it along the axis."
                    : "If it should sit on the face, check Flip and the Gap (a negative gap pushes it in); or pick the face on the outside.",
            });
        }

        if (i.Choice("how") == "on" && Placing.OffTheFace(landing) is { } off)
        {
            warnings.Add(new Notice(Placing.OffFace, off) { Try = "Slide it back: its handle snaps to centred and to edges in line." });
        }

        return new PartValue(placed) { Warnings = warnings };
    }
}
