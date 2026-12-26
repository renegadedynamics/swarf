using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Holes for screws (release 0.1.0, B11; D12, D13 and D18 of docs/format-4.md): plain, counterbored or countersunk holes
/// <b>at</b> points, cut into a <b>target</b>, sized by a row of the document's screw table (<c>M3</c>) or by numbers
/// typed in. Each hole goes into the face its point is on, square to it.
/// <para>
/// Its inputs are what Kerf's next hole operations take (<c>Operations.CutHole</c>, <c>CutCounterBoreHole</c> and
/// <c>CutCounterSinkHole</c>, on Kerf's main branch and not yet released): the part, where each hole starts with its Z
/// out of the part, the hole's radius and its depth or none for right through, and the head's radius with a depth or an
/// angle. So when Swarf takes that Kerf, only <see cref="EvaluateHoles"/> and <see cref="ExportHoles"/> change, and no
/// file does. Until then Kerf 0.9.0's tool cuts both ways from where it starts, and where that takes material away
/// behind the start face, the node says so (<see cref="CutsBehind"/>).
/// </para>
/// </summary>
public static partial class BuiltIn
{
    private static ChoiceOption[] HoleKinds =>
    [
        new("plain", "Plain"), new("counterbored", "Counterbored"), new("countersunk", "Countersunk"), new(Threaded, "Threaded"), new(Insert, "Heat-set insert"),
        new(Nut, "Nut trap"),
    ];

    /// <summary>The Kind of a threaded hole: a thread cut in it, of the document's thread table's size.</summary>
    public const string Threaded = "threaded";

    /// <summary>The Kind of a pocket for a heat-set insert, of the document's insert table's size.</summary>
    public const string Insert = "insert";

    /// <summary>The Kind of a nut trap: a hexagonal pocket that holds a hex nut, of the document's nut table's size, with
    /// the bolt's clearance hole through it (<see cref="NutTraps"/>).</summary>
    public const string Nut = "nut";

    private static ChoiceOption[] NutKinds => [new("regular", "Regular (ISO 4032)"), new("thin", "Thin (ISO 4035)")];

    private static ChoiceOption[] NutEntries =>
        [new(NutTraps.FromFace, "From the face"), new(NutTraps.FromFar, "From the far side"), new(NutTraps.FromSide, "From the side")];

    private static ChoiceOption[] NutPockets => [new("nut", "The nut's thickness"), new(ToDepth, "To a depth")];

    private static ChoiceOption[] Bridgings =>
        [new(NutTraps.NoBridging, "None"), new(NutTraps.Sacrificial, "Sacrificial layer"), new(NutTraps.Stepped, "Stepped layers")];

    private static Parameter AngleOf(string name, string display) =>
        new(name, display, ValueKind.Number) { Dimension = Dimension.Angle, Default = new NumberValue(0, Dimension.Angle) };

    // The kinds that take a screw's holes: their size is a row of the screw table.
    private static string[] ScrewKinds => ["plain", "counterbored", "countersunk"];

    private static ChoiceOption[] Hands => [new("right", "Right"), new("left", "Left")];

    private static ChoiceOption[] ThreadExtents => [new("whole", "Whole hole"), new(ToDepth, "To a depth")];

    /// <summary>The thread size a new threaded Hole is given: a row of Swarf's thread table.</summary>
    public const string FirstThread = "M3";

    /// <summary>
    /// The allowance a thread is given (proposed, 22 November 2026): 0.2 mm on the diameter, the internal thread that
    /// much larger and the external that much smaller than the standard's basic size. An FDM printer's holes come out
    /// about 0.1 to 0.2 mm small on the diameter (the nozzle's line squeezes inwards round a curve, and the slicer's facets
    /// cut the corners), and makers who print threads to fit metal screws report 0.2 to 0.4 mm; a metal screw (ISO 965's
    /// 6g) is already 0.02 to 0.12 mm under the basic pitch diameter. So 0.2 mm turns an M3 to M12 screw by hand in most
    /// printers' holes, and 0 gives the standard's own size, for resin or a machined part.
    /// </summary>
    public const double FirstAllowance = 0.2;

    private const string CustomSize = TableKind.Custom;

    // The options that aren't rows of the document's screw table: the rows are the rest (Parameter.Table).
    private static ChoiceOption[] HoleSizes => [new(CustomSize, "Custom")];

    private static ChoiceOption[] HoleFits => [new("clearance", "Clearance"), new("tap", "Tapping")];

    private const string Through = "through";

    // A hole's typed length is a Depth, from the surface into the material, so its Extent is "To a depth", as the
    // Extrude's "Up to a face" says where it stops; Through is the Extrude's own. The choice is the Extrude's in name and
    // shape (an `extent` choice, and what it uses only for some keys), so Up to a face could join it as a further key.
    private const string ToDepth = "to-depth";

    private static ChoiceOption[] HoleExtents => [new(Through, "Through"), new(ToDepth, "To a depth")];

    /// <summary>The screw size a new Hole is given: a row of Swarf's screw table, copied into the document when it is.</summary>
    public const string FirstScrew = "M3";

    /// <summary>The warning of a hole whose tool took material away behind the face it starts on (Kerf's hole shape, which
    /// Swarf cuts with, reaches both ways from where it starts; Kerf 0.10.0's <c>CutHole</c> cuts one way, which Swarf doesn't
    /// use yet).</summary>
    public const string HoleCutsBehind = "swarf.hole-cuts-behind";

    /// <summary>The error of a size that isn't a row of the document's table, or a table the document hasn't got.</summary>
    public const string NoRow = "swarf.no-row";

    /// <summary>The warning of a hole whose row's figures look like a slip (<see cref="TableKind.Doubts"/>): drilled as
    /// they are, and said, since the figures may be meant.</summary>
    public const string RowFigures = "swarf.row-figures";

    private static Operation Hole() => new()
    {
        Id = "op.hole", DisplayName = "Hole", Category = "Features", Icon = "circle-dot", NameStem = "holes",
        Documentation = "Holes for screws, cut into a solid at points: plain, counterbored for a socket head cap screw, countersunk for a " +
                        "countersunk screw, threaded with a real thread a screw turns into, a pocket for a heat-set insert, or a nut trap that holds a hex " +
                        "nut captive with the bolt's hole through it; a clearance hole for the " +
                        "screw to pass, or a tapping hole for a thread. The size is a screw (M3, " +
                        "#4-40), whose figures come from the document's screw table, or Custom to type them. Each hole goes into the face its " +
                        "point is on, square to it. A thread is cut once for each kind of hole and takes a few seconds the first time; suppress the threads " +
                        "to work fastest on the rest of a part.",
        Parameters =
        [
            new Parameter("at", "At", ValueKind.Sketch)
            {
                AlsoAccepts = [ValueKind.Vector, ValueKind.List], Verb = "drill at",
                Documentation = "Where the holes go: a sketch's points (draw them with the Point tool in a sketch whose Plane is the face to " +
                                "drill), a point, or a list of points. Each must be on a face of the target.",
            },
            Solid("target", "Target") with
            {
                FilledFromSketch = true, Verb = "drill", MeshAsSolid = true,
                Documentation = "The solid to drill (a mesh is taken as its solid). A new Hole fills it in from the face its points' sketch is drawn on (the sketch's Plane).",
            },
            ChoiceOf("kind", "Kind", HoleKinds, "plain") with
            {
                Documentation = "A plain hole; counterbored, so a socket head cap screw's head sits below the surface; countersunk, so a " +
                                "countersunk screw's head sits flush; threaded, a real thread a screw turns into; a pocket for a heat-set insert; or a nut trap, a hexagonal " +
                                "pocket that holds a hex nut, with the bolt's clearance hole through it (the nut carries the thread, so a nut trap has none).",
            },
            ChoiceOf("size", "Size", HoleSizes, FirstScrew) with
            {
                Table = TableKind.Screws,
                OnlyWhen = new UsedWhen("kind", ScrewKinds),
                Documentation = "The screw: its holes are read from the document's screw table, which a size is copied into from Swarf's when " +
                                "chosen, so the file keeps the figures it was made with. Custom gives them by hand.",
            },
            ChoiceOf("fit", "Fit", HoleFits, "clearance") with
            {
                OnlyWhen = new UsedWhen("size", [CustomSize]) { Unless = true },
                Documentation = "A clearance hole, for the screw to pass through; or a tapping hole, the drill for a thread to be cut in it.",
            },
            Length("diameter", "Diameter", 3.4) with
            {
                OnlyWhen = new UsedWhen("size", [CustomSize]),
                Documentation = "The hole's diameter: the screw's, and a little more so it passes through.",
            },
            Length("head", "Head diameter", 6.5) with
            {
                OnlyWhen = new UsedWhen("size", [CustomSize]),
                Documentation = "For a counterbored or countersunk hole: the counterbore's or countersink's diameter, more than the hole's.",
            },
            Length("bore", "Counterbore depth", 3.4) with
            {
                OnlyWhen = new UsedWhen("size", [CustomSize]),
                Documentation = "For a counterbored hole: how deep the counterbore goes, the screw head's height and a little more.",
            },
            new Parameter("angle", "Countersink angle", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(Holes.CountersinkAngle, Dimension.Angle), Minimum = 0, MinimumExclusive = true,
                Maximum = 179,
                OnlyWhen = new UsedWhen("size", [CustomSize]),
                Documentation = "For a countersunk hole: the countersink's included angle, 90° for metric screws (82° for most imperial ones).",
            },
            ChoiceOf("thread", "Thread", HoleSizes, FirstThread) with
            {
                Table = TableKind.Threads,
                OnlyWhen = new UsedWhen("kind", [Threaded]),
                Documentation = "The thread (M5, M5x0.5, 1/4-20): its major diameter and pitch are read from the document's thread table, which a size " +
                                "is copied into from Swarf's when chosen. Custom gives them by hand.",
            },
            Length("major", "Major diameter", 3) with
            {
                OnlyWhen = new UsedWhen("thread", [CustomSize]),
                Documentation = "The thread's major diameter, its nominal size: 3 mm for an M3.",
            },
            Length("pitch", "Pitch", 0.5) with
            {
                OnlyWhen = new UsedWhen("thread", [CustomSize]),
                Documentation = "How far the thread rises in a turn: 0.5 mm for an M3.",
            },
            Length("allowance", "Allowance", FirstAllowance) with
            {
                MinimumExclusive = false,
                OnlyWhen = new UsedWhen("kind", [Threaded, Nut]),
                Documentation = "How much larger than the standard the thread is cut, on its diameter, so a metal screw turns in a printed hole; or a nut " +
                                "trap's pocket across its flats and in depth, so the nut goes in: 0.2 mm suits most FDM printers, 0.3 or 0.4 a printer that " +
                                "prints holes tight, 0 the standard's own size.",
            },
            ChoiceOf("thread-extent", "Thread extent", ThreadExtents, "whole") with
            {
                OnlyWhen = new UsedWhen("kind", [Threaded]),
                Documentation = "How far the thread goes: the whole hole, or to a depth, the hole below it plain at the thread's minor diameter.",
            },
            Length("thread-depth", "Thread depth", 6) with
            {
                OnlyWhen = new UsedWhen("thread-extent", [ToDepth]),
                Documentation = "How deep the thread goes from the surface: at least three turns, and no deeper than the hole.",
            },
            ChoiceOf("hand", "Hand", Hands, "right") with
            {
                Tucked = true,
                OnlyWhen = new UsedWhen("kind", [Threaded]),
                Documentation = "Which way the thread turns: right-hand, as nearly every screw is, or left-hand.",
            },
            new Parameter("lead-in", "Lead-in chamfer", ValueKind.Boolean)
            {
                Default = new BooleanValue(true), Tucked = true,
                OnlyWhen = new UsedWhen("kind", [Threaded]),
                Documentation = "A 90° chamfer at the mouth, a little wider than the thread, so a screw finds the thread and starts straight.",
            },
            ChoiceOf("insert", "Insert", [], FirstThread) with
            {
                Table = TableKind.Inserts,
                OnlyWhen = new UsedWhen("kind", [Insert]),
                Documentation = "The heat-set insert (M3): its pocket's diameter, depth and least wall are read from the document's insert table, " +
                                "which a size is copied into from Swarf's when chosen.",
            },
            ChoiceOf("nut", "Nut", [], FirstScrew) with
            {
                Table = TableKind.Nuts,
                OnlyWhen = new UsedWhen("kind", [Nut]),
                Documentation = "The hex nut (M3): its width across flats, its thickness and its bolt's clearance hole are read from the document's nut " +
                                "table, which a size is copied into from Swarf's when chosen.",
            },
            ChoiceOf("nut-kind", "Nut kind", NutKinds, "regular") with
            {
                OnlyWhen = new UsedWhen("kind", [Nut]),
                Documentation = "A regular hex nut (ISO 4032), or a thin one (ISO 4035), which takes a shallower pocket.",
            },
            ChoiceOf("entry", "Nut goes in", NutEntries, NutTraps.FromFace) with
            {
                OnlyWhen = new UsedWhen("kind", [Nut]),
                Documentation = "Where the nut goes in: by the face the hole starts on; by the far side, where the hole first comes out of the part; or " +
                                "from a side, by a slot it slides along.",
            },
            ChoiceOf("pocket", "Pocket depth", NutPockets, "nut") with
            {
                Tucked = true,
                OnlyWhen = new UsedWhen("kind", [Nut]),
                Documentation = "How deep the nut's pocket is: the nut's thickness and the allowance, so the nut sits just below the surface; or a depth.",
            },
            Length("pocket-depth", "Depth of pocket", 3) with
            {
                OnlyWhen = new UsedWhen("pocket", [ToDepth]),
                Documentation = "How deep the nut's pocket is, along the hole.",
            },
            AngleOf("turn", "Turn") with
            {
                Tucked = true,
                OnlyWhen = new UsedWhen("entry", [NutTraps.FromFace, NutTraps.FromFar]),
                Documentation = "How far the pocket is turned about the hole: at 0, two of its flats lie along the model's X (its Y, for a hole along X); " +
                                "a positive turn is anticlockwise looking into the hole.",
            },
            AngleOf("slot-direction", "Slot direction") with
            {
                OnlyWhen = new UsedWhen("entry", [NutTraps.FromSide]),
                Documentation = "Which way the slot runs from the hole to the part's side, as an angle about the hole: at 0, along the model's X (its Y, " +
                                "for a hole along X), anticlockwise looking into the hole. The nut's flats lie along it, so it slides in.",
            },
            Length("slot-length", "Slot length", 10) with
            {
                OnlyWhen = new UsedWhen("entry", [NutTraps.FromSide]),
                Documentation = "How far the slot runs from the hole's centre: far enough to come out of the part's side.",
            },
            Length("nut-depth", "Depth to nut", 2) with
            {
                OnlyWhen = new UsedWhen("entry", [NutTraps.FromSide]),
                Documentation = "How far below the face the hole starts on the nut's pocket begins: at least 1 mm, so the part holds the nut.",
            },
            ChoiceOf("bridging", "Bridging", Bridgings, NutTraps.NoBridging) with
            {
                OnlyWhen = new UsedWhen("kind", [Nut]),
                Documentation = "For printing the pocket with its hole upright: none; a sacrificial layer closing the pocket's end, a short bridge, to drill " +
                                "or push through after printing; or stepped layers, a slot then a square as wide as the hole, so every line is a short " +
                                "bridge and nothing is left to drill.",
            },
            Length("layer", "Layer height", 0.2) with
            {
                OnlyWhen = new UsedWhen("bridging", [NutTraps.NoBridging]) { Unless = true },
                Documentation = "The printer's layer height: each bridging layer is one layer thick.",
            },
            ChoiceOf("extent", "Extent", HoleExtents, Through) with
            {
                Documentation = "How far the hole goes: right through the solid, or to a depth.",
            },
            Length("depth", "Depth", 10) with
            {
                OnlyWhen = new UsedWhen("extent", [ToDepth]), Grips = GripsOf.HoleDepth,
                Documentation = "How deep the hole goes from the surface, its counterbore or countersink included.",
            },
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("at", carriesOn: "target"),
        Evaluate = EvaluateHoles,
        Export = ExportHoles,
    };

    /// <summary>A hole's sizes, as Kerf takes them: radii, the counterbore's depth, and the countersink's angle.</summary>
    private sealed record HoleSizing(double Radius, double HeadRadius, double BoreDepth, double Angle);

    // From the numbers typed in, or the row the evaluator put on the size (the document's own, D18).
    private static HoleSizing SizingOf(Inputs i)
    {
        if (i.Choice("size") == CustomSize)
        {
            return new(i.Number("diameter") / 2, i.Number("head") / 2, i.Number("bore"), i.Number("angle"));
        }

        var row = ((ChoiceValue)i["size"]).Row ?? throw new InvalidOperationException("A screw size reached the Hole without its row.");
        return SizingOf(row, i.Choice("kind"), i.Choice("fit"));
    }

    private static HoleSizing SizingOf(TableRow row, string kind, string fit) =>
        new(row.Number(fit == "tap" ? "tap" : "clearance") / 2,
            row.Number(kind == "countersunk" ? "countersink" : "counterbore") / 2,
            row.Number("counterbore-depth"), row.Number("countersink-angle"));

    private static Value EvaluateHoles(Inputs i)
    {
        var target = i.Part("target");
        var kind = i.Choice("kind");
        var (points, none) = Holes.PointsOf(i["at"]);
        if (none is not null)
        {
            return none;
        }

        var (locations, problem) = Holes.Locations(target, points, i["at"]);
        if (problem is not null)
        {
            return problem;
        }

        if (kind == Threaded)
        {
            return EvaluateThreaded(i, target, locations!, points);
        }

        if (kind == Nut)
        {
            return EvaluateNut(i, target, locations!, points);
        }

        var size = kind == Insert ? InsertSizing(i) : SizingOf(i);
        var through = i.Choice("extent") == Through;
        var depth = through ? Holes.ThroughDepth(target) : i.Number("depth");
        if (Refused(i, kind, size, through, depth) is { } refused)
        {
            return refused;
        }

        var (noShoulder, seated) = kind is "plain" or Insert ? (null, []) : Shoulders(target, locations!, kind, size);
        if (noShoulder is not null)
        {
            return noShoulder;
        }

        // The tool's own warnings are the node's, as the cut's are (C10): Kerf gives them on its result alone.
        var made = Warned.Kept(kind switch
        {
            // Each object's own Make from Kerf 0.11.0 (its decision 3037), as a Part, so the arms are one result.
            "counterbored" => CounterBoreHole.Make(size.Radius, size.HeadRadius, size.BoreDepth, depth).Map(h => (Part)h),
            "countersunk" => CounterSinkHole.Make(size.Radius, size.HeadRadius, depth, Angle.FromDegrees(size.Angle)).Map(h => (Part)h),
            _ => global::Kerf.Modeling.Hole.Make(size.Radius, depth).Map(h => (Part)h),
        });
        if (!made.TryGetValue(out var hole))
        {
            return ErrorValue.From(made);
        }

        var tools = locations!.Select(l => (Shape)(l * hole).Shape).ToList();
        // The target is the target, as the inspector calls it, not "the solid", which could be any solid in the model.
        // By how many solids one hole is, not by the hole: one is made, and cut at each place, so what is cut isn't to be judged by its size.
        var result = Checked("op.cut", target, hole.Solids().Count, Results.From(target.Subtract(tools)), "hole", "target",
                             "Check that the points are on the target's faces, and, for a hole to a depth, its Depth.");
        if (result is not PartValue)
        {
            return result;
        }

        if (seated.Count > 0)
        {
            result = result with { Warnings = [.. result.Warnings, .. seated] };
        }

        if (CutsBehind(target, hole, locations!, points) is { } behind)
        {
            result = result with { Warnings = [.. result.Warnings, behind] };
        }

        if (kind == Insert && InsertWarnings(i, target, locations!, through, depth) is { Count: > 0 } pocket)
        {
            result = result with { Warnings = [.. result.Warnings, .. pocket] };
        }

        return WithRowDoubts(result, i, kind == Insert ? "insert" : "size");
    }

    // A row whose figures give away a slip (D18), said on the node that reads it.
    private static Value WithRowDoubts(Value result, Inputs i, string parameter) =>
        result is PartValue && i[parameter] is ChoiceValue { Row: { } row } choice && (choice.RowDoubts.Count > 0 ? choice.RowDoubts : TableKindOf(parameter).Doubts(row)) is { Count: > 0 } doubts
            ? result with
            {
                Warnings = [.. result.Warnings, new Notice(RowFigures, string.Join(" ", doubts))
                {
                    Try = $"Check {row.Key}'s figures in the document's {TableKindOf(parameter).Name} (select a hole of that size), and mend any typed wrongly.",
                }],
            }
            : result;

    private static TableKind TableKindOf(string parameter) => parameter switch
    {
        "thread" => TableKind.Threads,
        "insert" => TableKind.Inserts,
        "nut" => TableKind.Nuts,
        _ => TableKind.Screws,
    };

    // A pocket for an insert: its row's diameter, as a plain hole's.
    private static HoleSizing InsertSizing(Inputs i)
    {
        var row = ((ChoiceValue)i["insert"]).Row ?? throw new InvalidOperationException("An insert size reached the Hole without its row.");
        return new(row.Number("diameter") / 2, 0, 0, Holes.CountersinkAngle);
    }

    /// <summary>The warning of a pocket shallower than its insert needs.</summary>
    public const string InsertShallow = "swarf.insert-shallow";

    /// <summary>The warning of a pocket whose wall is thinner than its insert needs.</summary>
    public const string InsertWall = "swarf.insert-wall";

    /// <summary>
    /// What a pocket for a heat-set insert warns of: a blind pocket shallower than the row's depth, where the insert can't
    /// sit flush; and a wall thinner than the row's least, probed at 16 angles at three depths down the pocket (points at
    /// the pocket's radius and the least wall, each in the target), as the threads' walls are. What it can't see: a gap
    /// narrower than the 22.5° between two probes.
    /// </summary>
    private static List<Notice> InsertWarnings(Inputs i, Part target, IReadOnlyList<Placement> locations, bool through, double depth)
    {
        var row = ((ChoiceValue)i["insert"]).Row!;
        var said = new List<Notice>();
        string F(double x) => InWords.Figure(x, NumberValue.Format(Math.Round(x, 2)), 2);
        var needed = row.Number("depth");
        if (!through && depth < needed - 1e-9)
        {
            said.Add(new Notice(InsertShallow,
                $"The pocket is {F(depth)} mm deep, less than the {F(needed)} mm {row.Key}'s insert needs: it would stand proud of the surface, with no room for " +
                "the plastic it displaces.")
            {
                Try = $"Make the Depth at least {LeastInWords(needed)} mm, or choose Through for Extent.",
            });
        }

        var radius = row.Number("diameter") / 2;
        var wall = row.Number("wall");
        var reach = through ? Math.Min(needed, depth) : Math.Min(needed, depth);
        var thin = new List<int>();
        for (var n = 0; n < locations.Count; n++)
        {
            var frame = locations[n].Frame;
            var found = false;
            for (var d = 0; d < 3 && !found; d++)
            {
                var z = reach * (d + 0.5) / 3;
                for (var k = 0; k < 16 && !found; k++)
                {
                    var a = 2 * Math.PI * k / 16;
                    found = !Checks.Decided(q => target.IsInside(q), frame.Origin + frame.XDirection * ((radius + wall) * Math.Cos(a)) + frame.YDirection * ((radius + wall) * Math.Sin(a)) - frame.ZDirection * z);
                }
            }

            if (found)
            {
                thin.Add(n + 1);
            }
        }

        if (thin.Count > 0)
        {
            said.Add(new Notice(InsertWall,
                $"{Capital(Numbered("pocket", thin))} {(thin.Count == 1 ? "has" : "have")} less than {F(wall)} mm of the target round {(thin.Count == 1 ? "it" : "them")}, " +
                $"the least wall {row.Key}'s insert needs: the wall may split as the insert is pressed in, or the insert pull out.")
            {
                Try = $"Move the pocket so the part reaches {LeastInWords(radius + wall)} mm from its centre all round, or make the part thicker there; or choose a " +
                      "smaller Insert.",
            });
        }

        return said;
    }

    /// <summary>
    /// A threaded hole (proposed, 22 November 2026): the thread's size from the document's thread table or typed in, cut
    /// by <see cref="Threads.Tapped"/>, which the exported code runs too. Its refusals are the node's errors, in its words;
    /// its warnings, the node's, with what Kerf 0.9.0's tool cut behind the start face (the screw reaches a pitch and a
    /// half above it, so its ragged end is out of the part).
    /// </summary>
    private static Value EvaluateThreaded(Inputs i, Part target, IReadOnlyList<Placement> locations, IReadOnlyList<Point3D> points)
    {
        var (size, major, pitch) = ThreadOf(i);
        var through = i.Choice("extent") == Through;
        var depth = through ? 0 : i.Number("depth");
        double? threadDepth = i.Choice("thread-extent") == ToDepth ? i.Number("thread-depth") : null;
        var left = i.Choice("hand") == "left";
        var leadIn = ((BooleanValue)i["lead-in"]).Boolean;
        var said = new List<Threads.Finding>();
        var where = new List<(Placement Frame, double Phase, double Bottom, double From, double To, double Major, double Minor)>();
        Part cut;
        try
        {
            cut = Threads.Tapped(target, locations, size, major, pitch, i.Number("allowance"), through, depth, threadDepth, left, leadIn, said, where);
        }
        catch (Refused refused)
        {
            return ErrorValue.Of(refused);
        }

        // A threaded hole is one cut of its tools, the lead-in among them, but its mouth's and far end's plain bores are a
        // second, and a hole made from its sleeve is the sleeve sewn in: where Kerf's record isn't of a step given the
        // target itself, it is of the last step alone, and what the hole made can't be read from it.
        var made = new PartValue(cut)
        {
            Unrecorded = cut.History is not { } record || record.ExistingInputs.Any(b => b.IsSame(target.Shape)) ? null
                : "it is made in more than one step (its thread's cut, then its mouth's or far end's plain bores, or a sleeve cut once and sewn in), and Kerf's record is of the last alone",
            Threads = [.. where.Select((w, n) => new ThreadMark("", ThreadName(size), left, n + 1, PlaceOf(w, pitch, inside: true)))],
        };
        // A threaded hole always cuts (its check measured it), so of the cut's checks only the pieces it may leave are asked,
        // by counting them: measuring the volume of a part with threads again would cost seconds on every edit.
        Value result = made;
        if (cut.Solids().Count > target.Solids().Count)
        {
            result = made with
            {
                Warnings = [new Notice(CutApart, $"Cutting the hole from the target leaves {cut.Solids().Count} separate solids, where the target was " +
                                                 $"{(target.Solids().Count == 1 ? "one" : $"{target.Solids().Count}")}.")
                {
                    Try = "If the hole should go into one piece, check its size and place: one that reaches right across the target divides it.",
                }],
            };
        }

        var warnings = said.Select(f => new Notice(f.Code, f.Said) { Try = f.Try }).ToList();
        // What the screw cut behind the start face: its ragged end a pitch and a half above it, measured as a plain hole's.
        var reach = new Part(new Cylinder((major + i.Number("allowance")) / 2 + pitch / 2, 2.5 * pitch, align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Shape);
        if (CutsBehind(target, reach, locations, points, ThreadReachesAbove) is { } behind)
        {
            warnings.Add(behind);
        }

        return WithRowDoubts(result with { Warnings = [.. result.Warnings, .. warnings] }, i, "thread");
    }

    /// <summary>
    /// A nut trap (proposed, 23 November 2026): its nut's figures from the document's nut table, cut by
    /// <see cref="NutTraps"/>, which the exported code runs too. Its refusals are the node's errors, in its words; its
    /// warnings, the node's, with what the pocket's tool cut behind the start face. It holds no thread: the nut carries it.
    /// </summary>
    private static Value EvaluateNut(Inputs i, Part target, IReadOnlyList<Placement> locations, IReadOnlyList<Point3D> points)
    {
        var row = ((ChoiceValue)i["nut"]).Row ?? throw new InvalidOperationException("A nut size reached the Hole without its row.");
        var thin = i.Choice("nut-kind") == "thin";
        var through = i.Choice("extent") == Through;
        var entry = i.Choice("entry");
        var side = entry == NutTraps.FromSide;
        var bridging = i.Choice("bridging");
        var said = new List<NutTraps.Finding>();
        var where = new List<(Placement Frame, double Angle, double Top, double Bottom, double LayersFrom, double LayersTo)>();
        var layer = bridging == NutTraps.NoBridging ? 0 : i.Number("layer");
        var name = NutName(row.Key, thin);
        Part cut;
        try
        {
            cut = NutTraps.Trapped(target, locations, name, row.Number("flats"), row.Number(thin ? "thin" : "thickness"), row.Number("clearance"),
                i.Number("allowance"), entry, through, through ? 0 : i.Number("depth"), i.Choice("pocket") == ToDepth ? i.Number("pocket-depth") : null,
                side ? 0 : i.Number("turn"), side ? i.Number("slot-direction") : 0, side ? i.Number("slot-length") : 0, side ? i.Number("nut-depth") : 0,
                bridging, layer, said, where);
        }
        catch (Refused refused)
        {
            return ErrorValue.Of(refused);
        }

        // Where each pocket is, for the print checks' advice about it (found again on the part they check).
        static (double, double, double) Of(Kerf.Geometry.Vector3D v) => (v.X, v.Y, v.Z);
        var across = row.Number("flats") + i.Number("allowance");
        Value result = new PartValue(cut)
        {
            NutTraps = [.. where.Select(w =>
            {
                var frame = w.Frame.Frame;
                var (x, y) = (frame.XDirection.ToVector(), frame.YDirection.ToVector());
                return new NutPlace((frame.Origin.X, frame.Origin.Y, frame.Origin.Z), Of(frame.ZDirection.ToVector()), Of(x * Math.Cos(w.Angle) + y * Math.Sin(w.Angle)),
                                    across, row.Number("clearance") / 2, w.Top, w.Bottom, entry, bridging, w.LayersFrom, w.LayersTo, layer, name)
                {
                    Flats = row.Number("flats"), Thickness = row.Number(thin ? "thin" : "thickness"),
                };
            })],
        };
        var warnings = said.Select(f => new Notice(f.Code, f.Said) { Try = f.Try, Grave = f.Grave, Detail = f.Detail }).ToList();
        if (cut.Solids().Count > target.Solids().Count)
        {
            warnings.Insert(0, new Notice(CutApart, $"Cutting the nut trap from the target leaves {cut.Solids().Count} separate solids, where the target was " +
                                                    $"{(target.Solids().Count == 1 ? "one" : $"{target.Solids().Count}")}.")
            {
                Try = "If the trap should go into one piece, check its size and place: a pocket or slot that reaches right across the target divides it.",
            });
        }

        // What the tools cut behind the start face: the pocket (from the face) or the bolt's hole reach a little past it.
        var corner = across / Math.Sqrt(3);
        var above = locations.Max(l => NutTraps.Above(target, l, corner));
        var reach = new Part(new Cylinder(entry == NutTraps.FromFace ? corner : row.Number("clearance") / 2, above,
                                          align: new Alignment(Align.Center, Align.Center, Align.Minimum)).Shape);
        if (CutsBehind(target, reach, locations, points, NutReachesAbove) is { } behind)
        {
            warnings.Add(behind);
        }

        return WithRowDoubts(result with { Warnings = [.. result.Warnings, .. warnings] }, i, "nut");
    }

    // Why a nut trap cut behind its start face: its tools, not Kerf's hole.
    private const string NutReachesAbove = "a nut trap's tools reach a little past the face they start on, so the cut never leaves two faces one on the other, " +
                                           "and cut what stands there.";

    /// <summary>A nut in words, as messages name it: "M3 nut", "M3 thin nut".</summary>
    public static string NutName(string key, bool thin) => thin ? $"{key} thin nut" : $"{key} nut";

    // A thread's size: its row's figures, or the figures typed in (Custom); with the words a message names it by.
    private static (string Size, double Major, double Pitch) ThreadOf(Inputs i)
    {
        if (i.Choice("thread") == CustomSize)
        {
            return ("this size", i.Number("major"), i.Number("pitch"));
        }

        var row = ((ChoiceValue)i["thread"]).Row ?? throw new InvalidOperationException("A thread size reached the Hole without its row.");
        return (row.Key, row.Number("major"), row.Number("pitch"));
    }

    /// <summary>
    /// Whether Kerf's hole shape took material away behind the face a hole starts on, which it does because its tool
    /// goes as far above its start as below it (Kerf's <c>Hole.HoleDepth</c>: "twice the depth given"): a through hole
    /// drilled into the inside of one arm of a U goes through the other arm too, and a hole to a depth also cuts that
    /// depth into whatever stands above its face. Kerf 0.10.0's <c>CutHole</c> and its kin cut one way; until Swarf takes
    /// them, a result that may be wrong is said (wrong must be loud).
    /// <para>
    /// What is measured: the target within the tool's part above each start plane (the tool cut off at the plane), less
    /// only what lies under the start face's own surface inside the hole's mouth. On a flat face that is nothing. On a
    /// curved face the surface may rise above its own tangent plane inside the mouth (the inside of a bore), and that
    /// sliver is the hole's to cut, as Kerf's next holes cut it: it is found as the start face's patch inside the mouth,
    /// swept down into the part, and left out. Anything else counts, a shoulder or a flange rising from the very rim of
    /// the mouth among it (the review of F12: an earlier rule left out every piece touching the plane, and missed those).
    /// Material behind two overlapping holes is counted once. Where the sliver can't be worked out, the whole is
    /// counted: a warning too many is better than one missed.
    /// </para>
    /// </summary>
    private static Notice? CutsBehind(Part target, Part hole, IReadOnlyList<Placement> locations, IReadOnlyList<Point3D> points, string? why = null)
    {
        // Made after the hole is cut: a bug in Kerf met here keeps the hole and says what isn't known, as seriously as an
        // error (Notice.Unchecked; the owner's ruling of 1 December 2026).
        try
        {
            return Behind(target, hole, locations, points, why);
        }
        catch (KerfFaulted fault)
        {
            return Notice.Unchecked(fault, "hole", "what it cuts behind the face it starts on");
        }
    }

    private static Notice? Behind(Part target, Part hole, IReadOnlyList<Placement> locations, IReadOnlyList<Point3D> points, string? why)
    {
        var box = Boxes.Of(hole).Box;
        if (box.Maximum.Z <= 1e-9)
        {
            return null; // a tool that is all below its start: nothing behind
        }

        // The tool above its start plane, in the tool's own frame: a box from the plane up, wider than the tool.
        var reach = Math.Max(box.Maximum.X - box.Minimum.X, box.Maximum.Y - box.Minimum.Y) + 1;
        var upper = new Box(2 * reach, 2 * reach, box.Maximum.Z + 1, align: new Alignment(Align.Center, Align.Center, Align.Minimum));
        // Each Boolean here only answers a question (Checks.Ask): where Kerf leaves its answer in doubt, the hole is taken
        // to cut behind, unmeasured, and said so (a warning too many is better than one missed).
        var rising = Checks.Ask(hole.Intersect(upper), hole.Shape, upper.Shape);
        Part? risen = null;
        if (!rising.Doubtful)
        {
            if (!rising.Result.TryGetValue(out var above) || above.Volume < 1e-12)
            {
                return null;
            }

            risen = above;
        }

        // The mouth: the tool's widest radius, a little more, and long enough to reach through anything the face does
        // inside it; and how far down a patch of the start face is swept to reach its tangent plane.
        var radius = Math.Max(box.Maximum.X - box.Minimum.X, box.Maximum.Y - box.Minimum.Y) / 2;
        var tb = Boxes.Enclosure(target).Holding; // how far is far enough: any box holding it
        var length = Math.Sqrt(Math.Pow(tb.Maximum.X - tb.Minimum.X, 2) + Math.Pow(tb.Maximum.Y - tb.Minimum.Y, 2) + Math.Pow(tb.Maximum.Z - tb.Minimum.Z, 2)) + box.Maximum.Z - box.Minimum.Z + 1;
        var faces = target.Faces();
        var holes = new List<int>();
        var regions = new List<Part>();
        var unmeasured = new List<int>();
        // Whether a region was counted whole, its sliver not taken off, so the figure said is the most it can be.
        var atMost = false;
        for (var n = 0; n < locations.Count; n++)
        {
            if (risen is null)
            {
                unmeasured.Add(n + 1);
                continue;
            }

            var placed = locations[n] * risen;
            var found = Checks.Ask(target.Intersect(placed), target.Shape, placed.Shape);
            if (found.Doubtful)
            {
                unmeasured.Add(n + 1);
                continue;
            }

            if (!found.Result.TryGetValue(out var behind) || behind.Volume <= 1e-9)
            {
                continue;
            }

            var starts = faces.Where(f => Checks.Decided(q => f.IsInside(q, Holes.OnFace), points[n])).ToList();
            var whole = false;
            var region = starts.All(f => f.GeometryKind == GeometryKind.Plane) ? behind : WithoutSliver(behind, starts, locations[n], radius, length, out whole);
            if (region.Volume > 1e-9)
            {
                holes.Add(n + 1);
                regions.Add(region);
                atMost |= whole;
            }
        }

        if (holes.Count == 0 && unmeasured.Count == 0)
        {
            return null;
        }

        static string Which(List<int> holes) => holes.Count == 1 ? $"Hole {holes[0]}" : $"Holes {string.Join(", ", holes.Take(holes.Count - 1))} and {holes[^1]}";
        why ??= "this Swarf cuts a hole both ways from where it starts. A later Swarf will cut one way, only into the solid.";
        const string unmeasuredSaid = "Swarf couldn't measure it, as Kerf's Boolean that finds it failed or gave a warning that leaves it in doubt (Kerf's warning is shown with this node's).";
        string said;
        if (holes.Count == 0)
        {
            said = $"{Which(unmeasured)} may also cut away material behind the face {(unmeasured.Count == 1 ? "it starts" : "they start")} on: {why} {unmeasuredSaid}";
        }
        else
        {
            // Two holes side by side may reach behind into the same material: it was taken away once, and is counted once;
            // where their union is in doubt, the sum is said as the most it can be.
            // A region whose start face's sliver couldn't be taken off is counted whole, which is more than was cut behind: the
            // figure is then the most it can be too.
            var all = regions.Count == 1 ? regions[0] : Checks.Ask(regions[0].Add(regions.Skip(1).Select(r => r.Shape)), regions[0].Shape, regions[1].Shape).Sure;
            // "Up to" is a most, so rounded up at Format's four places, never said under it.
            static string Most(double v) => InWords.Figure(v, NumberValue.Format(Checks.Rounded(v, 4, up: true)), 4, up: true);
            // As Swarf shows every volume (Volumes): what a hole cuts from a shelled part has offset faces.
            var figures = Volumes.ForDecision(all is null ? regions : [all]);
            var cut = new Volumes.Figure(figures.Sum(f => f.Value), figures.All(f => f.Confirmed)) { Warnings = [.. figures.SelectMany(f => f.Warnings)] };
            var removed = all is null ? $"up to {Most(cut.Value)}"
                : atMost ? $"up to {Most(cut.Value)}"
                : InWords.Figure(cut.Value, NumberValue.Format(cut.Value), 4);
            removed = cut.Said($"{removed} mm³");
            said = $"{Which(holes)} also cut{(holes.Count == 1 ? "s" : "")} away {removed} behind the face {(holes.Count == 1 ? "it starts" : "they start")} on: {why}" +
                   (unmeasured.Count == 0 ? "" : $" {Which(unmeasured)} may cut away material there too: {unmeasuredSaid}");
        }

        return new Notice(HoleCutsBehind, said)
        {
            Try = "Look at what is behind the hole's start in the view. If that cut is wrong, drill from the other side, or make the hole " +
                  "with a Cylinder and a Cut.",
        };
    }

    // What was cut behind a hole's start, less what lies under the start face's own surface inside its mouth: the face's
    // patch within the mouth, swept down along the hole's axis into the part, is the hole's own to cut. Everything, where
    // that can't be worked out, or where Kerf's answer is in doubt, which is more than was cut: then whole is true, so the
    // figure is said as the most it can be.
    private static Part WithoutSliver(Part behind, IReadOnlyList<Face> starts, Placement start, double radius, double length, out bool whole)
    {
        whole = true;
        try
        {
            var mouth = (start * new Cylinder(radius * 1.01 + 1e-3, 2 * length)).Shape;
            var down = start.Frame.ZDirection * -length;
            var under = starts.SelectMany(f => Warned.Value(global::Kerf.Booleans.BooleanOperations.Intersect([(Shape)f], [mouth])).Shape.Faces()).Select(p => (Shape)((Solid)global::Kerf.Construction.Sweeps.Extrude(p, down).Value.Shape)).ToList();
            // Where Kerf's answer is in doubt, the whole is counted, as where it can't be worked out. With no patch of the
            // start face inside the mouth, there is no sliver to take off, and what is behind is exact.
            if (under.Count == 0)
            {
                whole = false;
                return behind;
            }

            var less = Checks.Ask(behind.Subtract(under), behind.Shape, under[0]).Sure;
            whole = less is null;
            return less ?? behind;
        }
        catch (Exception e) when (KerfFaults.Catches(e, asWas: false))
        {
            // A bug in Kerf is no answer to take the safe side of (KerfFaults): it ends the work. A fault in Swarf's own code, or one whose fault can't be told, isn't caught (KerfFaults.Catches): it goes on to the safety net.
            KerfFaults.Sort(e, "the cut behind the hole's start face, to work out what it takes off");

            return behind;
        }
    }

    // Why a threaded hole cut behind its start face: its tool, not Kerf's hole.
    private const string ThreadReachesAbove = "a thread's tool reaches two and a half pitches above where it starts, so its turns end out of the part, and cuts what stands there.";

    /// <summary>The warning of a counterbore or a countersink that leaves less than <see cref="LeastShoulder"/> of the
    /// target under the screw's head.</summary>
    public const string HoleShoulder = "swarf.hole-shoulder";

    /// <summary>
    /// The least thickness of the target, in millimetres, that a counterbore or a countersink should leave under the
    /// screw's head (proposed, 21 November 2026, C22): a millimetre is four or five layers of a print, and about the least
    /// a plastic shoulder takes a screw's tightening on; thinner, a head may pull through. That is a judgement, so thinner
    /// is a warning; none at all is an error, as the hole is then another hole than the one asked for.
    /// </summary>
    public const double LeastShoulder = 1;

    /// <summary>
    /// Whether each counterbore or countersink leaves the target a shoulder under the screw's head, and whether the part
    /// ends sideways before the head does (the soak, 21 November 2026: an M5 counterbore, 5.4 mm deep, in a plate made
    /// 4 mm thick cut right through and left four plain holes as wide as the head, said nowhere). Points are probed, not
    /// Booleaned, at 16 angles round each hole, all **against the seat** (a counterbore's floor, or where a countersink's
    /// cone narrows to the hole: a place on the hole's axis at its depth from the start point), never against the plane
    /// the hole starts on, as a start face that curves or slopes away (a cylinder's side, a dome, a chamfer, an edge's
    /// round) isn't a side (the re-review: a sound hole on a round part was said to overhang an edge it hasn't).
    /// <list type="bullet">
    /// <item><b>Past the side</b> (<see cref="HolePastSide"/>): at an angle where there is material just under the seat
    /// on the axis but none at the head's own radius there, the part ends sideways before the head does, by 1 mm as by
    /// 5. That is its own warning, and never told to make the part thicker.</item>
    /// <item><b>The shoulder</b>, at every other angle: half way between the hole and the head, just under the seat, half
    /// <see cref="LeastShoulder"/> under it and the least under it, wherever the start face is. No material just under
    /// the seat at any of those angles is no shoulder, the node's error (<c>swarf.hole-size</c>), for a table's size as
    /// for a custom one, through or blind (a dome's shell thinner than the seat is deep); any of them empty is a thin one,
    /// a warning (<see cref="HoleShoulder"/>).</item>
    /// </list>
    /// Where both could be said at one angle (no material at the head's radius, and none half way), the angle is past the
    /// side if there is material under the seat on the axis, as the part then ends sideways; else it is the shoulder's,
    /// as the part ends below. What it can't see: a gap narrower than the 22.5° between two probes, or thinner than the
    /// half millimetre between two depths; anything under the seat nearer the hole or the head than half way; and a part
    /// ending sideways between two of the probes at the head's radius (C22).
    /// </summary>
    private static (ErrorValue? None, List<Notice> Said) Shoulders(Part target, IReadOnlyList<Placement> locations, string kind, HoleSizing size)
    {
        var bored = kind == "counterbored";
        var seat = bored ? size.BoreDepth : (size.HeadRadius - size.Radius) / Math.Tan(size.Angle / 2 * Math.PI / 180);
        var radius = (size.Radius + size.HeadRadius) / 2;
        const int round = 16;
        const double hair = 1e-3;
        double[] depths = [seat + hair, seat + LeastShoulder / 2, seat + LeastShoulder];
        var none = new List<int>();
        var thin = new List<int>();
        var past = new List<int>();
        var everywhere = true;
        for (var n = 0; n < locations.Count; n++)
        {
            var frame = locations[n].Frame;
            bool Material(double angle, double r, double depth) =>
                Checks.Decided(q => target.IsInside(q), frame.Origin + frame.XDirection * (r * Math.Cos(angle)) + frame.YDirection * (r * Math.Sin(angle)) - frame.ZDirection * depth);
            // Under the seat on the axis: the part is there at the seat's depth, so where it isn't at the head's radius,
            // it ends sideways. A hair inside the head's radius, so a head flush with a side is on the part.
            var onAxis = Material(0, 0, seat + hair);
            var judged = 0;
            var under = 0;
            var enough = 0;
            var side = false;
            for (var k = 0; k < round; k++)
            {
                var angle = 2 * Math.PI * k / round;
                if (onAxis && !Material(angle, size.HeadRadius - hair, seat + hair))
                {
                    side = true;
                    continue; // the part ends sideways here: said as that, not as a shoulder
                }

                judged++;
                if (Material(angle, radius, depths[0]))
                {
                    under++;
                    enough += depths.Skip(1).All(d => Material(angle, radius, d)) ? 1 : 0;
                }
            }

            if (side)
            {
                past.Add(n + 1);
            }

            if (judged > 0 && under == 0)
            {
                none.Add(n + 1);
            }
            else if (enough < judged)
            {
                thin.Add(n + 1);
                everywhere &= enough == 0 && judged == round;
            }
        }

        // Every figure to the hundredth; a least one a maker is told to give rounded up (LeastInWords), so it is accepted
        // when typed.
        string F(double x) => InWords.Figure(x, NumberValue.Format(Math.Round(x, 2)), 2);
        var what = bored ? $"counterbore is {F(seat)} mm deep" : $"countersink is {F(seat)} mm deep to where it narrows to the hole";
        var thicker = $"make the target at least {LeastInWords(seat + LeastShoulder)} mm thick there";
        var lower = bored ? "; or choose Custom for Size and a shallower Counterbore depth, for a screw with a lower head" : "";
        if (none.Count > 0)
        {
            return (new ErrorValue("swarf.hole-size",
                $"The {what}, and reaches the far side of the target at {Numbered("hole", none)}, so it leaves no shoulder for the screw's head to sit " +
                $"on: {(none.Count == 1 ? "the hole would be" : "each would be")} " +
                $"{(bored ? "a plain hole as wide as the head, not the one asked for" : "wider on the far side than the hole asked for")}.")
            {
                Try = $"To keep the {(bored ? "counterbore" : "countersink")}, {thicker}{lower}; or choose a smaller Size; or choose Plain for Kind.",
            }, []);
        }

        var said = new List<Notice>();
        if (past.Count > 0)
        {
            var one = past.Count == 1;
            var seatName = bored ? "counterbore" : "countersink";
            said.Add(new Notice(HolePastSide,
                $"The {seatName}{(one ? "" : "s")} of {Numbered("hole", past)} reach{(one ? "es" : "")} past the side of the target: at the {seatName}'s " +
                $"depth, {F(seat)} mm, the part ends before the screw's head, {F(2 * size.HeadRadius)} mm across, does, so the head would overhang it.")
            {
                Try = $"Move the hole away from where the part ends beside it, until the head's rim, {LeastInWords(size.HeadRadius)} mm from the hole's centre, " +
                      $"is over the part at the {seatName}'s depth; or choose a smaller Size; or choose Plain for Kind.",
            });
        }

        if (thin.Count > 0)
        {
            said.Add(new Notice(HoleShoulder,
                $"{Capital(Numbered("hole", thin))} leave{(thin.Count == 1 ? "s" : "")} less than {F(LeastShoulder)} mm of the target under " +
                $"{(everywhere ? "" : "part of ")}the screw's head, as the {what}: a shoulder that thin may break when the screw is tightened.")
            {
                Try = $"If the screw must hold, {thicker}{lower}; or choose a smaller Size; or choose Plain for Kind.",
            });
        }

        return (null, said);
    }

    /// <summary>The warning of a counterbore or a countersink whose head reaches past the side of the target.</summary>
    public const string HolePastSide = "swarf.hole-past-side";

    // "hole 2", "holes 1, 2 and 4", "holes 1 to 4": numbered from 1, as the maker counts them (and as Point n is), with
    // three or more in a row given as a range, so a long list stays readable.
    private static string Numbered(string noun, IReadOnlyList<int> numbers) =>
        numbers.Count == 1 ? $"{noun} {numbers[0]}" : $"{noun}s {Ranges(numbers)}";

    /// <summary>Numbers in words, three or more in a row as a range: "2, 3 and 6"; "1 to 4"; "1, 3 to 7 and 9".</summary>
    internal static string Ranges(IReadOnlyList<int> numbers)
    {
        var parts = new List<string>();
        for (var i = 0; i < numbers.Count;)
        {
            var j = i;
            while (j + 1 < numbers.Count && numbers[j + 1] == numbers[j] + 1)
            {
                j++;
            }

            if (j - i >= 2)
            {
                parts.Add($"{numbers[i]} to {numbers[j]}");
            }
            else
            {
                parts.AddRange(numbers.Skip(i).Take(j - i + 1).Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }

            i = j + 1;
        }

        return parts.Count == 1 ? parts[0] : $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>
    /// A least figure put in words, the one way every hole message does it: rounded up to the hundredth, which is
    /// always accepted when typed and is what a maker would type (#4-40's counterbore and a millimetre, 4.2512, is 4.26;
    /// rounded down, 4.25 warned when typed), the other figures of the message given to the same places. Rounded to six
    /// places first, so arithmetic's last bit doesn't push a whole hundredth up (the cone of a 6.5 mm countersink at 90°
    /// works out as 3.2500000000000004, and is 3.25).
    /// </summary>
    private static string LeastInWords(double x) =>
        InWords.Figure(x, NumberValue.Format(Math.Ceiling(Math.Round(x * 100, 6)) / 100), 2, up: true);

    /// <summary>
    /// Sizes that would make a hole other than the one asked for, refused rather than cut (wrong must be loud): a head no
    /// wider than the hole, a counterbore as deep as the hole, or a countersink whose cone would poke out below a blind
    /// hole's floor (Kerf's countersink is a whole cone, to its tip). Each says the figures by the names the inspector shows
    /// them by (with Custom, the Hole's own: Diameter, Head diameter, Counterbore depth; with a screw size, its row's:
    /// Clearance hole, Counterbore, Countersink, shown under Size), and what to change.
    /// </summary>
    private static ErrorValue? Refused(Inputs i, string kind, HoleSizing size, bool through, double depth)
    {
        // Every figure of a message to the hundredth, as its least one is.
        static string F(double x) => InWords.Figure(x, NumberValue.Format(Math.Round(x, 2)), 2) + " mm";
        // A least figure put in words rounded up, as every hole message does it (LeastInWords).
        static string AtLeast(double x) => LeastInWords(x) + " mm";
        if (kind == Insert)
        {
            return null; // a pocket is a plain hole of its row's diameter
        }

        var chosen = i.Choice("size");
        var row = chosen == CustomSize ? null : chosen;
        var head = kind == "counterbored" ? "counterbore" : "countersink";
        if (kind is "counterbored" or "countersunk" && size.HeadRadius <= size.Radius)
        {
            if (row is null)
            {
                return new ErrorValue("swarf.hole-size", $"The Head diameter must be more than the Diameter: it is {F(2 * size.HeadRadius)}, and the Diameter " +
                                                         $"{F(2 * size.Radius)}.")
                {
                    Try = $"Make the Head diameter (the {head}'s diameter, at the surface) more than the Diameter, or choose Plain for Kind, for a hole " +
                          $"with no {head}.",
                };
            }

            var (wide, hole) = (head == "counterbore" ? "Counterbore" : "Countersink", i.Choice("fit") == "tap" ? "Tapping hole" : "Clearance hole");
            return new ErrorValue("swarf.hole-size", $"{row}'s {wide} must be more than its {hole}: it is {F(2 * size.HeadRadius)}, and the {hole} " +
                                                     $"{F(2 * size.Radius)}.")
            {
                Try = $"Mend {row}'s figures in the inspector, under Size (a change there changes every hole of this size), or choose another Size, or " +
                      "Custom to type this hole's own.",
            };
        }

        // Compared within a tolerance far below the four places shown, so arithmetic's last bit never refuses a figure typed.
        const double tolerance = 1e-9;
        if (kind == "counterbored" && !through && depth <= size.BoreDepth + tolerance)
        {
            var bore = row is null ? "the Counterbore depth" : $"{row}'s Counterbore depth";
            return new ErrorValue("swarf.hole-size", $"The Depth must be more than {bore}: it is {F(depth)}, and the Counterbore depth {F(size.BoreDepth)}.")
            {
                Try = $"Make the Depth more than {AtLeast(size.BoreDepth)}, or choose Through for Extent.",
            };
        }

        var cone = size.HeadRadius / Math.Tan(size.Angle / 2 * Math.PI / 180);
        if (kind == "countersunk" && !through && depth < cone - tolerance)
        {
            return new ErrorValue("swarf.hole-size", $"The Depth must be at least {AtLeast(cone)}, the depth of the countersink's cone to its tip, or the tip " +
                                                     $"would poke out below the hole's floor: it is {F(depth)}.")
            {
                Try = $"Make the Depth at least {AtLeast(cone)}, or choose Through for Extent.",
            };
        }

        return null;
    }

    // Choices arrive written in: a driven one is written as a switch over its cases, each of which comes here with its own
    // (CSharpExport.Expression), and a screw size with the document's row on it, whose figures are written as numbers.
    private static string ExportHoles(ExportInputs e)
    {
        string Chosen(string name) => (e.Literal(name) as ChoiceValue)?.Choice ??
                                      throw new InvalidOperationException($"A hole's {name} must be written in by now.");
        var kind = Chosen("kind");
        var places = $"HoleLocations({e["target"]}, {e["at"]})";
        if (kind == Threaded)
        {
            // The thread's own code, the node's, which refuses and warns as the node does (C9).
            var thread = (ChoiceValue)e.Literal("thread")!;
            string name, major, pitch;
            if (thread.Choice == CustomSize)
            {
                (name, major, pitch) = ("this size", e["major"], e["pitch"]);
            }
            else
            {
                var row = thread.Row ?? throw new InvalidOperationException($"The thread {thread.Choice} reached the export without its row.");
                (name, major, pitch) = (row.Key, $"{Results.CSharp(row.Number("major"))} /* {row.Key} */", Results.CSharp(row.Number("pitch")));
            }

            var through = Chosen("extent") == Through;
            var threadDepth = Chosen("thread-extent") == ToDepth ? e["thread-depth"] : "null";
            return $"Threads.Tapped({e["target"]}, {places}, {Results.String(name)}, {major}, {pitch}, {e["allowance"]}, {(through ? "true" : "false")}, " +
                   $"{(through ? "0.0" : e["depth"])}, {threadDepth}, {(Chosen("hand") == "left" ? "true" : "false")}, {e["lead-in"]})";
        }

        if (kind == Nut)
        {
            // The nut trap's own code, the node's, which refuses and warns as the node does (C9).
            var nut = (ChoiceValue)e.Literal("nut")!;
            var row = nut.Row ?? throw new InvalidOperationException($"The nut {nut.Choice} reached the export without its row.");
            var thin = Chosen("nut-kind") == "thin";
            var side = Chosen("entry") == NutTraps.FromSide;
            var through = Chosen("extent") == Through;
            var bridging = Chosen("bridging");
            string Figure(string column) => Results.CSharp(row.Number(column));
            return $"NutTraps.Trapped({e["target"]}, {places}, {Results.String(NutName(row.Key, thin))}, {Figure("flats")} /* {Export.CodeText.Comment(row.Key)} */, " +
                   $"{Figure(thin ? "thin" : "thickness")}, {Figure("clearance")}, {e["allowance"]}, {Results.String(Chosen("entry"))}, {(through ? "true" : "false")}, " +
                   $"{(through ? "0.0" : e["depth"])}, {(Chosen("pocket") == ToDepth ? e["pocket-depth"] : "null")}, {(side ? "0.0" : e["turn"])}, " +
                   $"{(side ? e["slot-direction"] : "0.0")}, {(side ? e["slot-length"] : "0.0")}, {(side ? e["nut-depth"] : "0.0")}, {Results.String(bridging)}, " +
                   $"{(bridging == NutTraps.NoBridging ? "0.0" : e["layer"])})";
        }

        var depth = Chosen("extent") == Through ? $"ThroughDepth({e["target"]})" : e["depth"];
        if (kind == Insert)
        {
            var insert = (ChoiceValue)e.Literal("insert")!;
            var row = insert.Row ?? throw new InvalidOperationException($"The insert {insert.Choice} reached the export without its row.");
            return $"Drilled({e["target"]}, {places}, Warned.Kept(Hole.Make({Results.CSharp(row.Number("diameter") / 2)} /* {row.Key} insert */, {depth})).Value)";
        }

        var size = (ChoiceValue)e.Literal("size")!;
        string radius, head, bore, angle;
        if (size.Choice == CustomSize)
        {
            (radius, head, bore, angle) = ($"{e["diameter"]} / 2", $"{e["head"]} / 2", e["bore"], e["angle"]);
        }
        else
        {
            var row = size.Row ?? throw new InvalidOperationException($"The size {size.Choice} reached the export without its row.");
            var s = SizingOf(row, kind, Chosen("fit"));
            (radius, head, bore, angle) = ($"{Results.CSharp(s.Radius)} /* {Export.CodeText.Comment(row.Key)} */", Results.CSharp(s.HeadRadius), Results.CSharp(s.BoreDepth), Results.CSharp(s.Angle));
        }

        var hole = kind switch
        {
            "counterbored" => $"CounterBoreHole.Make({radius}, {head}, {bore}, {depth})",
            "countersunk" => $"CounterSinkHole.Make({radius}, {head}, {depth}, Angle.FromDegrees({angle}))",
            _ => $"Hole.Make({radius}, {depth})",
        };
        // The tool made once and its warnings kept, as the node makes and keeps it, then cut at every place.
        return $"Drilled({e["target"]}, HoleLocations({e["target"]}, {e["at"]}), Warned.Kept({hole}).Value)";
    }
}
