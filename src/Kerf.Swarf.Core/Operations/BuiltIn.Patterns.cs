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
        Id = "op.mirror", DisplayName = "Mirror", Category = "Patterns", Icon = "split", NameStem = "mirrored", Copies = true,
        Documentation = "A solid mirrored about a plane: YZ (across X), XZ (across Y), XY (across Z), a flat face, so a part mirrors about its own " +
                        "side, or a plane node: one midway between two faces, a sketch's plane, a plane moved along its normal. Joined to the solid " +
                        "by default, so half a part becomes the whole. A surface is mirrored on its own (Result: New solid), its plain side the mirror image of its plain side. " + Normals,
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "mirror", Documentation = "The solid or the surface to mirror (a mesh is taken as its solid).", MeshAsSolid = true, AlsoAccepts = [ValueKind.Surface] },
            PlaneInput("plane", "Plane", "YZ") with
            {
                Documentation = "The plane it's mirrored about: a standard plane (YZ mirrors across X, XZ across Y, XY across Z), moved along its " +
                                "normal if need be (YZ + 20 mm), a plane node, or a flat face picked in the view.",
            },
            .. Combining("mirror"),
        ],
        Output = ValueKind.Any,
        OutputFollows = "shape",
        Chain = Chain.Leads("shape", carriesOn: "shape").OrCarriesOn("target"),
        Evaluate = i =>
        {
            if (i["shape"] is SurfaceValue surface)
            {
                return MirroredSurface(surface, i.Plane("plane"), i.Choice("result"));
            }

            var (shape, plane) = (i.Part("shape"), i.Plane("plane"));
            var mirrored = Kerf.Modeling.Operations.Mirror(shape, plane);
            var result = Combined(i, "mirror", mirrored);
            bool? onto;
            try
            {
                onto = result is PartValue ? OntoItself(shape, mirrored) : false;
            }
            catch (KerfFaulted fault)
            {
                // A check after the mirror was built met a bug in Kerf: the mirror is kept, the check said unknown, as
                // seriously as an error (the owner's ruling of 1 December 2026).
                // OntoItself asks Kerf only once the mirror has the solid's volume and box, which are so known.
                return result with
                {
                    Warnings =
                    [
                        .. result.Warnings,
                        Notice.Unchecked(fault, "The mirror has the solid's volume and box, but whether it fills the solid's own space isn't known: a check on it met a " +
                                                "bug in Kerf. Report Kerf's fault."),
                    ],
                };
            }

            if (onto is null)
            {
                // Kerf left in doubt whether the mirror fills the solid's own space: that it may is said, never decided.
                return result with
                {
                    Warnings =
                    [
                        .. result.Warnings,
                        new Notice(MirrorSame, $"The mirror may be the solid itself: it has the solid's volume and box, and whether it fills the same space as the solid isn't known, " +
                                               "as Kerf's Boolean that finds it failed or gave a warning that leaves it in doubt (Kerf's warning is shown with this node's).")
                        {
                            Try = InWords.Fixed(MirrorSameTry),
                        },
                    ],
                };
            }

            return onto == true
                ? result with
                {
                    // That the mirror is the solid itself is the news; that joining it to itself added nothing follows.
                    Warnings =
                    [
                        .. result.Warnings.Where(w => w.Code != JoinNothing),
                        new Notice(MirrorSame, $"The mirror is the solid itself: the plane, {Planes.Describe(plane)}, cuts it into " +
                                               "two halves that mirror each other, so mirroring changes nothing.")
                        {
                            Try = InWords.Fixed(MirrorSameTry),
                        },
                    ],
                }
                : result;
        },
        // What may be a surface, or is one, is mirrored by a rule of its own, which refuses to join one to anything.
        Export = e => e.Kind("shape") is ValueKind.Part ? Combined(e, "mirror", $"Mirror({e["shape"]}, {e["plane"]})")
            : (e.Literal("result") as ChoiceValue)?.Choice is "join" or "cut" or "intersect"
                ? Combined(e, "mirror", $"Mirror(Surfaces.Solid({e["shape"]}), {e["plane"]})")
                : $"Surfaces.Mirrored({e["shape"]}, {e["plane"]})",
        Rigid = ("shape", i => i.Choice("result") == NewSolid && i.Plane("plane") is var p
            ? RigidTransform.Reflection((p.Origin.X, p.Origin.Y, p.Origin.Z), (p.ZDirection.X, p.ZDirection.Y, p.ZDirection.Z)) : null),
    };

    // A surface mirrored, on its own: it has nothing to join. Kerf mirrors which way each face faces with the face, so what Out
    // is of the mirror is the mirror image of what it was.
    private static Value MirroredSurface(SurfaceValue surface, Frame3D plane, string result)
    {
        if (result != NewSolid)
        {
            return Refusal(Surfaces.NotCombined());
        }

        var made = SurfaceValue.From(surface.Shown.Mirrored(plane).Shells()[0]);
        return Surfaces.OntoItself(made.Shown, surface.Shown) is var (said, instead) ? made with { Warnings = [new Notice(MirrorSame, said) { Try = instead }] } : made;
    }

    /// <summary>The warning of a mirror that lands on the solid it mirrors, so changes nothing.</summary>
    public const string MirrorSame = "swarf.mirror-same";

    private const string MirrorSameTry = "Mirror about the solid's side: pick that face in the view as the plane, or move the plane there " +
                                         "(YZ + 5 mm, for a box 10 mm long centred over the origin). Half a part, mirrored about its edge, becomes the whole.";

    // Whether a mirrored copy fills the same space as the solid: what they share is the whole of both. Null where it has
    // the solid's volume and Kerf's Boolean that would tell fails or is in doubt (Checks.Ask): that it may is then said.
    private static bool? OntoItself(Part shape, Part mirrored)
    {
        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));
        // A copy that fills the same space has the same box: one that doesn't is told without a Boolean. A box Kerf measured
        // from a mesh (C32) may lie outside its solid by its tolerance, so two such boxes may differ by both tolerances and
        // still be one space's: within that, the Boolean below decides, never the boxes.
        var (boxedA, boxedB) = (Boxes.Of(shape), Boxes.Of(mirrored));
        var (a, b) = (boxedA.Box, boxedB.Box);
        var size = Math.Max(1, a.Diagonal);
        var slack = (1e-5 * size) + (Math.Sqrt(3) * (boxedA.Tolerance + boxedB.Tolerance)); // a corner, off on each of its three sides
        bool Near(Point3D p, Point3D q) => (p - q).Magnitude <= slack;
        if (!Same(mirrored.Volume, shape.Volume) || !Near(a.Minimum, b.Minimum) || !Near(a.Maximum, b.Maximum))
        {
            return false;
        }

        var asked = Checks.Ask(shape.Intersect(mirrored), shape.Shape, mirrored.Shape);
        return asked.Sure is { } shared ? Same(shared.Volume, shape.Volume) : null;
    }

    private static Operation PatternLine() => new()
    {
        Id = "op.pattern-line", DisplayName = "Pattern in a line", Category = "Patterns", Icon = "layout-grid", NameStem = "pattern", Copies = true,
        Documentation = "Copies of a solid in a line, the solid itself the first, the Spacing apart along a Direction: X, Y or Z, a straight edge, a " +
                        "flat face's normal, a round face's axis or a sketch's line. Joined to it by default (a row of bosses), or cut from a target " +
                        "(a row of holes in a plate). A pattern of a pattern makes a grid. " + Overlaps + " " + Standing,
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "copy", Documentation = "The solid to copy (a mesh is taken as its solid).", MeshAsSolid = true },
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
                Grips = GripsOf.LineSpacing,
                Documentation = "How far apart the copies are, along the Direction; negative runs the other way.",
            },
            ChoiceOf("spacing-is", "Spacing is", SpacingIs, "between") with
            {
                Tucked = true,
                Documentation = "What the Spacing measures: between one copy and the next, or from the first to the last, as a sketch's pattern's does.",
            },
            MeantToOverlap(),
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
            var whole = i.Choice("spacing-is") == "whole";
            var step = whole ? count > 1 ? spacing / (count - 1) : 0 : spacing;
            var shape = i.Part("shape");
            var places = Enumerable.Range(1, count - 1).Select(n => Placement.Translation(new Vector3D(n * step * d.X, n * step * d.Y, n * step * d.Z))).ToList();
            return Patterned(i, shape, places, [.. places.Select(p => (Shape)(p * shape).Shape)],
                InWords.Fixed("Give a Spacing that moves each copy clear of the last: 0 mm leaves every copy where the solid is."),
                "Check Count, Direction and Spacing against the target: the copies run from the solid itself, the Spacing apart, and each must meet " +
                "the target to do anything to it. Give a smaller Count or Spacing, or make the target bigger.",
                Checks.Spread.Line(i.Axis("direction"), step), overlap => RowApart(overlap, spacing, count, whole));
        },
        Export = e =>
        {
            var whole = (e.Literal("spacing-is") as ChoiceValue)?.Choice == "whole";
            var step = whole ? $"{e["spacing"]} / ({Count(e)} - 1)" : e["spacing"];
            return Combined(e, "pattern", $"Checks.Pattern({e["shape"]}, Enumerable.Range(1, {Count(e)} - 1).Select(n => (Shape)(Placement.Translation(DirectionOf({e["direction"]}) * " +
                                          $"(n * ({step}))) * {e["shape"]}).Shape){Spread(e, $"Checks.Spread.Line({e["direction"]}, {step})")})");
        },
    };

    /// <summary>What a pattern's Spacing measures, in a sketch's patterns' words (SketchNodes.Derived): between one copy and
    /// the next, or from the first to the last.</summary>
    private static ChoiceOption[] SpacingIs => [new("between", "Between copies"), new("whole", "First to last")];

    /// <summary>How copies are spread along a path: over all of it, a Spacing apart, or as many as fit a Spacing apart.</summary>
    private static ChoiceOption[] SpreadAlong => [new("whole", "The whole path"), new("between", "Between copies"), new("fit", "As many as fit")];

    private static Operation PatternPath() => new()
    {
        Id = "op.pattern-path", DisplayName = "Pattern along a path", Category = "Patterns", Icon = "spline", NameStem = "pattern", Copies = true,
        Documentation = "Copies of a solid along a path, the solid itself the first, where it is: each copy is moved by how far the path has gone from " +
                        "its start, measured along its true length. The path is a sketch's (open, or closed into one loop), a helix, or edges picked " +
                        "on a solid that join end to end. Spread over the whole path by default; or a Spacing apart. Each copy keeps the solid's " +
                        "orientation unless it turns with the path. Joined to the solid by default, or cut from a target (holes along a curve).",
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "copy", Documentation = "The solid to copy (a mesh is taken as its solid).", MeshAsSolid = true },
            new Parameter("path", "Path", ValueKind.Curve)
            {
                AlsoAccepts = [ValueKind.Edges, ValueKind.Sketch],
                Documentation = "What the copies follow, from its start: a sketch's open curves, from where its first curve was drawn from, or the " +
                                "boundary of a sketch of one closed shape; a helix, from its foot; or edges picked on a solid, joining end to end, which " +
                                "start at their end nearest the solid copied, whatever order they were picked in. A closed path, a sketch's or edges, " +
                                "starts at its point nearest the solid, so the first copy is the solid where it stands, and runs anticlockwise seen " +
                                "from above (else from +X, else +Y); but a closed Curve from edges given a Start starts there, and goes the way that curve " +
                                "goes. The view's arrow on the path shows where it starts and which way it goes. A " +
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
            MeantToOverlap(),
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
            IReadOnlyList<Placement> places;
            AlongAPath.Run run;
            try
            {
                (run, places) = AlongAPath.Pattern(given, shape, spread == "fit" ? 0 : (int)i.Number("count"), spread, spread == "whole" ? 0 : i.Number("spacing"),
                    ((BooleanValue)i["turn"]).Boolean, ((BooleanValue)i["reverse"]).Boolean);
            }
            catch (Refused refused)
            {
                return ErrorValue.Of(refused) with { Input = "path" };
            }

            var copies = places.Select(p => (Shape)(p * shape).Shape).ToList();
            var made = Patterned(i, shape, places, copies,
                "Give a path that goes somewhere: the copies are moved by how far along it they are, so a path of no length leaves them where the solid is.",
                "Check the Path, Count and Spacing against the target: the copies run from the solid itself, moved as far as the path goes, and each " +
                "must meet the target to do anything to it.", null,
                _ => "Give a bigger Spacing or a smaller Count, or move the solid further from the path, so the copies stand apart.");
            // A start that is a near tie may jump round the path as the solid moves: said, never left to surprise.
            return made is PartValue && run.Doubt is { } doubt
                ? made with
                {
                    Warnings =
                    [
                        .. made.Warnings,
                        new Notice(PathStartUnclear, doubt) { Try = AlongAPath.Settles(run.Closed) },
                    ],
                }
                : made;
        },
        Export = e =>
        {
            var spread = (e.Literal("spacing-is") as ChoiceValue)?.Choice ?? "whole";
            var count = spread == "fit" ? "0" : Count(e);
            var spacing = spread == "whole" ? "0.0" : e["spacing"];
            return Combined(e, "pattern", $"AlongAPath.Copies({e["path"]}, {e["shape"]}, {count}, {Results.String(spread)}, {spacing}, {e["turn"]}, {e["reverse"]}, {e[MeantToOverlapName]})");
        },
    };

    // What a pattern does with copies that run into each other, said in the node's own words (the owner's ruling, 24
    // November 2026: a row or a ring warns, as a path's copies do).
    private const string Overlaps = "Copies that overlap each other are joined where they meet, and said, with how far and a spacing or turn that " +
                                    "stands them apart; Meant to overlap, under More options, says nothing of it (a star of six from one box).";

    // And copies joined to the solid that touch neither it nor each other, which are said.
    private const string Standing = "Joined to the solid, copies that touch neither it nor a copy joined to it are separate solids, and said; as a New " +
                                    "solid they are separate solids, as asked.";

    /// <summary>The warning of a path whose start is a near tie, so may jump round it as the solid moves.</summary>
    public const string PathStartUnclear = "swarf.path-start-unclear";

    /// <summary>The warning of a pattern's copies that overlap each other (<see cref="Checks.Overlap"/>).</summary>
    public const string CopiesOverlap = Checks.CopiesOverlap;

    /// <summary>The switch that says a pattern's copies are meant to overlap, so nothing is said of it.</summary>
    public const string MeantToOverlapName = "overlap";

    // Copies that overlap each other are joined where they meet, which is said unless they are meant to (the owner's
    // ruling, 24 November 2026): one switch, saved in the file, on every pattern, off by default, so the simple case
    // holds no question and a new pattern whose copies run into each other says so. The warning's own button switches
    // it on (the inspector's), as its Try says.
    private static Parameter MeantToOverlap() => new(MeantToOverlapName, "Meant to overlap", ValueKind.Boolean)
    {
        Default = new BooleanValue(false),
        Tucked = true,
        Documentation = "Whether the copies are meant to overlap each other: on, they are joined where they meet and nothing is said of it. " +
                        "Off, copies that overlap are said, naming them and how far they overlap, with a spacing or turn that stands them apart.",
    };

    // The export's spread for a row's or a ring's overlap check, or none where the copies are meant to overlap: a switch
    // given as it is needs no test where the code runs.
    private static string Spread(ExportInputs e, string spread) => e.Literal(MeantToOverlapName) switch
    {
        BooleanValue { Boolean: true } => "",
        BooleanValue => $", {spread}",
        _ => $", {e[MeantToOverlapName]} ? null : {spread}",
    };

    // A figure the maker may type back, rounded to the four places it is shown to, the way that keeps it true: a least
    // up, a most down, so the copies at the figure typed clear just as at the figure found.
    private static double Up(double x) => Math.Ceiling(x * 1e4 - 1e-6) / 1e4;

    private static double Down(double x) => Math.Floor(x * 1e4 + 1e-6) / 1e4;

    // Ways to stand copies apart, as words: the first given ("give a Count of 4"), the last after "or".
    private static string Ways(List<string> ways) =>
        ways.Count == 1 ? ways[0] : $"{string.Join(", ", ways.Take(ways.Count - 1))}, or {ways[^1]}";

    // How to stand a row's copies apart, given a step that does (Checks.Overlap): the Spacing to give, as the node measures
    // it, the copies' own way (a negative Spacing runs back); first to last, a Count that fits too, where the copies at it
    // are checked to clear. The least where the step found for neighbours clears every pair; else the solid's length along
    // the Direction, which always does, given as no more than that.
    internal static string RowApart(Checks.Overlapping overlap, double spacing, int count, bool whole)
    {
        if (overlap.Clear is not { } clear)
        {
            return "Give a bigger Spacing so the copies stand apart.";
        }

        var c = Up(clear.Step);
        var sign = spacing < 0 ? -1 : 1;
        var what = whole ? "Spacing, first to last," : "Spacing";
        var given = whole ? c * (count - 1) : c;
        var said = clear is { Least: true, InDoubt: false }
            ? $"The least {what} that stands them apart is {InWords.Figure(sign * given, Checks.Figure(sign * given), 4, up: sign > 0)} mm"
            : clear.Least
                ? $"A {what} of {InWords.Figure(sign * given, Checks.Figure(sign * given), 4, up: sign > 0)} mm stands them apart (Kerf left some spacings Swarf tried on the way in doubt, so a smaller one may too)"
                : $"A {what} of {InWords.Figure(sign * given, Checks.Figure(sign * given), 4, up: sign > 0)} mm or more stands them apart, as the solid is {InWords.Figure(c, Checks.Figure(c), 4)} mm long along the Direction";
        if (!whole)
        {
            return said + ".";
        }

        var span = Math.Abs(spacing);
        var fits = (int)Math.Floor(span / c + 1e-9) + 1;
        return said + (fits >= 2 && fits < count && clear.Stands(span / (fits - 1), fits) ? $"; or give a Count of {fits} or fewer." : ".");
    }

    // How to stand a ring's copies apart, given a turn between neighbours that does (Checks.Overlap): a Count that fits
    // round the whole circle, or for a part of it an Angle from the Count's turns to a turn short of all the way round (so
    // the last copy doesn't come back round to the first), or 360°, or a Count that fits the Angle given; each only where
    // the copies at it are checked to clear. Moving the solid further from the axis always helps. A turn found about an
    // axis isn't said to be the least: turning isn't sliding, and a solid may clear its copy at a smaller turn than one
    // it overlaps at, so the turn found is one that clears, not the least that does.
    internal static string RingApart(Checks.Overlapping overlap, double angle, int count)
    {
        const string further = "move the solid further from the axis";
        if (overlap.Clear is not { } clear)
        {
            return overlap is { Unsure: true, InDoubt: true }
                ? $"Kerf left a Boolean in doubt while Swarf looked for a turn that stands every pair of copies apart, and no turn is given as one that does: {further}, or give a smaller Count."
                : overlap.Unsure
                ? $"The copies meet copies other than their neighbours, so no turn is given as one that stands them all apart: {further}, or give a smaller Count."
                : $"No turn up to half a turn was found that stands two copies apart as the solid lies: {further}.";
        }

        var c = Up(clear.Step);
        var said = clear.Least
            ? $"A turn of {Checks.Figure(c)}° between copies stands them apart"
            : $"A turn of {Checks.Figure(c)}° or more between copies stands them apart, as the solid spans {Checks.Figure(c)}° round the axis";
        var round = (int)Math.Floor(360 / c + 1e-9);
        var ways = new List<string>();
        var turn = Math.Abs(angle);
        var sign = angle < 0 ? -1 : 1;
        var wrap = "";
        if (turn >= 360)
        {
            if (round >= 2 && round < count && clear.Stands(360.0 / round, round))
            {
                ways.Add($"a Count of {round} or fewer");
            }
        }
        else
        {
            // Only the last copy and the first overlap: the part ring comes back round to within less than a turn of c.
            if (overlap.Pairs.Count == 1 && overlap.Pairs.Single() == (1, count))
            {
                wrap = $"Only the first copy and the last overlap, the other way round, where they are {Checks.Figure(360 - turn)}° apart. ";
            }

            var (least, most) = (Up((count - 1) * c), Down(360 - c));
            var between = least <= most && clear.Stands(least / (count - 1), count) && clear.Stands(most / (count - 1), count);
            var all = count <= round && clear.Stands(360.0 / count, count);
            if (between)
            {
                ways.Add((least == most ? $"an Angle of {Checks.Figure(sign * least)}°" : $"an Angle from {Checks.Figure(sign * least)}° to {Checks.Figure(sign * most)}°") +
                         (all ? $" (or {Checks.Figure(sign * 360)}°, all the way round)" : ""));
            }
            else if (all)
            {
                ways.Add($"an Angle of {Checks.Figure(sign * 360)}°, all the way round");
            }

            if (turn <= most)
            {
                var fit = (int)Math.Floor(turn / c + 1e-9) + 1;
                if (fit >= 2 && fit < count && clear.Stands(turn / (fit - 1), fit))
                {
                    ways.Add($"a Count of {fit} or fewer");
                }
            }
            else if (!all && round >= 2 && clear.Stands(360.0 / round, round))
            {
                ways.Add($"a Count of {round} or fewer with an Angle of {Checks.Figure(sign * 360)}°");
            }
        }

        if (ways.Count > 0)
        {
            ways[0] = "give " + ways[0];
        }

        ways.Add(further);
        return $"{wrap}{said}: {Ways(ways)}.";
    }

    private static Operation PatternCircle() => new()
    {
        Id = "op.pattern-circle", DisplayName = "Pattern round a circle", Category = "Patterns", Icon = "orbit", NameStem = "pattern", Copies = true,
        Documentation = "Copies of a solid turned about an axis, the solid itself the first, spread over the angle (360° all the way round): " +
                        "joined to it by default, or cut from a target (a bolt circle). The axis is X, Y or Z through the origin, an axis node, a " +
                        "straight edge, or a round face's axis (a ring of holes round a boss). " + Turning + " " + Overlaps + " " + Standing,
        Parameters =
        [
            Solid("shape", "Shape") with { Verb = "copy", Documentation = "The solid to copy (a mesh is taken as its solid).", MeshAsSolid = true },
            Count(6),
            AxisInput("axis", "Axis", "Z") with
            {
                Documentation = "The axis the copies turn about: X, Y or Z through the origin, an axis node, a straight edge, or a round face.",
            },
            new Parameter("angle", "Angle", ValueKind.Number)
            {
                Dimension = Dimension.Angle, Default = new NumberValue(360, Dimension.Angle), Minimum = -360, Maximum = 360,
                Grips = i => GripsOf.TurnAbout(i, "shape"),
                Documentation = "How far round the copies go: all the way (360°), or from the first copy to the last; positive is anticlockwise, " +
                                "seen from the axis's tip, negative the other way.",
            },
            MeantToOverlap(),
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
            var angle = i.Number("angle");
            var step = AngleStep(angle, count);
            var shape = i.Part("shape");
            var axis = i.Axis("axis");
            // The copies as they always were; their places, the same turns, only to tell where each is (Missed).
            var copies = Enumerable.Range(1, count - 1).Select(n => (Shape)shape.Rotated(axis, Angle.FromDegrees(n * step)).Shape).ToList();
            var places = Enumerable.Range(1, count - 1).Select(n => (Placement)Placement.Rotation(axis, Angle.FromDegrees(n * step))).ToList();
            return Patterned(i, shape, places, copies,
                "Turn it about an axis away from the solid's middle: a round part turned about its own axis stays where it is. " +
                "Move the solid off the axis first, or choose another Axis.",
                "Check Count, Angle and Axis against the target: the copies turn from the solid itself about the Axis, and each must meet the " +
                "target to do anything to it. Move the solid nearer the Axis, give a smaller Angle, or make the target bigger.",
                Checks.Spread.Ring(axis, step, count, Math.Abs(angle) >= 360), overlap => RingApart(overlap, angle, count));
        },
        Export = e =>
        {
            // 360° all the way round: the step is a share of it; less, the first copy and the last are the angle apart.
            var round = e.Literal("angle") is NumberValue { Number: 360 or -360 };
            var step = e.Literal("angle") is NumberValue { Number: 360 or -360 } n ? $"{NumberValue.Format(n.Number)}.0 / {e["count"]}" : $"{e["angle"]} / ({e["count"]} - 1)";
            return Combined(e, "pattern", $"Checks.Pattern({e["shape"]}, Enumerable.Range(1, {Count(e)} - 1).Select(n => (Shape){e["shape"]}.Rotated({e["axis"]}, Angle.FromDegrees(n * {step})).Shape)" +
                                          $"{Spread(e, $"Checks.Spread.Ring({e["axis"]}, {step}, {Count(e)}, {(round ? "true" : "false")})")})");
        },
    };

    // A pattern's count in C#: a literal as it is, checked by the export; anything else checked where the code runs, as the
    // node checks it (whole, 1 to 1000), never rounded in silence.
    private static string Count(ExportInputs e) => e.Literal("count") is NumberValue ? $"(int){e["count"]}" : $"Checks.PatternCount({e["count"]})";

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
        Checks.NotWhole(i.Number(name)) is { } said ? new ErrorValue("swarf.whole-number", said) { Try = Checks.WholeTry } : null;

    // The pattern, combined as the node says, and said where it adds nothing (wrong must be loud): a count of 1 is the
    // solid alone, and copies that all land on it (a round part turned about its own axis) add nothing. Either result is
    // given as it is, since a count driven by a number may be 1 on purpose, but never in silence. A Boolean that fails
    // here proves nothing, so says nothing, as Mirror's check.
    // Each copy's place (the solid itself is the first, where it is) is given beside the copy, so where a copy lies can be
    // told by moving points and boxes, not shapes (Missed).
    // Copies that overlap each other are said unless Meant to overlap is on, in every Result (as a New solid too, the copies
    // are joined to each other where they meet, so one solid where separate ones may have been meant), with how far where
    // the spread is known (a row's, a ring's) and what stands them apart (apart, given a step that does, checked).
    private static Value Patterned(Inputs i, Part shape, IReadOnlyList<Placement> places, IReadOnlyList<Shape> list, string same, string fit,
                                   Checks.Spread? spread, Func<Checks.Overlapping, string> apart)
    {
        var joined = shape.Add(list); // adding nothing (a count of 1) gives the shape itself
        var result = Combined(i, "pattern", joined);
        if (result is not PartValue part)
        {
            return result;
        }

        // Where each copy went, so what the shape holds (its threads) goes to each copy by the evaluator's one rule.
        result = part with { Copies = [.. places.Select(RigidTransform.Of)] };

        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(b));
        // The checks below are made after the pattern is built: one that meets a bug in Kerf keeps the pattern and says what
        // isn't known, as seriously as an error (Notice.Unchecked; the owner's ruling of 1 December 2026), never as clear.
        Notice? warning;
        try
        {
            warning = list.Count == 0
                ? new Notice(PatternOne, Checks.PatternOneSaid) { Try = Checks.PatternOneTry }
                : joined.TryGetValue(out var all) && Same(all.Volume, shape.Volume) && Lands(shape, list)
                    ? new Notice(PatternSame, Checks.PatternSameSaid) { Try = same }
                    : null;
        }
        catch (KerfFaulted fault)
        {
            // The joined volume, the solid's own, is known before the check that met the fault.
            warning = Notice.Unchecked(fault, "This pattern adds nothing to the solid's volume, but whether its copies all land on the solid itself isn't known: " +
                                              "a check on it met a bug in Kerf. Report Kerf's fault.");
        }
        if (warning is not null)
        {
            // That the pattern adds nothing to the solid is the news; that joining it to the solid added nothing follows.
            return result with { Warnings = [.. result.Warnings.Where(w => w.Code != JoinNothing), warning] };
        }

        // Copies that run into each other are joined where they meet, and said (the owner's ruling, 24 November 2026), unless
        // they are meant to.
        var meant = i[MeantToOverlapName] is BooleanValue { Boolean: true };
        List<Notice> said;
        try
        {
            said = !meant && joined.TryGetValue(out var whole) && Checks.Overlap(shape, list, whole, spread) is { } overlap
                ? [new Notice(CopiesOverlap, overlap.Said)
                {
                    Try = $"{apart(overlap)} If they're meant to overlap, switch on Meant to overlap (under More options), which says nothing of it.",
                }]
                : [];
        }
        catch (KerfFaulted fault)
        {
            // Checks.Overlap asks Kerf's Booleans only once the joined volume has shown less than the copies' together: so
            // that they overlap is known, and only which do, and what stands them apart, is left open by the fault. A shape
            // of several solids may have its own pieces overlap, which the volume can't tell from the copies.
            said =
            [
                Notice.Unchecked(fault, (shape.Solids().Count == 1
                    ? "This pattern's copies overlap each other: their joined volume is less than theirs together. "
                    : "This pattern's copies, or the solid's own pieces, overlap: the joined volume is less than theirs together. ") +
                    "Which of them do, and what stands them apart, isn't known: a check on it met a bug in Kerf. Report Kerf's fault."),
            ];
        }

        try
        {
            said.AddRange(Missed(i, shape, places, list, (PartValue)result, fit));
        }
        catch (KerfFaulted fault)
        {
            said.Add(Notice.Unchecked(fault, "pattern", "whether every copy met the target"));
        }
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
    private static List<Notice> Missed(Inputs i, Part shape, IReadOnlyList<Placement> places, IReadOnlyList<Shape> copies, PartValue result, string fit)
    {
        var choice = i.Choice("result");
        if (choice == NewSolid)
        {
            return [];
        }

        var target = i.Part("target");
        var own = ReferenceEquals(target, shape) || target.Shape.IsSame(shape.Shape);
        if (own && choice != "join" || result.Warnings.Any(w => w.Code is CutNothing or JoinNothing or IntersectNothing or JoinApart))
        {
            return [];
        }

        var count = copies.Count + 1;
        var solids = shape.Solids().ToList();
        var each = solids.Count;
        var pieces = new Dictionary<int, IReadOnlyList<Shape>>();
        Shape Piece(int n, int s) => n == 0 ? solids[s] : (pieces.TryGetValue(n, out var got) ? got : pieces[n] = [.. copies[n - 1].Solids()])[s];
        Point3D Moved(int n, Point3D p) => n == 0 ? p : places[n - 1].Frame is var f ? f.Origin + f.XDirection * p.X + f.YDirection * p.Y + f.ZDirection * p.Z : p;
        var boxes = solids.Select(s => Boxes.Of(s).Box).ToList();
        var box = Boxes.Of(target).Box;
        BoundingBox BoxOf(int n, int s)
        {
            var (a, b) = (boxes[s].Minimum, boxes[s].Maximum);
            return BoundingBox.Of([.. from x in new[] { a.X, b.X } from y in new[] { a.Y, b.Y } from z in new[] { a.Z, b.Z } select Moved(n, new Point3D(x, y, z))]);
        }

        var all = (from n in Enumerable.Range(0, count) from s in Enumerable.Range(0, each) select (n, s)).ToList();
        if (own)
        {
            // Joined to the solid it copies (a new pattern's default): copies that stand apart from it leave several solids
            // where one was meant, which said nothing (the roadmap's known faults, 21 November 2026). Asked only where the
            // result has more solids than the solid copied had, so a row whose copies meet pays nothing for it.
            // Copies that meet the solid only along an edge or at a point aren't joined to it either (a Boolean joins solids
            // that share a face or more): said so, as "doesn't touch" would be untrue of them.
            return result.Part.Solids().Count > each && StandApart(result.Part, all, Piece, BoxOf) is { Count: > 0 } standing
                ? [new Notice(JoinApart, $"{Of([.. standing.Select(f => f.Piece)], count, each)} " +
                                         (standing.All(f => f.Touches == true) ? $"{(standing.Count == 1 ? "meets" : "meet")} the solid itself or a copy joined to it only along an edge or at a point, which doesn't join them"
                                          : standing.Any(f => f.Touches != false) ? $"{(standing.Count == 1 ? "doesn't" : "don't")} touch the solid itself or a copy joined to it, or meet it only along an edge or at a point"
                                          : $"{(standing.Count == 1 ? "doesn't" : "don't")} touch the solid itself or a copy joined to it") +
                                         $"{Counting([.. standing.Select(f => f.Piece)], count, each)}: {Which([.. standing.Select(f => f.Piece)], count, each)}, so the result is " +
                                         $"{result.Part.Solids().Count} separate solids.")
                {
                    Try = "If they should be one solid, bring the copies closer (a smaller Spacing, or Angle, or the solid nearer the axis) so each meets the " +
                          "next; to join them to another solid (bosses on a plate), choose it as the Target. If separate solids are meant, choose New solid " +
                          "for Result, which says nothing of it.",
                }]
                : [];
        }

        // Apart by the boxes or by Kerf's proved distance; where Kerf can't prove it, the caller's exact test decides
        // (a cut's what it shares with the target, a join's which solid of the result holds the copy).
        bool Apart(int n, int s, Func<bool> unsure) => BoxOf(n, s).Disjoint(box, Holes.OnFace) || !Checks.Near(Piece(n, s), target.Shape, Holes.OnFace, _ => !unsure());
        var found = new List<Notice>();
        if (choice is "cut" or "intersect")
        {
            var centres = solids.Select(s => s.Center()).ToList();
            var held = solids.Select((s, k) => Checks.Decided(q => s.IsInside(q), centres[k])).ToList();
            // Copies whose Boolean with the target Kerf left in doubt (Checks.Ask): taken as meeting it, and said to be unsure.
            var doubted = new List<(int n, int s)>();
            bool Meets((int n, int s) p)
            {
                if (held[p.s] && Checks.Decided(q => target.IsInside(q), Moved(p.n, centres[p.s])))
                {
                    return true;
                }

                // Touching or crossing, its centre outside, or Kerf unsure whether it reaches: what it shares with the
                // target says.
                bool? shares = null;
                var doubt = false;
                bool Shares()
                {
                    if (shares is { } known)
                    {
                        return known;
                    }

                    var piece = Piece(p.n, p.s);
                    var asked = Checks.Ask(target.Intersect(piece), target.Shape, piece);
                    doubt = asked.Doubtful;
                    shares = asked.Sure is not { } shared || shared.Volume > 1e-9 * Math.Max(1, piece.Volume);
                    return shares.Value;
                }

                var meets = !Apart(p.n, p.s, () => !Shares()) && Shares();
                if (doubt)
                {
                    doubted.Add(p);
                }

                return meets;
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

            if (doubted.Count > 0)
            {
                var one = doubted.Count == 1;
                found.Add(new Notice(choice == "cut" ? CutMissed : IntersectMissed,
                    $"{Of(doubted, count, each)} may {(choice == "cut" ? "cut nothing" : "share nothing with the target")}{Counting(doubted, count, each)}: " +
                    $"{Which(doubted, count, each)}. Whether {(one ? "it reaches" : "they reach")} the target isn't known, as Kerf's Boolean that finds it failed or gave a " +
                    "warning that leaves it in doubt (Kerf's warning is shown with this node's).") { Try = fit });
            }

            // Pins that went through a plate, which is then made thicker, stop inside it and cut blind holes up from below
            // (the roadmap's known faults, 21 November 2026): said, with the way to each meaning. Only of copies that meet the
            // target, each judged on the line up through its own middle, so it costs three points' classification a copy.
            var blind = choice == "cut"
                ? all.Where(p => held[p.s] && !idle.Contains(p) && FromBelow(target, BoxOf(p.n, p.s), Moved(p.n, centres[p.s]))).ToList()
                : [];
            if (blind.Count > 0)
            {
                found.Add(new Notice(CutBlind, blind.Count == all.Count
                    ? $"Every one of {(each == 1 ? $"the pattern's {count}" : $"the {count * each} solids the pattern's {count} make")} stops inside the target, " +
                      "cutting a blind hole up from its underside, not through it."
                    : $"{Of(blind, count, each)} {(blind.Count == 1 ? "stops" : "stop")} inside the target{Counting(blind, count, each)}: {Which(blind, count, each)}, " +
                      $"cutting {(blind.Count == 1 ? "a blind hole" : "blind holes")} up from its underside, not through it.")
                {
                    Try = BlindTry("the solid copied"),
                });
            }

            return found;
        }

        var after = result.Part;
        if (after.Solids().Count > target.Solids().Count)
        {
            // Where Kerf can't prove a copy apart, the result says: apart if no solid of the result holds both it and the
            // target, found as StandApart finds a piece's solid.
            var made = after.Solids().ToList();
            var holders = target.Solids().Select(t => Holder(made, Boxes.Of(t).Box, t)).ToHashSet();
            var apart = all.Where(p => Apart(p.n, p.s, () => !holders.Contains(Holder(made, BoxOf(p.n, p.s), Piece(p.n, p.s))))).ToList();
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
            // Each copy's join with the target only answers whether it adds anything (Checks.Ask): where Kerf leaves that in
            // doubt, the copy may add nothing, and is said so, never passed over.
            var asked = all.Where(p => BoxOf(p.n, p.s).Within(box, Holes.OnFace))
                .Select(p => (Piece: p, Asked: Checks.Ask(target.Add(Piece(p.n, p.s)), target.Shape, Piece(p.n, p.s)))).ToList();
            var inside = asked.Where(a => a.Asked.Sure is { } with && Same(with.Volume, target.Volume)).Select(a => a.Piece).ToList();
            var unsure = asked.Where(a => a.Asked.Doubtful).Select(a => a.Piece).ToList();
            if (inside.Count > 0)
            {
                found.Add(new Notice(JoinNothing, $"{Of(inside, count, each)} add{(inside.Count == 1 ? "s" : "")} nothing{Counting(inside, count, each)}: " +
                                                  $"{Which(inside, count, each)}, wholly inside the target.")
                {
                    Try = fit,
                });
            }

            if (unsure.Count > 0)
            {
                found.Add(new Notice(JoinMayAddNothing, $"{Of(unsure, count, each)} may add nothing{Counting(unsure, count, each)}: {Which(unsure, count, each)}: whether " +
                                                  $"{(unsure.Count == 1 ? "it lies" : "they lie")} wholly inside the target isn't known, as the join Kerf uses to tell failed or gave a " +
                                                  "warning that leaves it in doubt (Kerf's warning is shown with this node's).")
                {
                    Try = fit,
                });
            }
        }

        return found;
    }

    // Which solids of which copies ended up in a solid of the result that holds none of the solid copied: each piece is
    // found in the result's solid whose box holds its box, and, where several boxes do, the one it touches.
    private static List<((int n, int s) Piece, bool? Touches)> StandApart(Part result, List<(int n, int s)> all, Func<int, int, Shape> piece, Func<int, int, BoundingBox> boxOf)
    {
        var made = result.Solids().ToList();
        var homes = all.ToDictionary(p => p, p => Holder(made, boxOf(p.n, p.s), piece(p.n, p.s)));
        var with = all.Where(p => p.n == 0).Select(p => homes[p]).ToHashSet();
        // Each apart, and whether it meets what holds the solid at all (along an edge or at a point): null where Kerf can't
        // prove whether it does, said as "doesn't touch it, or meets it only along an edge or at a point".
        bool? Touches(Shape p)
        {
            var unsure = false;
            return with.Any(r => Checks.Near(made[r], p, Holes.OnFace, _ =>
            {
                unsure = true;
                return false;
            })) ? true : unsure ? null : false;
        }

        return [.. all.Where(p => !with.Contains(homes[p])).Select(p => (p, Touches(piece(p.n, p.s))))];
    }

    // Which solid of a result holds a piece: the one whose box holds its box, and, where several or none do, the nearest by
    // Kerf's figure (an order, not a check, so a figure it couldn't prove still orders them).
    private static int Holder(List<Kerf.Topology.Solid> made, BoundingBox box, Shape piece)
    {
        var holding = Enumerable.Range(0, made.Count).Where(r => box.Within(Boxes.Of(made[r]).Box, Holes.OnFace)).ToList();
        return holding.Count == 1 ? holding[0]
            : (holding.Count == 0 ? Enumerable.Range(0, made.Count) : holding).OrderBy(r => Checks.Measured(made[r], piece).Found).First();
    }

    /// <summary>The warning of some of a pattern's count, cut from its target, that stop inside it having come up through its
    /// underside: blind holes from below, where holes through were likely meant (pins that went through a plate since made
    /// thicker). A Cut node's tool is cut where the maker put it, and says nothing of it (the review: an open-bottomed
    /// enclosure, a magnet's recess and a slot across an underside are cut so on purpose).</summary>
    public const string CutBlind = "swarf.cut-blind";

    // Whether a tool cuts a blind hole up from the target's underside: on the line up through the tool's middle, just under
    // the tool is outside the target, its top lies in the target, and just over its top is still in it. A pocket cut down
    // from the top, a tool buried wholly inside and a hole through all say nothing.
    internal static bool FromBelow(Part target, BoundingBox tool, Point3D middle)
    {
        const double hair = 1e-3;
        return !Checks.Decided(q => target.IsInside(q), new Point3D(middle.X, middle.Y, tool.Minimum.Z - hair)) &&
               Checks.Decided(q => target.IsInside(q), new Point3D(middle.X, middle.Y, tool.Maximum.Z - hair)) &&
               Checks.Decided(q => target.IsInside(q), new Point3D(middle.X, middle.Y, tool.Maximum.Z + hair));
    }

    // What to do about a pattern's blind holes from below, either way they were meant; each way is silent.
    internal static string BlindTry(string tool) =>
        $"If they should go through, make {tool} taller than the target, or make the holes with a Hole on the target's top face, Extent " +
        "Through, which goes through however thick the target grows. If pockets in the underside are meant, choose New solid for the " +
        "pattern's Result and cut it from the target with a Cut after it, or make them with a Hole on the underside, Extent To a depth: " +
        "either says nothing of it.";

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
    private static bool Lands(Part shape, IReadOnlyList<Shape> copies) => Checks.Lands(shape, copies);

    // All the way round, the copies share 360°; less, the first and last copies are the angle apart.
    // All the way round either way (±360°): a share of it; less, the first copy and the last are the angle apart.
    private static double AngleStep(double angle, int count) => count <= 1 ? 0 : Math.Abs(angle) >= 360 ? angle / count : angle / (count - 1);

    /// <summary>A turn of nothing, refused: a negative angle turns the other way (D10), so the range is ±360° but not 0.</summary>
    internal static ErrorValue? NoTurn(double angle) => angle == 0
        ? new ErrorValue("swarf.zero-angle", "The angle can't be 0°: give a positive angle to turn anticlockwise, seen from the axis's tip, or a negative one for the other way.")
        : null;
}
