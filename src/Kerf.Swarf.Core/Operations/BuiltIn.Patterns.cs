using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Operations;

/// <summary>
/// Mirror and patterns (roadmap: more of Kerf 0.7.0's operations; owner, 16 November 2026): copies of a solid, joined to
/// it, cutting a target, or on their own (C22's Result and Target). A new node joins the solid it copies: model half and
/// mirror it; a row of bosses. For holes, choose Cut and the plate as the target.
/// </summary>
public static partial class BuiltIn
{
    private static IEnumerable<Operation> Patterns() => [Mirror(), PatternLine(), PatternCircle(), PatternPath()];

    private static Operation Mirror() => new()
    {
        Id = "op.mirror", DisplayName = "Mirror", Category = "Patterns", Icon = "split", NameStem = "mirrored",
        Documentation = "A solid mirrored about a plane: YZ (across X), XZ (across Y), XY (across Z), a flat face, so a part mirrors about its own " +
                        "side, or a plane node: one midway between two faces, a sketch's plane, a plane moved along its normal. Joined to the solid " +
                        "by default, so half a part becomes the whole. " + Normals,
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "mirror", Documentation = "The solid to mirror." },
            PlaneInput("plane", "Plane", "YZ") with
            {
                Documentation = "The plane it's mirrored about: a standard plane (YZ mirrors across X, XZ across Y, XY across Z), moved along its " +
                                "normal if need be (YZ + 20 mm), a plane node, or a flat face picked in the view.",
            },
            .. Combining("mirror"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape").OrCarriesOn("target"),
        Evaluate = i =>
        {
            var (shape, plane) = (i.Part("shape"), i.Plane("plane"));
            var mirrored = Kerf.Modeling.Operations.Mirror(shape, plane);
            var result = Combined(i, "mirror", mirrored);
            return result is PartValue && OntoItself(shape, mirrored)
                ? result with
                {
                    // That the mirror is the solid itself is the news; that joining it to itself added nothing follows.
                    Warnings =
                    [
                        .. result.Warnings.Where(w => w.Code != JoinNothing),
                        new Notice(MirrorSame, $"The mirror is the solid itself: the plane, {Planes.Describe(plane, NumberUnit.Millimetre)}, cuts it into " +
                                               "two halves that mirror each other, so mirroring changes nothing.")
                        {
                            Try = "Mirror about the solid's side: pick that face in the view as the plane, or move the plane there " +
                                  "(YZ + 5 mm, for a box 10 mm long centred over the origin). Half a part, mirrored about its edge, becomes the whole.",
                        },
                    ],
                }
                : result;
        },
        Export = e => Combined(e, $"Mirror({e["shape"]}, {e["plane"]})"),
    };

    /// <summary>The warning of a mirror that lands on the solid it mirrors, so changes nothing.</summary>
    public const string MirrorSame = "swarf.mirror-same";

    // Whether a mirrored copy fills the same space as the solid: what they share is the whole of both. A Boolean that
    // fails here proves nothing, so says nothing.
    private static bool OntoItself(Part shape, Part mirrored)
    {
        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));
        return Same(mirrored.Volume, shape.Volume) && shape.Common(mirrored).TryGetValue(out var shared) && Same(shared.Volume, shape.Volume);
    }

    private static Operation PatternLine() => new()
    {
        Id = "op.pattern-line", DisplayName = "Pattern in a line", Category = "Patterns", Icon = "layout-grid", NameStem = "pattern",
        Documentation = "Copies of a solid in a line, the solid itself the first, the Spacing apart along a Direction: X, Y or Z, a straight edge, a " +
                        "flat face's normal, a round face's axis or a sketch's line. Joined to it by default (a row of bosses), or cut from a target " +
                        "(a row of holes in a plate). A pattern of a pattern makes a grid.",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "copy", Documentation = "The solid to copy." },
            Count(),
            AxisInput("direction", "Direction", "X") with
            {
                Documentation = "Which way the copies run: X, Y or Z, an axis node, a straight edge (a sketch's line too), a flat face (its normal) " +
                                "or a round face (its axis). Only its way counts; an axis from an edge or a face points up (+Z), or for a level one " +
                                "towards +X, or else +Y, whichever way the edge or line was drawn, so a line drawn backwards runs the same way. The view's " +
                                "arrow on the direction shows it; a negative Spacing runs the other way.",
            },
            SignedLength("spacing", "Spacing", 10) with
            {
                Documentation = "How far apart the copies are, along the Direction; negative runs the other way.",
            },
            ChoiceOf("spacing-is", "Spacing is", SpacingIs, "between") with
            {
                Tucked = true,
                Documentation = "What the Spacing measures: between one copy and the next, or from the first to the last, as a sketch's pattern's does.",
            },
            .. Combining("pattern"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape").OrCarriesOn("target"),
        Evaluate = i =>
        {
            if (Whole(i, "count") is { } wrong)
            {
                return wrong;
            }

            var count = (int)i.Number("count");
            var d = i.Axis("direction").Direction;
            var spacing = i.Number("spacing");
            var step = i.Choice("spacing-is") == "whole" ? count > 1 ? spacing / (count - 1) : 0 : spacing;
            var shape = i.Part("shape");
            var places = Enumerable.Range(1, count - 1).Select(n => new Location(new Vector3D(n * step * d.X, n * step * d.Y, n * step * d.Z))).ToList();
            return Patterned(i, shape, places, [.. places.Select(p => (Shape)(p * shape).Shape)],
                "Give a Spacing that moves each copy clear of the last: 0 mm leaves every copy where the solid is.",
                "Check Count, Direction and Spacing against the target: the copies run from the solid itself, the Spacing apart, and each must meet " +
                "the target to do anything to it. Give a smaller Count or Spacing, or make the target bigger.");
        },
        Export = e =>
        {
            var whole = (e.Literal("spacing-is") as ChoiceValue)?.Choice == "whole";
            var step = whole ? $"{e["spacing"]} / ({e["count"]} - 1)" : e["spacing"];
            return Combined(e, $"{e["shape"]}.Add(Enumerable.Range(1, (int){e["count"]} - 1).Select(n => (Shape)(new Location(DirectionOf({e["direction"]}) * (n * ({step}))) * " +
                               $"{e["shape"]}).Shape)).Value");
        },
    };

    /// <summary>What a pattern's Spacing measures, in a sketch's patterns' words (SketchNodes.Derived): between one copy and
    /// the next, or from the first to the last.</summary>
    private static ChoiceOption[] SpacingIs => [new("between", "Between copies"), new("whole", "First to last")];

    /// <summary>How copies are spread along a path: over all of it, a Spacing apart, or as many as fit a Spacing apart.</summary>
    private static ChoiceOption[] SpreadAlong => [new("whole", "The whole path"), new("between", "Between copies"), new("fit", "As many as fit")];

    private static Operation PatternPath() => new()
    {
        Id = "op.pattern-path", DisplayName = "Pattern along a path", Category = "Patterns", Icon = "spline", NameStem = "pattern",
        Documentation = "Copies of a solid along a path, the solid itself the first, where it is: each copy is moved by how far the path has gone from " +
                        "its start, measured along its true length. The path is a sketch's (open, or closed into one loop), a helix, or edges picked " +
                        "on a solid that join end to end. Spread over the whole path by default; or a Spacing apart. Each copy keeps the solid's " +
                        "orientation unless it turns with the path. Joined to the solid by default, or cut from a target (holes along a curve).",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "copy", Documentation = "The solid to copy." },
            new Parameter("path", "Path", ValueKind.Curve)
            {
                AlsoAccepts = [ValueKind.Edges, ValueKind.Sketch],
                Documentation = "What the copies follow, from its start: a sketch's open curves, from where its first curve was drawn from, or the " +
                                "boundary of a sketch of one closed shape; a helix, from its foot; or edges picked on a solid, joining end to end, which " +
                                "start at their end nearest the solid copied, whatever order they were picked in. A closed path, a sketch's or edges, " +
                                "starts at its point nearest the solid, so the first copy is the solid where it stands, and runs anticlockwise seen " +
                                "from above (else from +X, else +Y). The view's arrow on the path shows where it starts and which way it goes. A " +
                                "sketch used here can be another node's profile too.",
                WhenMissing = "Draw the path in a sketch (lines, arcs and splines, open or closed into one loop) above the pattern, then choose it as the " +
                              "pattern's Path in the inspector; or pick edges of a solid in the view.",
            },
            ChoiceOf("spacing-is", "Spacing is", SpreadAlong, "whole") with
            {
                Documentation = "How the copies are spread: the Count evenly over the whole path (round a closed one, the last short of the first), " +
                                "the Count a Spacing apart, or as many as fit a Spacing apart.",
            },
            Count(5) with { OnlyWhen = new UsedWhen("spacing-is", ["fit"]) { Unless = true } },
            Length("spacing", "Spacing", 10) with
            {
                OnlyWhen = new UsedWhen("spacing-is", ["between", "fit"]),
                Documentation = "How far apart the copies are, along the path.",
            },
            new Parameter("turn", "Turn with the path", ValueKind.Boolean)
            {
                Default = new BooleanValue(false),
                Documentation = "Turn each copy as the path turns, so a copy stays square to it (a sweep's profile turns so). Off, every copy keeps " +
                                "the solid's own orientation, as pegs on a plate stand up whichever way the path runs. A path with a sharp corner " +
                                "runs no one way there, so can't be turned with: round its corners.",
            },
            new Parameter("reverse", "Run the other way", ValueKind.Boolean)
            {
                Default = new BooleanValue(false),
                Tucked = true,
                Documentation = "Run the copies the other way along the path: round a closed one clockwise, seen from above; along an open one from " +
                                "its other end.",
            },
            .. Combining("pattern"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape").OrCarriesOn("target"),
        Evaluate = i =>
        {
            var spread = i.Choice("spacing-is");
            if (spread != "fit" && Whole(i, "count") is { } wrong)
            {
                return wrong;
            }

            var given = i["path"] switch
            {
                CurveValue c => (object)c.Segments,
                EdgesValue e => e.Edges,
                SketchValue k => k.Sketch,
                var other => other,
            };
            var shape = i.Part("shape");
            IReadOnlyList<Location> places;
            AlongAPath.Run run;
            try
            {
                (run, places) = AlongAPath.Pattern(given, shape, spread == "fit" ? 0 : (int)i.Number("count"), spread, spread == "whole" ? 0 : i.Number("spacing"),
                    ((BooleanValue)i["turn"]).Boolean, ((BooleanValue)i["reverse"]).Boolean);
            }
            catch (AlongAPath.Refused refused)
            {
                return new ErrorValue(refused.Code, refused.Said) { Input = "path", Try = refused.Try };
            }

            var copies = places.Select(p => (Shape)(p * shape).Shape).ToList();
            var made = Patterned(i, shape, places, copies,
                "Give a path that goes somewhere: the copies are moved by how far along it they are, so a path of no length leaves them where the solid is.",
                "Check the Path, Count and Spacing against the target: the copies run from the solid itself, moved as far as the path goes, and each " +
                "must meet the target to do anything to it.", overlaps: true);
            // A start that is a near tie may jump round the path as the solid moves: said, never left to surprise.
            return made is PartValue && run.Doubt is { } doubt
                ? made with
                {
                    Warnings =
                    [
                        .. made.Warnings,
                        new Notice(PathStartUnclear, doubt)
                        {
                            Try = "Move the solid nearer the place on the path where the copies should start, so that place is its nearest; along an " +
                                  "open path, Run the other way (under More options) chooses the other end.",
                        },
                    ],
                }
                : made;
        },
        Export = e =>
        {
            var spread = (e.Literal("spacing-is") as ChoiceValue)?.Choice ?? "whole";
            var count = spread == "fit" ? "0" : $"(int){e["count"]}";
            var spacing = spread == "whole" ? "0.0" : e["spacing"];
            var places = $"AlongAPath.Pattern({e["path"]}, {e["shape"]}, {count}, {Results.String(spread)}, {spacing}, {e["turn"]}, {e["reverse"]}).Places";
            return Combined(e, $"{e["shape"]}.Add({places}.Select(l => (Shape)(l * {e["shape"]}).Shape)).Value");
        },
    };

    /// <summary>The warning of a path whose start is a near tie, so may jump round it as the solid moves.</summary>
    public const string PathStartUnclear = "swarf.path-start-unclear";

    /// <summary>The warning of copies along a path that cross each other.</summary>
    public const string CopiesOverlap = "swarf.copies-overlap";

    // Copies that cross each other, in any pattern (the review: a hairpin path's copies crossing copies across the bend,
    // and rows whose copies run into each other, were joined in silence): the joined copies' volume, which the pattern
    // has worked out already, says whether any do; only then are the solids of every copy swept by their boxes along X,
    // so only those whose boxes meet are Booleaned, never every pair. Each pair is named as the maker counts the copies.
    // Two solids of the one copy that overlap (a list given as the shape) are the shape's own, not the pattern's, and
    // say nothing here; where the volume says copies overlap and no pair can be found, that is still said.
    private static Notice? Overlapping(Part shape, IReadOnlyList<Shape> copies, Part joined)
    {
        if (copies.Count == 0 || joined.Volume >= (copies.Count + 1) * shape.Volume * (1 - 1e-6))
        {
            return null;
        }

        var items = shape.Solids().Select(s => (N: 0, S: (Shape)s)).Concat(copies.SelectMany((c, k) => c.Solids().Select(s => (N: k + 1, S: (Shape)s))))
                         .Select(x => (x.N, x.S, B: x.S.Bounds())).OrderBy(x => x.B.Min.X).ThenBy(x => x.N).ToList();
        var crossing = new SortedSet<(int, int)>();
        var own = false;
        for (var a = 0; a < items.Count; a++)
        {
            for (var b = a + 1; b < items.Count && items[b].B.Min.X <= items[a].B.Max.X - Holes.OnFace; b++)
            {
                var (p, q) = (items[a], items[b]);
                if (!Across(p.B.Min.Y, p.B.Max.Y, q.B.Min.Y, q.B.Max.Y) || !Across(p.B.Min.Z, p.B.Max.Z, q.B.Min.Z, q.B.Max.Z) || !new Part(p.S).Common(q.S).TryGetValue(out var shared) ||
                    shared.Volume <= 1e-6 * Math.Min(p.S.Volume, q.S.Volume))
                {
                    continue;
                }

                if (p.N == q.N)
                {
                    own = true;
                }
                else
                {
                    crossing.Add((Math.Min(p.N, q.N) + 1, Math.Max(p.N, q.N) + 1));
                }
            }
        }

        static bool Across(double a0, double a1, double b0, double b1) => Math.Min(a1, b1) - Math.Max(a0, b0) > Holes.OnFace;

        const string advice = "Give a bigger spacing or a smaller count, or move the solid further from the axis or the path, so the copies stand apart; or leave " +
                           "it, if copies running into each other is what you want.";
        if (crossing.Count == 0)
        {
            return own ? null : new Notice(CopiesOverlap, "Some of the pattern's copies overlap each other, so they are joined where they meet.") { Try = advice };
        }

        var said = string.Join(", ", crossing.Take(3).Select(p => $"{p.Item1} and {p.Item2}")) + (crossing.Count > 3 ? $", and {crossing.Count - 3} more pairs" : "");
        return new Notice(CopiesOverlap, $"The pattern's copies overlap each other: numbers {said} (counting the solid itself as number 1), so they are joined where they meet.")
        {
            Try = advice,
        };
    }

    private static Operation PatternCircle() => new()
    {
        Id = "op.pattern-circle", DisplayName = "Pattern round a circle", Category = "Patterns", Icon = "orbit", NameStem = "pattern",
        Documentation = "Copies of a solid turned about an axis, the solid itself the first, spread over the angle (360° all the way round): " +
                        "joined to it by default, or cut from a target (a bolt circle). The axis is X, Y or Z through the origin, an axis node, a " +
                        "straight edge, or a round face's axis (a ring of holes round a boss). " + Turning,
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "copy", Documentation = "The solid to copy." },
            Count(6),
            AxisInput("axis", "Axis", "Z") with
            {
                Documentation = "The axis the copies turn about: X, Y or Z through the origin, an axis node, a straight edge, or a round face.",
            },
            new Parameter("angle", "Angle", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(360, Dimension.Angle), Minimum = -360, Maximum = 360,
                Documentation = "How far round the copies go: all the way (360°), or from the first copy to the last; positive is anticlockwise, " +
                                "seen from the axis's tip, negative the other way.",
            },
            .. Combining("pattern"),
        ],
        Output = ValueKind.Part,
        Chain = Chain.Leads("shape", carriesOn: "shape").OrCarriesOn("target"),
        Evaluate = i =>
        {
            if (Whole(i, "count") is { } wrong)
            {
                return wrong;
            }

            if (NoTurn(i.Number("angle")) is { } none)
            {
                return none;
            }

            var count = (int)i.Number("count");
            var step = AngleStep(i.Number("angle"), count);
            var shape = i.Part("shape");
            var axis = i.Axis("axis");
            // The copies as they always were; their places, the same turns, only to tell where each is (Missed).
            var copies = Enumerable.Range(1, count - 1).Select(n => (Shape)shape.Rotate(axis, n * step).Shape).ToList();
            var places = Enumerable.Range(1, count - 1).Select(n => (Location)new Rotation(axis, n * step)).ToList();
            return Patterned(i, shape, places, copies,
                "Turn it about an axis away from the solid's middle: a round part turned about its own axis stays where it is. " +
                "Move the solid off the axis first, or choose another Axis.",
                "Check Count, Angle and Axis against the target: the copies turn from the solid itself about the Axis, and each must meet the " +
                "target to do anything to it. Move the solid nearer the Axis, give a smaller Angle, or make the target bigger.");
        },
        Export = e =>
        {
            // 360° all the way round: the step is a share of it; less, the first copy and the last are the angle apart.
            var step = e.Literal("angle") is NumberValue { Number: 360 or -360 } n ? $"{NumberValue.Format(n.Number)}.0 / {e["count"]}" : $"{e["angle"]} / ({e["count"]} - 1)";
            return Combined(e, $"{e["shape"]}.Add(Enumerable.Range(1, (int){e["count"]} - 1).Select(n => (Shape){e["shape"]}.Rotate({e["axis"]}, n * {step}).Shape)).Value");
        },
    };

    private static Parameter Count(double @default = 3) =>
        new("count", "Count", ValueKind.Number)
        {
            Dimension = Dimension.None, Default = new NumberValue(@default, Dimension.None), Minimum = 1, Maximum = 1000,
            Documentation = "How many, the solid itself included: a whole number, 2 or more to make any copies (1 is the solid alone, and says so).",
        };

    /// <summary>The warning of a pattern that makes no copies: a count of 1.</summary>
    public const string PatternOne = "swarf.pattern-one";

    /// <summary>The warning of a pattern whose copies all land on the solid itself, so it changes nothing.</summary>
    public const string PatternSame = "swarf.pattern-same";

    // A count is a whole number: rounding 2.5 quietly would be wrong (it must be loud). Below 1, the parameter's own
    // check has said so before the node runs ("Count must be at least 1; it is 0.").
    private static ErrorValue? Whole(Inputs i, string name) =>
        i.Number(name) != Math.Floor(i.Number(name))
            ? new ErrorValue("swarf.whole-number", $"Count must be a whole number; it is {NumberValue.Format(i.Number(name))}.")
            {
                Try = "Give how many there are, the solid itself included: 3 is the solid and two copies.",
            }
            : null;

    // The pattern, combined as the node says, and said where it adds nothing (wrong must be loud): a count of 1 is the
    // solid alone, and copies that all land on it (a round part turned about its own axis) add nothing. Either result is
    // given as it is, since a count driven by a number may be 1 on purpose, but never in silence. A Boolean that fails
    // here proves nothing, so says nothing, as Mirror's check.
    // Each copy's place (the solid itself is the first, where it is) is given beside the copy, so where a copy lies can be
    // told by moving points and boxes, not shapes (Missed).
    private static Value Patterned(Inputs i, Part shape, IReadOnlyList<Location> places, IReadOnlyList<Shape> list, string same, string fit, bool overlaps = false)
    {
        var joined = shape.Add(list); // adding nothing (a count of 1) gives the shape itself
        var result = Combined(i, "pattern", joined);
        if (result is not PartValue)
        {
            return result;
        }

        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));
        var warning = list.Count == 0
            ? new Notice(PatternOne, "A count of 1 makes no copies: the pattern is the solid alone.")
            {
                Try = "Give Count 2 or more: it is how many there are, the solid itself included.",
            }
            : joined.TryGetValue(out var all) && Same(all.Volume, shape.Volume) && Lands(shape, list)
                ? new Notice(PatternSame, "Every copy lands on the solid itself, so the pattern adds nothing to it.") { Try = same }
                : null;
        if (warning is not null)
        {
            // That the pattern adds nothing to the solid is the news; that joining it to the solid added nothing follows.
            return result with { Warnings = [.. result.Warnings.Where(w => w.Code != JoinNothing), warning] };
        }

        // Copies along a path that run into each other are joined where they meet, and said. A row or a ring whose copies
        // overlap says nothing, as C22's settled notes have it (a new Pattern round a circle after a new Box is a star of
        // six that says nothing): whether they should is the owner's to decide.
        List<Notice> said = overlaps && joined.TryGetValue(out var whole) && Overlapping(shape, list, whole) is { } overlap ? [overlap] : [];
        said.AddRange(Missed(i, shape, places, list, (PartValue)result, fit));
        return said.Count > 0 ? result with { Warnings = [.. result.Warnings, .. said] } : result;
    }

    /// <summary>
    /// Which of a pattern's count did nothing to its target (the soak, 21 November 2026: the guide's row of holes given a
    /// Count of 5 cut four, the fifth off the plate, said nowhere), as an item of a list of tools is said
    /// (<see cref="Combine"/>): numbered as the maker counts them, the solid itself the first. A copy that didn't meet the
    /// target is said by <see cref="CutMissed"/>, <see cref="IntersectMissed"/> or <see cref="JoinApart"/>; one inside a
    /// target it is joined to, which met it and added nothing, by <see cref="JoinNothing"/>. Where the solid copied is
    /// several solids (a pattern of a pattern), each solid of each copy is judged (the review: a grid of holes on a plate
    /// narrower than it cut 20 fewer and said nothing, as every row met the plate).
    /// <para>
    /// How it is told, cheaply, as every pattern with a target pays it. Cut or intersected, a solid meets the target where
    /// its centre, inside it, is inside the target (one point's classification, which is every hole in a plate); else it
    /// meets nothing where its box, moved with it, is clear of the target's, or its distance from the target is more than
    /// a hair; else, touching or crossing the target with its centre outside, its own intersection with the target says
    /// (rare, so paid only then: a copy only touching the target cuts nothing, and is said). Joined, the copies' volume
    /// against what the join added says whether any lies inside the target, and the solids the result has whether any is
    /// apart: only then is each looked at, by its box, then its distance, or a join of it alone for one inside; touching is
    /// meeting. Nothing is said where the whole did nothing, which the whole says (<see cref="Checked"/>), or where the
    /// target is the solid copied, which the pattern's own checks cover.
    /// </para>
    /// </summary>
    private static List<Notice> Missed(Inputs i, Part shape, IReadOnlyList<Location> places, IReadOnlyList<Shape> copies, PartValue result, string fit)
    {
        var choice = i.Choice("result");
        if (choice == NewSolid || i.Part("target") is var target && (ReferenceEquals(target, shape) || target.Shape.IsSame(shape.Shape)))
        {
            return [];
        }

        if (result.Warnings.Any(w => w.Code is CutNothing or JoinNothing or IntersectNothing or JoinApart))
        {
            return [];
        }

        var count = copies.Count + 1;
        var solids = shape.Solids().ToList();
        var each = solids.Count;
        var pieces = new Dictionary<int, IReadOnlyList<Shape>>();
        Shape Piece(int n, int s) => n == 0 ? solids[s] : (pieces.TryGetValue(n, out var got) ? got : pieces[n] = [.. copies[n - 1].Solids()])[s];
        Point3D Moved(int n, Point3D p) => n == 0 ? p : new Plane(places[n - 1]) is var f ? f.Origin + f.XDir * p.X + f.YDir * p.Y + f.ZDir * p.Z : p;
        var boxes = solids.Select(s => s.Bounds()).ToList();
        var box = target.Shape.Bounds();
        BoundingBox BoxOf(int n, int s)
        {
            var (a, b) = (boxes[s].Min, boxes[s].Max);
            return BoundingBox.Of([.. from x in new[] { a.X, b.X } from y in new[] { a.Y, b.Y } from z in new[] { a.Z, b.Z } select Moved(n, new Point3D(x, y, z))]);
        }

        bool Apart(int n, int s) => BoxOf(n, s).Disjoint(box, Holes.OnFace) || Piece(n, s).DistanceTo(target.Shape) > Holes.OnFace;
        var all = (from n in Enumerable.Range(0, count) from s in Enumerable.Range(0, each) select (n, s)).ToList();
        var found = new List<Notice>();
        if (choice is "cut" or "intersect")
        {
            var centres = solids.Select(s => s.Center()).ToList();
            var held = solids.Select((s, k) => s.IsInside(centres[k])).ToList();
            bool Meets((int n, int s) p)
            {
                if (held[p.s] && target.IsInside(Moved(p.n, centres[p.s])))
                {
                    return true;
                }

                if (Apart(p.n, p.s))
                {
                    return false;
                }

                // Touching or crossing, its centre outside: what it shares with the target says.
                var piece = Piece(p.n, p.s);
                return !target.Common(piece).TryGetValue(out var shared) || shared.Volume > 1e-9 * Math.Max(1, piece.Volume);
            }

            var idle = all.Where(p => !Meets(p)).ToList();
            if (idle.Count > 0)
            {
                var one = idle.Count == 1;
                found.Add(new Notice(choice == "cut" ? CutMissed : IntersectMissed, choice == "cut"
                    ? $"{Of(idle, count, each)} {(one ? "cuts" : "cut")} nothing{Counting(idle, count, each)}: {Which(idle, count, each)}, clear of the target."
                    : $"{Of(idle, count, each)} {(one ? "shares" : "share")} nothing with the target, so {(one ? "adds" : "add")} nothing to what is kept" +
                      $"{Counting(idle, count, each)}: {Which(idle, count, each)}.") { Try = fit });
            }

            return found;
        }

        var after = result.Part;
        if (after.Solids().Count > target.Solids().Count)
        {
            var apart = all.Where(p => Apart(p.n, p.s)).ToList();
            if (apart.Count > 0)
            {
                found.Add(new Notice(JoinApart, $"{Of(apart, count, each)} {(apart.Count == 1 ? "doesn't" : "don't")} touch the target" +
                                                $"{Counting(apart, count, each)}: {Which(apart, count, each)}, so the result is {after.Solids().Count} separate solids.")
                {
                    Try = fit,
                });
            }
        }

        // Every copy's whole volume added (less what they share with each other) means none lies inside the target.
        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));
        if (after.Volume - target.Volume < count * shape.Volume * (1 - 1e-9))
        {
            var inside = all.Where(p => BoxOf(p.n, p.s).Within(box, Holes.OnFace) &&
                                        target.Add(Piece(p.n, p.s)).TryGetValue(out var with) && Same(with.Volume, target.Volume)).ToList();
            if (inside.Count > 0)
            {
                found.Add(new Notice(JoinNothing, $"{Of(inside, count, each)} add{(inside.Count == 1 ? "s" : "")} nothing{Counting(inside, count, each)}: " +
                                                  $"{Which(inside, count, each)}, wholly inside the target.")
                {
                    Try = fit,
                });
            }
        }

        return found;
    }

    // "1 of the pattern's 5"; where the solid copied is several, "20 of the 100 solids the pattern's 10 make (10 in each)".
    private static string Of(IReadOnlyCollection<(int n, int s)> idle, int count, int each) =>
        each == 1 ? $"{idle.Count} of the pattern's {count}" : $"{idle.Count} of the {count * each} solids the pattern's {count} make ({each} in each)";

    // How they are counted, said where the numbers don't say it themselves (the review: an item counted from 0 is read
    // beside a copy counted from 1).
    private static string Counting(IReadOnlyList<(int n, int s)> idle, int count, int each) =>
        each == 1 && idle.Count > 0 && idle[0].n == 0 ? "" : " (counting the solid itself as number 1)";

    // Which, as the maker counts them, the solid itself the first: "the last, number 5", "the last 2, numbers 4 and 5",
    // "the first, the solid itself", "numbers 2, 3, 5 and 6", "numbers 201 to 400"; of several solids each, by copy and
    // within it: "in numbers 1 to 10, solids 1 and 10 of each".
    private static string Which(IReadOnlyList<(int n, int s)> idle, int count, int each)
    {
        if (each > 1)
        {
            var groups = idle.GroupBy(p => p.n).Select(g => (Copy: g.Key + 1, Solids: string.Join(",", g.Select(p => p.s))))
                             .GroupBy(g => g.Solids).Select(g => (Copies: g.Select(x => x.Copy).ToList(), Solids: g.Key.Split(',').Select(x => int.Parse(x, System.Globalization.CultureInfo.InvariantCulture) + 1).ToList()))
                             .ToList();
            var said = groups.Take(3).Select(g =>
                $"in number{(g.Copies.Count == 1 ? "" : "s")} {Ranges(g.Copies)}, solid{(g.Solids.Count == 1 ? "" : "s")} {Ranges(g.Solids)}{(g.Copies.Count == 1 ? "" : " of each")}").ToList();
            if (groups.Count > 3)
            {
                said.Add($"and in {groups.Skip(3).Sum(g => g.Copies.Count)} more");
            }

            return string.Join("; ", said);
        }

        var numbers = idle.Select(p => p.n).ToList();
        var m = numbers.Count;
        string Span(int from, int to) => to == from + 1 ? $"numbers {from} and {to}" : $"numbers {from} to {to}";
        if (numbers.SequenceEqual(Enumerable.Range(count - m, m)))
        {
            return m == 1 ? $"the last, number {count}" : $"the last {m}, {Span(count - m + 1, count)}";
        }

        if (numbers.SequenceEqual(Enumerable.Range(0, m)))
        {
            return m == 1 ? "the first, the solid itself" : $"the first {m}, {Span(1, m)}, the solid itself the first";
        }

        return m == 1 ? $"number {numbers[0] + 1}" : $"numbers {Ranges([.. numbers.Select(n => n + 1)])}";
    }

    // Whether every copy lies where the solid is, copy by copy, to the modelling tolerance a point on a face is judged by
    // (Holes.OnFace): each corner of each copy is a corner of the solid or on it. The volumes alone can't tell, as a speck
    // added to a big solid (a 1 mm pin on a metre-square plate) is less than their rounding; this is asked only once the
    // volumes agree, and stops at the first corner off the solid, so a pattern that adds something pays nothing for it.
    private static bool Lands(Part shape, IReadOnlyList<Shape> copies)
    {
        static (long, long, long) Key(Point3D p) => ((long)Math.Round(p.X * 1e6), (long)Math.Round(p.Y * 1e6), (long)Math.Round(p.Z * 1e6));
        var corners = shape.Shape.Vertices().Select(v => Key(v.Center())).ToHashSet();
        foreach (var copy in copies)
        {
            foreach (var vertex in copy.Vertices())
            {
                var at = vertex.Center();
                if (!corners.Contains(Key(at)) && shape.Shape.DistanceTo(at) > Holes.OnFace)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // All the way round, the copies share 360°; less, the first and last copies are the angle apart.
    // All the way round either way (±360°): a share of it; less, the first copy and the last are the angle apart.
    private static double AngleStep(double angle, int count) => count <= 1 ? 0 : Math.Abs(angle) >= 360 ? angle / count : angle / (count - 1);

    /// <summary>A turn of nothing, refused: a negative angle turns the other way (D10), so the range is ±360° but not 0.</summary>
    internal static ErrorValue? NoTurn(double angle) => angle == 0
        ? new ErrorValue("swarf.zero-angle", "The angle can't be 0°: give a positive angle to turn anticlockwise, seen from the axis's tip, or a negative one for the other way.")
        : null;
}
