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
    private static ChoiceOption[] HoleKinds => [new("plain", "Plain"), new("counterbored", "Counterbored"), new("countersunk", "Countersunk")];

    private const string CustomSize = TableKind.Custom;

    // The options that aren't rows of the document's screw table: the rows are the rest (Parameter.Table).
    private static ChoiceOption[] HoleSizes => [new(CustomSize, "Custom")];

    private static ChoiceOption[] HoleFits => [new("clearance", "Clearance"), new("tap", "Tapping")];

    private const string Through = "through";

    private static ChoiceOption[] HoleEnds => [new(Through, "Through"), new("to-depth", "To a depth")];

    /// <summary>The screw size a new Hole is given: a row of Swarf's screw table, copied into the document when it is.</summary>
    public const string FirstScrew = "M3";

    /// <summary>The warning of a hole whose tool took material away behind the face it starts on (Kerf 0.9.0's holes cut
    /// both ways from where they start).</summary>
    public const string HoleCutsBehind = "swarf.hole-cuts-behind";

    /// <summary>The error of a size that isn't a row of the document's table, or a table the document hasn't got.</summary>
    public const string NoRow = "swarf.no-row";

    /// <summary>The warning of a hole whose row's figures look like a slip (<see cref="TableKind.Doubts"/>): drilled as
    /// they are, and said, since the figures may be meant.</summary>
    public const string RowFigures = "swarf.row-figures";

    private static Operation Hole() => new()
    {
        Id = "op.hole", DisplayName = "Hole", Category = "Features", Icon = "circle-dot", NameStem = "holes",
        Documentation = "Holes for screws, cut into a solid at points: plain, counterbored for a socket head cap screw, or countersunk for a " +
                        "countersunk screw; a clearance hole for the screw to pass, or a tapping hole for a thread. The size is a screw (M3, " +
                        "#4-40), whose figures come from the document's screw table, or Custom to type them. Each hole goes into the face its " +
                        "point is on, square to it.",
        Parameters =
        [
            new Parameter("at", "At", ValueKind.Sketch)
            {
                AlsoAccepts = [ValueKind.Vector, ValueKind.List], Verb = "drill at",
                Documentation = "Where the holes go: a sketch's points (draw them, and place the sketch on the face to drill), a point, or a list " +
                                "of points. Each must be on a face of the target.",
            },
            Solid("target", "Target") with
            {
                FilledFromSketch = true, Verb = "drill",
                Documentation = "The solid to drill. A new node fills it in from the face its points' sketch is placed on.",
            },
            ChoiceOf("kind", "Kind", HoleKinds, "plain") with
            {
                Documentation = "A plain hole; counterbored, so a socket head cap screw's head sits below the surface; or countersunk, so a " +
                                "countersunk screw's head sits flush.",
            },
            ChoiceOf("size", "Size", HoleSizes, FirstScrew) with
            {
                Table = TableKind.Screws,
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
            ChoiceOf("ends", "Ends", HoleEnds, Through) with
            {
                Documentation = "Right through the solid, or to a depth.",
            },
            Length("depth", "Depth", 10) with
            {
                OnlyWhen = new UsedWhen("ends", ["to-depth"]),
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

        var (locations, problem) = Holes.Locations(target, points);
        if (problem is not null)
        {
            return new ErrorValue("swarf.hole-point", problem);
        }

        var size = SizingOf(i);
        var through = i.Choice("ends") == Through;
        var depth = through ? Holes.ThroughDepth(target) : i.Number("depth");
        if (Refused(kind, size, through, depth) is { } refused)
        {
            return refused;
        }

        var made = kind switch
        {
            "counterbored" => Kerf.Modeling.Operations.MakeCounterBoreHole(size.Radius, size.HeadRadius, size.BoreDepth, depth),
            "countersunk" => Kerf.Modeling.Operations.MakeCounterSinkHole(size.Radius, size.HeadRadius, depth, size.Angle),
            _ => Kerf.Modeling.Operations.MakeHole(size.Radius, depth),
        };
        if (!made.TryGetValue(out var hole))
        {
            return ErrorValue.From(made);
        }

        var tools = locations!.Select(l => (Shape)(l * hole).Shape).ToList();
        var result = Checked("op.cut", target, hole, Results.From(target.Subtract(tools)), "hole", "solid",
                             "Are the points on the solid, and the depth right?");
        if (result is not PartValue)
        {
            return result;
        }

        if (CutsBehind(target, hole, locations!, points) is { } behind)
        {
            result = result with { Warnings = [.. result.Warnings, behind] };
        }

        return i["size"] is ChoiceValue { Row: { } row } && TableKind.Screws.Doubts(row) is { Count: > 0 } doubts
            ? result with
            {
                Warnings = [.. result.Warnings, new Notice(RowFigures, string.Join(" ", doubts))
                {
                    Try = $"Check {row.Key}'s figures in the document's screw table (select a hole of that size), and mend any typed wrongly.",
                }],
            }
            : result;
    }

    /// <summary>
    /// Whether Kerf 0.9.0's hole took material away behind the face a hole starts on, which it does because its tool
    /// goes as far above its start as below it (Kerf's <c>Hole.HoleDepth</c>: "twice the depth given"): a through hole
    /// drilled into the inside of one arm of a U goes through the other arm too, and a hole to a depth also cuts that
    /// depth into whatever stands above its face. Kerf's next hole operations cut one way; until Swarf takes them, a
    /// result that may be wrong is said (wrong must be loud).
    /// <para>
    /// What is measured: the target within the tool's part above each start plane (the tool cut off at the plane). On a
    /// flat start face anything there is material the hole shouldn't have touched. On a curved face the surface may rise
    /// above its own tangent plane inside the hole's mouth (the inside of a bore), and that sliver is the hole's to cut, as
    /// Kerf's next holes cut it; so there only material that starts clear of the plane (further than a hundredth of the
    /// hole's radius above it) is counted. A boss on a curved face that rises from the very rim of the hole's mouth can't
    /// be told from that sliver, and isn't said: the guide's page on holes says so.
    /// </para>
    /// </summary>
    private static Notice? CutsBehind(Part target, Part hole, IReadOnlyList<Location> locations, IReadOnlyList<Point3D> points)
    {
        var box = hole.Shape.Bounds();
        if (box.Max.Z <= 1e-9)
        {
            return null; // a tool that is all below its start: nothing behind (the next Kerf's holes)
        }

        // The tool above its start plane, in the tool's own frame: a box from the plane up, wider than the tool.
        var reach = Math.Max(box.Max.X - box.Min.X, box.Max.Y - box.Min.Y) + 1;
        var upper = new Box(2 * reach, 2 * reach, box.Max.Z + 1, align: new Alignment(Align.Center, Align.Center, Align.Min));
        if (!hole.Common(upper).TryGetValue(out var risen) || risen.Volume < 1e-12)
        {
            return null;
        }

        var radius = Math.Max(box.Max.X - box.Min.X, box.Max.Y - box.Min.Y) / 2;
        var faces = target.Faces();
        var holes = new List<int>();
        double removed = 0;
        for (var n = 0; n < locations.Count; n++)
        {
            var placed = locations[n] * risen;
            if (!target.Common(placed).TryGetValue(out var behind) || behind.Volume <= 1e-9)
            {
                continue;
            }

            var flat = faces.Where(f => f.IsInside(points[n], Holes.OnFace)).All(f => f.GeomType == GeomType.Plane);
            var clear = flat ? behind.Solids().Sum(s => s.Volume)
                : behind.Solids().Where(s => LowestAbove(s, locations[n]) > radius / 100).Sum(s => s.Volume);
            if (clear > 1e-9)
            {
                holes.Add(n + 1);
                removed += clear;
            }
        }

        if (holes.Count == 0)
        {
            return null;
        }

        var which = holes.Count == 1 ? $"Hole {holes[0]}" : $"Holes {string.Join(", ", holes.Take(holes.Count - 1))} and {holes[^1]}";
        return new Notice(HoleCutsBehind,
            $"{which} also cut{(holes.Count == 1 ? "s" : "")} away {NumberValue.Format(removed)} mm³ behind the face {(holes.Count == 1 ? "it starts" : "they start")} on: " +
            "the Kerf this Swarf is built on cuts a hole both ways from where it starts. The next Kerf cuts one way, and Swarf will then cut " +
            "only into the solid.")
        {
            Try = "Look at what is behind the hole's start in the view. If that cut is wrong, drill from the other side, or make the hole " +
                  "with a Cylinder and a Cut.",
        };
    }

    // How far above a hole's start plane the lowest point of a solid is, along the hole's axis (its Z, out of the part).
    private static double LowestAbove(Solid solid, Location start)
    {
        var plane = new Plane(start);
        return solid.Vertices().Select(v => plane.ToLocalCoords(v.Center()).Z)
            .Concat(solid.Edges().Select(e => plane.ToLocalCoords(e.PositionAt(0.5)).Z))
            .DefaultIfEmpty(0).Min();
    }

    /// <summary>
    /// Sizes that would make a hole other than the one asked for, refused rather than cut (wrong must be loud): a head no
    /// wider than the hole, a counterbore as deep as the hole, or a countersink whose cone would poke out below a blind
    /// hole's floor (Kerf's countersink is a whole cone, to its tip).
    /// </summary>
    private static ErrorValue? Refused(string kind, HoleSizing size, bool through, double depth)
    {
        string F(double x) => NumberValue.Format(x);
        if (kind != "plain" && size.HeadRadius <= size.Radius)
        {
            return new ErrorValue("swarf.hole-size", $"The {(kind == "counterbored" ? "counterbore" : "countersink")} must be wider than the hole: its diameter is " +
                                                     $"{F(2 * size.HeadRadius)} mm, and the hole's {F(2 * size.Radius)} mm.");
        }

        if (kind == "counterbored" && !through && depth <= size.BoreDepth)
        {
            return new ErrorValue("swarf.hole-size", $"The hole must be deeper than its counterbore: it is {F(depth)} mm deep, and the counterbore {F(size.BoreDepth)} mm.");
        }

        var cone = size.HeadRadius / Math.Tan(size.Angle / 2 * Math.PI / 180);
        if (kind == "countersunk" && !through && depth < cone)
        {
            return new ErrorValue("swarf.hole-size", $"The hole must be at least {F(cone)} mm deep, the depth of the countersink's cone to its tip, or the tip " +
                                                     $"would poke out below the hole's floor; it is {F(depth)} mm deep.");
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
        var size = (ChoiceValue)e.Literal("size")!;
        var depth = Chosen("ends") == Through ? $"ThroughDepth({e["target"]})" : e["depth"];
        string radius, head, bore, angle;
        if (size.Choice == CustomSize)
        {
            (radius, head, bore, angle) = ($"{e["diameter"]} / 2", $"{e["head"]} / 2", e["bore"], e["angle"]);
        }
        else
        {
            var row = size.Row ?? throw new InvalidOperationException($"The size {size.Choice} reached the export without its row.");
            var s = SizingOf(row, kind, Chosen("fit"));
            (radius, head, bore, angle) = ($"{Results.CSharp(s.Radius)} /* {row.Key} */", Results.CSharp(s.HeadRadius), Results.CSharp(s.BoreDepth), Results.CSharp(s.Angle));
        }

        var hole = kind switch
        {
            "counterbored" => $"MakeCounterBoreHole({radius}, {head}, {bore}, {depth}).Value",
            "countersunk" => $"MakeCounterSinkHole({radius}, {head}, {depth}, {angle}).Value",
            _ => $"MakeHole({radius}, {depth}).Value",
        };
        return $"{e["target"]}.Subtract(HoleLocations({e["target"]}, {e["at"]}).Select(l => (Shape)(l * {hole}).Shape)).Value";
    }
}
