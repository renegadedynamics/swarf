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

    // A hole's typed length is a Depth, from the surface into the material, so its Extent is "To a depth", as the
    // Extrude's "Up to a face" says where it stops; Through is the Extrude's own. The choice is the Extrude's in name and
    // shape (an `extent` choice, and what it uses only for some keys), so Up to a face could join it as a further key.
    private const string ToDepth = "to-depth";

    private static ChoiceOption[] HoleExtents => [new(Through, "Through"), new(ToDepth, "To a depth")];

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
                Documentation = "Where the holes go: a sketch's points (draw them with the Point tool in a sketch whose Plane is the face to " +
                                "drill), a point, or a list of points. Each must be on a face of the target.",
            },
            Solid("target", "Target") with
            {
                FilledFromSketch = true, Verb = "drill",
                Documentation = "The solid to drill. A new Hole fills it in from the face its points' sketch is drawn on (the sketch's Plane).",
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

        var size = SizingOf(i);
        var through = i.Choice("extent") == Through;
        var depth = through ? Holes.ThroughDepth(target) : i.Number("depth");
        if (Refused(i, kind, size, through, depth) is { } refused)
        {
            return refused;
        }

        var (noShoulder, seated) = kind == "plain" ? (null, []) : Shoulders(target, locations!, kind, size);
        if (noShoulder is not null)
        {
            return noShoulder;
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
        // The target is the target, as the inspector calls it, not "the solid", which could be any solid in the model.
        var result = Checked("op.cut", target, hole, Results.From(target.Subtract(tools)), "hole", "target",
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

        // The mouth: the tool's widest radius, a little more, and long enough to reach through anything the face does
        // inside it; and how far down a patch of the start face is swept to reach its tangent plane.
        var radius = Math.Max(box.Max.X - box.Min.X, box.Max.Y - box.Min.Y) / 2;
        var tb = target.Shape.Bounds();
        var length = Math.Sqrt(Math.Pow(tb.Max.X - tb.Min.X, 2) + Math.Pow(tb.Max.Y - tb.Min.Y, 2) + Math.Pow(tb.Max.Z - tb.Min.Z, 2)) + box.Max.Z - box.Min.Z + 1;
        var faces = target.Faces();
        var holes = new List<int>();
        var regions = new List<Part>();
        for (var n = 0; n < locations.Count; n++)
        {
            var placed = locations[n] * risen;
            if (!target.Common(placed).TryGetValue(out var behind) || behind.Volume <= 1e-9)
            {
                continue;
            }

            var starts = faces.Where(f => f.IsInside(points[n], Holes.OnFace)).ToList();
            var region = starts.All(f => f.GeomType == GeomType.Plane) ? behind : WithoutSliver(behind, starts, locations[n], radius, length);
            if (region.Volume > 1e-9)
            {
                holes.Add(n + 1);
                regions.Add(region);
            }
        }

        if (holes.Count == 0)
        {
            return null;
        }

        // Two holes side by side may reach behind into the same material: it was taken away once, and is counted once.
        var removed = regions.Count == 1 ? regions[0].Volume
            : regions[0].Add(regions.Skip(1).Select(r => r.Shape)).TryGetValue(out var all) ? all.Volume
            : regions.Sum(r => r.Volume);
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

    // What was cut behind a hole's start, less what lies under the start face's own surface inside its mouth: the face's
    // patch within the mouth, swept down along the hole's axis into the part, is the hole's own to cut. Everything, where
    // that can't be worked out.
    private static Part WithoutSliver(Part behind, IReadOnlyList<Face> starts, Location start, double radius, double length)
    {
        try
        {
            var mouth = (start * new Cylinder(radius * 1.01 + 1e-3, 2 * length)).Shape;
            var down = new Plane(start).ZDir * -length;
            var under = starts.SelectMany(f => f.Intersect([mouth])).SelectMany(p => p.Faces()).Select(p => (Shape)Kerf.Topology.Solid.Extrude(p, down)).ToList();
            return under.Count > 0 && behind.Subtract(under).TryGetValue(out var left) ? left : behind;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            return behind;
        }
    }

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
    private static (ErrorValue? None, List<Notice> Said) Shoulders(Part target, IReadOnlyList<Location> locations, string kind, HoleSizing size)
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
            var frame = new Plane(locations[n]);
            bool Material(double angle, double r, double depth) =>
                target.IsInside(frame.Origin + frame.XDir * (r * Math.Cos(angle)) + frame.YDir * (r * Math.Sin(angle)) - frame.ZDir * depth);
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
        string F(double x) => NumberValue.Format(Math.Round(x, 2));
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
    private static string LeastInWords(double x) => NumberValue.Format(Math.Ceiling(Math.Round(x * 100, 6)) / 100);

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
        static string F(double x) => NumberValue.Format(Math.Round(x, 2)) + " mm";
        // A least figure put in words rounded up, as every hole message does it (LeastInWords).
        static string AtLeast(double x) => LeastInWords(x) + " mm";
        var chosen = i.Choice("size");
        var row = chosen == CustomSize ? null : chosen;
        var head = kind == "counterbored" ? "counterbore" : "countersink";
        if (kind != "plain" && size.HeadRadius <= size.Radius)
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
        var size = (ChoiceValue)e.Literal("size")!;
        var depth = Chosen("extent") == Through ? $"ThroughDepth({e["target"]})" : e["depth"];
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
            "counterbored" => $"MakeCounterBoreHole({radius}, {head}, {bore}, {depth}).Value",
            "countersunk" => $"MakeCounterSinkHole({radius}, {head}, {depth}, {angle}).Value",
            _ => $"MakeHole({radius}, {depth}).Value",
        };
        return $"{e["target"]}.Subtract(HoleLocations({e["target"]}, {e["at"]}).Select(l => (Shape)(l * {hole}).Shape)).Value";
    }
}
