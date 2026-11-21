// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever a sketch has a model edge: so the app and the exported code name a line's ends and
// follow the model edges by the very same code, not two copies that could drift apart. It uses only Kerf and System, with
// names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Sketching;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// How a sketch follows its model edges when the model under it changes (D11 and C20, as the directing session decided on
/// 21 November 2026, replacing the start corrected kind by kind and the check against the snapshot). Kerf's solve chooses
/// between a sketch's several answers by where it starts, and keeps the side of every signed relation as it is there. The
/// sketch is stored as it was last drawn, with where each model edge then was (the snapshot), and an edge can since have
/// moved a long way. So the sketch is not solved in one jump: <b>it follows its model edges step by step, as it follows a
/// drag</b> (<see cref="Follow"/>). Each model edge goes from its place in the snapshot to its place now along a straight,
/// steady path (a line: its middle in a straight line, its direction turning the short way, its length changing evenly; a
/// circle or an arc: its centre in a straight line, its radius evenly, an arc's ends turning the short way about it), in
/// steps small enough that nothing can pass anything else unseen, and the sketch is solved at each step from the step
/// before. The answer at the last step is the sketch. One mechanism for every kind of relation: nothing is corrected kind
/// by kind, and a relation's side is checked against nothing but the step before.
/// </summary>
public static class SketchFollow
{
    // <exported>
    /// <summary>Where a model edge was when the sketch was last drawn, in the sketch's own coordinates: a line's start and
    /// end; a circle's centre and radius; an arc's centre, start and end. Nothing stored is all null: nothing is followed.</summary>
    public sealed record Was(string Id, Point2D? Start = null, Point2D? End = null, Point2D? Center = null, double? Radius = null);

    /// <summary>Something the sketch met as it followed its model edges, which must be said (a warning in the app, an
    /// exception in exported code): its code, its words, the geometry it concerns, and Kerf's own words where it has them.</summary>
    public sealed record Trouble(string Code, string Words, string[] Geometry, string? Detail = null);

    /// <summary>A sketch solved by following its model edges: the solve at the last step (or Kerf's failure), what was met on
    /// the way, how many solves it took, and Kerf's warnings from the first step (a dimension's new value, before any edge
    /// moved), which are Kerf's to say as for any sketch.</summary>
    public sealed record Followed(Kerf.Result<SketchSolution> Solved, Trouble[] Troubles, int Solves, SketchIssue[] First);

    /// <summary>The codes of what following can meet (D17).</summary>
    public const string Flipped = "swarf.sketch-follow-flipped", Jumped = "swarf.sketch-follow-jumped",
                        SideChanged = "swarf.sketch-side-changed", NotFollowed = "swarf.sketch-not-followed";

    /// <summary>How far a model edge may be from where the snapshot has it and count as not moved, in millimetres: places
    /// are stored to the thousandth of a millimetre, so one stored is up to half that from where it was.</summary>
    public const double Unmoved = 1e-3;

    /// <summary>The smallest length the steps are made for, in millimetres: a sketch's smallest length below this is taken
    /// as this, so that a hair of a line can't make following take for ever.</summary>
    public const double Floor = 0.1;

    /// <summary>The most solves following may take: past this it stops where it has got to, solves the rest in one go, and
    /// says so.</summary>
    public const int MostSolves = 4096;

    // The smallest step, as a part of the whole way: a step this small that still fails or turns over is not halved again.
    private const double Least = 1.0 / (1 << 24);

    // Where a line's direction has turned by more than this (a cosine, 45°), the edge says its ends may have changed places.
    private const double Far = 0.70710678118654752;

    // Where the cosine of a line's turn is within this of nothing, it has turned exactly a quarter: its ends can't be told.
    private const double Quarter = 1e-9;

    // How far from a line a point must be to be on a side of it: within this, it is on the line and has no side to keep.
    private const double OnTheLine = 1e-6;

    /// <summary>
    /// A line seen in a sketch as a model edge, its ends named by direction: where its place is stored, start is the end
    /// that keeps the line's direction within a quarter turn of the stored direction, so a slide of any length swaps
    /// nothing. Where it has turned by more than 45°, TurnedFar says so: a turn of 30° can't be told from one of 150° the
    /// other way, so its ends may have changed places. Where it has turned exactly a quarter, or nothing is stored, the
    /// geometry's rule decides: start is the end with the smaller x, or, where the two differ in x by no more than the
    /// tolerance, the smaller y; Unclear says the stored place couldn't decide.
    /// </summary>
    public static (Point2D Start, Point2D End, bool Unclear, bool TurnedFar) Ends(Point2D a, Point2D b, Was? was)
    {
        var unclear = false;
        if (was is { Start: { } s0, End: { } e0 } && Apart(a, b) > 0 && Apart(s0, e0) > 0)
        {
            var cos = ((b.X - a.X) * (e0.X - s0.X) + (b.Y - a.Y) * (e0.Y - s0.Y)) / (Apart(a, b) * Apart(s0, e0));
            if (System.Math.Abs(cos) > Quarter)
            {
                return cos > 0 ? (a, b, false, cos < Far) : (b, a, false, -cos < Far);
            }

            unclear = true;
        }

        var backwards = System.Math.Abs(a.X - b.X) <= ConstrainedSketch.Tolerance ? a.Y > b.Y : a.X > b.X;
        return backwards ? (b, a, unclear, false) : (a, b, unclear, false);
    }

    /// <summary>
    /// The sketch solved by following its model edges from where <paramref name="was"/> has them to where
    /// <paramref name="sketch"/> has them now (its model edges are its reference geometry, there; its drawn geometry is
    /// where it was last drawn). Where no model edge has moved (by more than <see cref="Unmoved"/>) or none has a place
    /// stored, one solve, exactly as a sketch with no model edge has.
    /// <para>
    /// Otherwise: first the sketch is solved with its model edges where they were, with the dimensions' values as they are
    /// now (what a sketch whose parameter changed does); then each model edge goes along its path in steps. A step moves no
    /// point of any model edge by more than a quarter of the sketch's smallest length (its smallest driving distance,
    /// radius or diameter's half, or drawn or model line's length or circle's radius, more than nothing, and no less than
    /// <see cref="Floor"/>); it is halved, and tried again from the step before, where its solve fails, where Kerf reports
    /// a flip (<c>sketching.flipped</c>), or where a point of the drawing moves more than twice as far as any point of a
    /// model edge did and more than that quarter; after a step that held, the next may be twice as long. A step that still
    /// fails or flips at the smallest size (<see cref="Least"/> of the way) ends following, or is taken and said. A signed
    /// relation (a point's distance from a line, a horizontal or vertical distance, an angle; driving or driven) whose side
    /// differs from the step before is said: Kerf keeps a driving one's side, so this is a measurement that something went
    /// across. Past <see cref="MostSolves"/> solves, or where a step fails at the smallest size, the rest of the way is
    /// solved in one go from where it got to, and said. All of it is the same arithmetic on every machine: + − × ÷ and √
    /// on the numbers, in a fixed order, so the same file gives the same answer everywhere and in the export.
    /// </para>
    /// </summary>
    public static Followed Follow(ConstrainedSketch sketch, System.Collections.Generic.IReadOnlyList<Was> was)
    {
        var troubles = new System.Collections.Generic.List<Trouble>();
        var paths = new System.Collections.Generic.List<Path>();
        foreach (var entity in sketch.Entities)
        {
            if (!entity.IsReference || Find(was, entity.Id) is not { } then)
            {
                continue;
            }

            if (Of(entity, then) is { } path)
            {
                if (path.Moved)
                {
                    paths.Add(path);
                }
            }
            else
            {
                troubles.Add(new Trouble(NotFollowed, $"{entity.Id} is a {Kind(entity)} now, and was {(then.Center is null ? "a line" : then.Radius is not null && then.Start is null ? "a circle" : "an arc")} " +
                    "when the sketch was last drawn, so the sketch couldn't follow it there: it was solved with it where it is now, in one go, and may have " +
                    "taken another of its answers", [entity.Id]));
            }
        }

        if (paths.Count == 0)
        {
            return new Followed(sketch.Solve(), [.. troubles], 1, []);
        }

        var quarter = Smallest(sketch, paths) / 4;
        var solves = 0;

        // The first step: the model edges where they were, the values as they are. Where it fails (a value that doesn't fit
        // the model as it was), following starts from the drawing as stored.
        var state = Placed(sketch, sketch, paths, 0);
        var first = state.Solve();
        solves++;
        SketchIssue[] firstIssues = [];
        if (first.TryGetValue(out var begun))
        {
            state = begun.Sketch;
            firstIssues = [.. System.Linq.Enumerable.Where(begun.Issues, i => i.Severity == Kerf.Severity.Warning && i.Code == SketchCodes.Flipped)];
        }

        var sides = Sides(state);
        var t = 0.0;
        var step = 1.0;
        Kerf.Result<SketchSolution>? last = null;
        string? stopped = null;
        var bound = false;
        while (t < 1)
        {
            var h = System.Math.Min(step, 1 - t);
            while (h > Least && Moves(paths, t, t + h) > quarter)
            {
                h /= 2;
            }

            if (solves >= MostSolves)
            {
                stopped = $"it would have taken more than {MostSolves} solves to follow them all the way, and it had got {Percent(t)} of the way";
                bound = true;
                break;
            }

            var next = t + h >= 1 - Least / 2 ? 1.0 : t + h;
            var trial = Placed(sketch, state, paths, next);
            var solved = trial.Solve();
            solves++;
            var edgeMove = Moves(paths, t, next);
            var ok = solved.TryGetValue(out var solution);
            var flip = ok && System.Linq.Enumerable.Any(solution!.Issues, i => i.Code == SketchCodes.Flipped);
            var (drawnMove, movers) = ok ? DrawnMoves(state, solution!.Sketch) : (0.0, []);
            var jump = ok && drawnMove > System.Math.Max(2 * edgeMove, quarter);
            if (!ok || flip || jump)
            {
                if (h > Least)
                {
                    step = h / 2;
                    continue;
                }

                if (!ok)
                {
                    stopped = $"it had no answer {Percent(t)} of the way there";
                    break;
                }

                // Taken: at the smallest step it still turns over, or still jumps, so it does so here. Said, once for each
                // geometry.
                if (flip)
                {
                    var issue = System.Linq.Enumerable.First(solution!.Issues, i => i.Code == SketchCodes.Flipped);
                    var turned = Drawn(trial, issue.Ids);
                    Once(troubles, new Trouble(Flipped, $"{Listed(turned)} turned over {Percent(t)} of the way as the sketch followed its model edges to where " +
                        $"they are now, so where {(turned.Length == 1 ? "it is" : "they are")} now isn't the way round {(turned.Length == 1 ? "it was" : "they were")} drawn",
                        turned) { Detail = issue.Message });
                }

                if (jump)
                {
                    Once(troubles, new Trouble(Jumped, $"{Listed(movers)} jumped {Percent(t)} of the way as the sketch followed its model edges to where they are " +
                        $"now: there {(movers.Length == 1 ? "it" : "they")} could be in two places at once, and where {(movers.Length == 1 ? "it is" : "they are")} now " +
                        "may be the other one", movers));
                }
            }

            last = solved;
            state = solution!.Sketch;
            t = next;
            step = h * 2;
            foreach (var crossed in Crossed(state, sides))
            {
                Once(troubles, crossed);
            }
        }

        if (stopped is not null)
        {
            // The rest of the way in one go, from where it got to: the answer there, if there is one, said as one that may
            // not be the one followed to.
            last = Placed(sketch, state, paths, 1).Solve();
            solves++;
            if (last.Value.TryGetValue(out var jumped))
            {
                foreach (var crossed in Crossed(jumped.Sketch, sides))
                {
                    Once(troubles, crossed);
                }
            }
            else if (!bound)
            {
                // No answer on the way, and none where the model edges now are: the sketch doesn't solve against the model as
                // it now is, which is Kerf's error to say, as for any sketch.
                return new Followed(last.Value, [.. troubles], solves, firstIssues);
            }

            troubles.Add(new Trouble(NotFollowed, $"The sketch couldn't follow its model edges all the way from where they were when it was last drawn to " +
                $"where they are now: {stopped}. {(last.Value.TryGetValue(out _) ? "It was solved from there in one go, so it may have taken another of its answers" : "From there it has no answer")}",
                [.. System.Linq.Enumerable.Select(paths, p => p.Id)]));
        }

        return new Followed(last!.Value, [.. troubles], solves, firstIssues);
    }

    /// <summary>
    /// The exported code's solve of a sketch with model edges (C9): <see cref="Follow"/>, as the app follows them. Whatever
    /// following meets that the app says (a flip, a jump, a side changed, following not finished) throws, naming the
    /// geometry, since exported code has no warnings to show; a solve that fails throws as any exported solve does.
    /// </summary>
    public static SketchSolution Solve(ConstrainedSketch sketch, Was[] was)
    {
        var followed = Follow(sketch, was);
        return followed.Troubles.Length == 0 ? followed.Solved.Value
            : throw new System.InvalidOperationException(string.Join(" ", System.Linq.Enumerable.Select(followed.Troubles, f => $"{f.Words} ({f.Code}).")));
    }

    // ----- A model edge's path, from where it was to where it is

    // A model edge's path: its shape, and its numbers then (A0, B0, C0, R0) and now (A1, B1, C1, R1). A line's ends are A and
    // B; a circle's centre is C; an arc's centre is C and its ends A and B. Now is the entity as the sketch has it, exactly.
    private sealed record Path(string Id, SketchEntity Now, string Shape, Point2D A0, Point2D B0, Point2D C0, double R0, Point2D A1, Point2D B1, Point2D C1, double R1)
    {
        public bool Moved => Apart(A0, A1) > Unmoved || Apart(B0, B1) > Unmoved || Apart(C0, C1) > Unmoved || System.Math.Abs(R0 - R1) > Unmoved;
    }

    private static Was? Find(System.Collections.Generic.IReadOnlyList<Was> was, string id)
    {
        foreach (var w in was)
        {
            if (w.Id == id && (w.Start is not null || w.Center is not null))
            {
                return w;
            }
        }

        return null;
    }

    private static Path? Of(SketchEntity now, Was then)
    {
        var o = new Point2D(0, 0);
        return (now, then) switch
        {
            (SketchLine l, { Start: { } s, End: { } e, Center: null }) => new Path(now.Id, now, "line", s, e, o, 0, l.Start, l.End, o, 0),
            (SketchCircle c, { Center: { } c0, Radius: { } r0, Start: null }) => new Path(now.Id, now, "circle", o, o, c0, r0, o, o, c.Center, c.Radius),
            (SketchArc a, { Start: { } s, End: { } e, Center: { } c0 }) => new Path(now.Id, now, "arc", s, e, c0, Apart(c0, s), a.Start, a.End, a.Center, a.Radius),
            _ => null,
        };
    }

    private static string Kind(SketchEntity e) => e switch { SketchLine => "line", SketchCircle => "circle", SketchArc => "arc", _ => "curve" };

    // Where a path has its edge at t, from 0 (where it was) to 1 (where it is): A, B, C and R as in Path.
    private static (Point2D A, Point2D B, Point2D C, double R) At(Path p, double t)
    {
        if (t >= 1)
        {
            return (p.A1, p.B1, p.C1, p.R1);
        }

        if (p.Shape == "line")
        {
            // The middle in a straight line, the direction turning the short way (the ends are named so that it turns less
            // than a quarter), the length evenly.
            var (m0, m1) = (Mid(p.A0, p.B0), Mid(p.A1, p.B1));
            var (l0, l1) = (Apart(p.A0, p.B0), Apart(p.A1, p.B1));
            var u = Turned(Unit(p.A0, p.B0), Unit(p.A1, p.B1), t);
            var m = Lerp(m0, m1, t);
            var half = (l0 + t * (l1 - l0)) / 2;
            return (new Point2D(m.X - u.X * half, m.Y - u.Y * half), new Point2D(m.X + u.X * half, m.Y + u.Y * half), m, 0);
        }

        var c = Lerp(p.C0, p.C1, t);
        var r = p.R0 + t * (p.R1 - p.R0);
        if (p.Shape == "circle")
        {
            return (p.A0, p.B0, c, r);
        }

        // An arc: its centre and radius evenly, each end turning the short way about the centre.
        var us = Turned(Unit(p.C0, p.A0), Unit(p.C1, p.A1), t);
        var ue = Turned(Unit(p.C0, p.B0), Unit(p.C1, p.B1), t);
        return (new Point2D(c.X + us.X * r, c.Y + us.Y * r), new Point2D(c.X + ue.X * r, c.Y + ue.Y * r), c, r);
    }

    // A direction part way from one to another, the short way, steadily: the two mixed and made unit again (no sine or
    // cosine, which may differ in their last bits between machines). Two exactly opposite go by the quarter turn between.
    private static (double X, double Y) Turned((double X, double Y) from, (double X, double Y) to, double t)
    {
        if (from.X * to.X + from.Y * to.Y < -1 + 1e-12)
        {
            var across = (-from.Y, from.X);
            return t < 0.5 ? Turned(from, across, 2 * t) : Turned(across, to, 2 * t - 1);
        }

        var (x, y) = (from.X + t * (to.X - from.X), from.Y + t * (to.Y - from.Y));
        var length = System.Math.Sqrt(x * x + y * y);
        return length == 0 ? from : (x / length, y / length);
    }

    // How far any point of any model edge moves between t0 and t1: a line's furthest is one of its ends; a circle's, its
    // centre's move and its radius's change together; an arc's, either end's, or its centre's, radius's and ends' together.
    private static double Moves(System.Collections.Generic.List<Path> paths, double t0, double t1)
    {
        var most = 0.0;
        foreach (var p in paths)
        {
            var (a0, b0, c0, r0) = At(p, t0);
            var (a1, b1, c1, r1) = At(p, t1);
            var round = Apart(c0, c1) + System.Math.Abs(r1 - r0);
            var move = p.Shape switch
            {
                "line" => System.Math.Max(Apart(a0, a1), Apart(b0, b1)),
                "circle" => round,
                _ => round + System.Math.Max(r0, r1) * System.Math.Max(Apart(Unit(c0, a0), Unit(c1, a1)), Apart(Unit(c0, b0), Unit(c1, b1))),
            };
            most = System.Math.Max(most, move);
        }

        return most;
    }

    // The smallest length that matters in the sketch, no less than the floor.
    private static double Smallest(ConstrainedSketch sketch, System.Collections.Generic.List<Path> paths)
    {
        var least = double.PositiveInfinity;
        void Take(double length)
        {
            if (length > 0 && length < least)
            {
                least = length;
            }
        }

        foreach (var c in sketch.Constraints)
        {
            if (!c.IsDriven && c.Value is { } v)
            {
                switch (c.Kind)
                {
                    case SketchConstraintKind.Distance or SketchConstraintKind.HorizontalDistance or SketchConstraintKind.VerticalDistance or
                        SketchConstraintKind.Length or SketchConstraintKind.Radius:
                        Take(v);
                        break;
                    case SketchConstraintKind.Diameter:
                        Take(v / 2);
                        break;
                }
            }
        }

        foreach (var e in sketch.Entities)
        {
            switch (e)
            {
                case SketchLine l:
                    Take(l.Length);
                    break;
                case SketchCircle c:
                    Take(c.Radius);
                    break;
                case SketchArc a:
                    Take(a.Radius);
                    break;
            }
        }

        foreach (var p in paths)
        {
            Take(p.Shape == "line" ? Apart(p.A0, p.B0) : p.R0);
        }

        return System.Math.Max(double.IsPositiveInfinity(least) ? Floor : least, Floor);
    }

    // ----- The sketch at a step

    // The sketch at t: every entity of the maker's where state has it, every model edge followed where its path has it at t
    // (and every other reference where the sketch has it), and every constraint as the sketch has it, with its value now.
    // Built afresh in the sketch's own order, since a reference can't be moved in place; Kerf's system depends on the ids,
    // not the order things were added, so this is the sketch the solve would be given with those positions.
    private static ConstrainedSketch Placed(ConstrainedSketch sketch, ConstrainedSketch state, System.Collections.Generic.List<Path> paths, double t)
    {
        var made = new ConstrainedSketch(sketch.Plane);
        foreach (var entity in sketch.Entities)
        {
            var path = System.Linq.Enumerable.FirstOrDefault(paths, p => p.Id == entity.Id);
            if (path is not null)
            {
                var (a, b, c, r) = At(path, t);
                made = (path.Shape switch
                {
                    "line" => made.Line(entity.Id, a, b),
                    "circle" => made.Circle(entity.Id, c, r),
                    _ => made.Arc(entity.Id, c, a, b),
                }).Reference(entity.Id);
                continue;
            }

            var e = entity.IsReference ? entity : state.Entity(entity.Id);
            made = e switch
            {
                SketchPoint p => made.Point(e.Id, p.Position),
                SketchLine l => made.Line(e.Id, l.Start, l.End),
                SketchCircle c => made.Circle(e.Id, c.Center, c.Radius),
                SketchArc a => made.Arc(e.Id, a.Center, a.Start, a.End),
                _ => throw new System.NotSupportedException($"A sketch with a {e.GetType().Name} can't follow its model edges yet."),
            };
            if (entity.IsReference)
            {
                made = made.Reference(e.Id);
            }
        }

        foreach (var c in sketch.Constraints)
        {
            var r = c.References;
            var v = c.IsDriven ? null : c.Value;
            made = c.Kind switch
            {
                SketchConstraintKind.Coincident => made.Coincident(c.Id, r[0], r[1]),
                SketchConstraintKind.On => made.On(c.Id, r[0], r[1], c.WithinEnds),
                SketchConstraintKind.Horizontal => r.Length == 1 ? made.Horizontal(c.Id, r[0]) : made.Horizontal(c.Id, r[0], r[1]),
                SketchConstraintKind.Vertical => r.Length == 1 ? made.Vertical(c.Id, r[0]) : made.Vertical(c.Id, r[0], r[1]),
                SketchConstraintKind.Parallel => made.Parallel(c.Id, r[0], r[1]),
                SketchConstraintKind.Perpendicular => made.Perpendicular(c.Id, r[0], r[1]),
                SketchConstraintKind.Collinear => made.Collinear(c.Id, r[0], r[1]),
                SketchConstraintKind.Tangent => made.Tangent(c.Id, r[0], r[1]),
                SketchConstraintKind.Equal => made.Equal(c.Id, r[0], r[1]),
                SketchConstraintKind.Concentric => made.Concentric(c.Id, r[0], r[1]),
                SketchConstraintKind.Midpoint => made.Midpoint(c.Id, r[0], r[1]),
                SketchConstraintKind.Symmetric => made.Symmetric(c.Id, r[0], r[1], r[2]),
                // A point fixed stays where it was fixed; a whole entity fixed, where it is held (which is where it was fixed).
                SketchConstraintKind.Fix => c.Anchor is SketchPoint at ? made.Fix(c.Id, r[0], at.Position) : made.Fix(c.Id, r[0]),
                SketchConstraintKind.Distance => v is { } d ? made.Distance(c.Id, r[0], r[1], d) : made.Distance(c.Id, r[0], r[1]),
                SketchConstraintKind.HorizontalDistance => v is { } h ? made.HorizontalDistance(c.Id, r[0], r[1], h) : made.HorizontalDistance(c.Id, r[0], r[1]),
                SketchConstraintKind.VerticalDistance => v is { } y ? made.VerticalDistance(c.Id, r[0], r[1], y) : made.VerticalDistance(c.Id, r[0], r[1]),
                SketchConstraintKind.Length => v is { } l ? made.Length(c.Id, r[0], l) : made.Length(c.Id, r[0]),
                SketchConstraintKind.Radius => v is { } rr ? made.Radius(c.Id, r[0], rr) : made.Radius(c.Id, r[0]),
                SketchConstraintKind.Diameter => v is { } dd ? made.Diameter(c.Id, r[0], dd) : made.Diameter(c.Id, r[0]),
                SketchConstraintKind.Angle => v is { } a ? made.Angle(c.Id, r[0], r[1], a) : made.Angle(c.Id, r[0], r[1]),
                SketchConstraintKind.Sweep => v is { } s ? made.Sweep(c.Id, r[0], s) : made.Sweep(c.Id, r[0]),
                _ => throw new System.NotSupportedException($"A sketch with a {c.Kind} constraint can't follow its model edges yet."),
            };
        }

        return made;
    }

    // How far the maker's geometry moved from one step to the next, and which moved furthest (those that moved more than
    // half as far as the most): each point, and a circle's radius with its centre.
    private static (double Most, string[] Movers) DrawnMoves(ConstrainedSketch from, ConstrainedSketch to)
    {
        var moves = new System.Collections.Generic.List<(string Id, double Move)>();
        foreach (var e in to.Entities)
        {
            if (e.IsReference)
            {
                continue;
            }

            var was = from.Entity(e.Id);
            var move = (e, was) switch
            {
                (SketchPoint p, SketchPoint q) => Apart(p.Position, q.Position),
                (SketchLine p, SketchLine q) => System.Math.Max(Apart(p.Start, q.Start), Apart(p.End, q.End)),
                (SketchCircle p, SketchCircle q) => Apart(p.Center, q.Center) + System.Math.Abs(p.Radius - q.Radius),
                (SketchArc p, SketchArc q) => System.Math.Max(Apart(p.Center, q.Center), System.Math.Max(Apart(p.Start, q.Start), Apart(p.End, q.End))),
                _ => 0.0,
            };
            moves.Add((e.Id, move));
        }

        var most = 0.0;
        foreach (var m in moves)
        {
            most = System.Math.Max(most, m.Move);
        }

        return (most, [.. System.Linq.Enumerable.Select(System.Linq.Enumerable.Where(moves, m => m.Move > most / 2), m => m.Id)]);
    }

    // ----- Sides, from one step to the next

    // Every signed relation's side where it isn't on its line (a point's distance from a line, of a point or of a line's
    // start as Kerf measures it; a horizontal or vertical distance; an angle's sense), by its constraint's id.
    private static System.Collections.Generic.Dictionary<string, double> Sides(ConstrainedSketch s)
    {
        var sides = new System.Collections.Generic.Dictionary<string, double>(System.StringComparer.Ordinal);
        foreach (var c in s.Constraints)
        {
            if (Side(s, c) is { } side && System.Math.Abs(side) > OnTheLine)
            {
                sides[c.Id] = side;
            }
        }

        return sides;
    }

    // What has gone across since the last step: each relation whose side, where it has one, isn't its side before, said;
    // its side kept as it now is, so going back is said too.
    private static System.Collections.Generic.IEnumerable<Trouble> Crossed(ConstrainedSketch s, System.Collections.Generic.Dictionary<string, double> sides)
    {
        foreach (var c in s.Constraints)
        {
            if (Side(s, c) is not { } now || System.Math.Abs(now) <= OnTheLine)
            {
                continue;
            }

            if (sides.TryGetValue(c.Id, out var then) && then > 0 != now > 0)
            {
                yield return Across(s, c, then, now);
            }

            sides[c.Id] = now;
        }
    }

    private static double? Side(ConstrainedSketch s, SketchConstraint c)
    {
        var r = c.References;
        switch (c.Kind)
        {
            case SketchConstraintKind.Distance when r.Length == 2:
                // As Kerf measures it: of two lines, the first's start from the second's line; else the point from the line.
                return IsLine(s, r[0]) && IsLine(s, r[1]) ? SideOf(s, r[1], s.Position(r[0] + ".start"))
                    : IsLine(s, r[1]) ? SideOf(s, r[1], s.Position(r[0]))
                    : IsLine(s, r[0]) ? SideOf(s, r[0], s.Position(r[1]))
                    : null;
            case SketchConstraintKind.HorizontalDistance when r.Length == 2:
                return s.Position(r[1]).X - s.Position(r[0]).X;
            case SketchConstraintKind.VerticalDistance when r.Length == 2:
                return s.Position(r[1]).Y - s.Position(r[0]).Y;
            case SketchConstraintKind.Angle when r.Length == 2 && IsLine(s, r[0]) && IsLine(s, r[1]):
                var (u, v) = ((SketchLine)s.Entity(r[0]), (SketchLine)s.Entity(r[1]));
                var (ux, uy, vx, vy) = (u.End.X - u.Start.X, u.End.Y - u.Start.Y, v.End.X - v.Start.X, v.End.Y - v.Start.Y);
                var lengths = System.Math.Sqrt(ux * ux + uy * uy) * System.Math.Sqrt(vx * vx + vy * vy);
                // By the shorter line's length, so it is a length, as a point's distance is.
                return lengths == 0 ? null : (ux * vy - uy * vx) / lengths * System.Math.Min(u.Length, v.Length);
            default:
                return null;
        }
    }

    private static bool IsLine(ConstrainedSketch s, string reference) =>
        !reference.Contains('.', System.StringComparison.Ordinal) && s.Contains(reference) && s.Entity(reference) is SketchLine;

    // A point's signed distance from a line, Kerf's cross(B − A, P − A)/|B − A|.
    private static double SideOf(ConstrainedSketch s, string line, Point2D p)
    {
        var l = (SketchLine)s.Entity(line);
        var length = Apart(l.Start, l.End);
        return length == 0 ? 0 : ((l.End.X - l.Start.X) * (p.Y - l.Start.Y) - (l.End.Y - l.Start.Y) * (p.X - l.Start.X)) / length;
    }

    // The words for a relation gone across: said of the maker's geometry (not a model edge, nor the origin), naming what it
    // went across as the relation names it (left, left.start, the origin), and where it is now.
    private static Trouble Across(ConstrainedSketch s, SketchConstraint c, double then, double now)
    {
        var r = c.References;
        var firstOurs = Ours(s, r[0]);
        var (geometry, about) = firstOurs && !Ours(s, r[1]) ? (Head(r[0]), r[1]) : !firstOurs && Ours(s, r[1]) ? (Head(r[1]), r[0]) : (Head(r[1]), r[0]);
        var named = about == "origin" ? "the origin" : about;
        string Way(double side, bool across) => across ? (side > 0 ? "to its right" : "to its left") : (side > 0 ? "above it" : "below it");
        var h = c.Kind == SketchConstraintKind.HorizontalDistance;
        var words = c.Kind switch
        {
            SketchConstraintKind.Angle => $"The angle from {r[0]} to {r[1]} now turns the other way from how it was drawn: one of them went across the other's direction " +
                                          "as the sketch followed its model edges",
            SketchConstraintKind.HorizontalDistance or SketchConstraintKind.VerticalDistance =>
                $"{geometry} is now on the other side of {named} ({Way(geometry == Head(r[1]) ? now : -now, h)}, where it was drawn {Way(geometry == Head(r[1]) ? then : -then, h)}): " +
                "one went across the other as the sketch followed its model edges",
            _ => $"{geometry} is now on the other side of {named} from where it was drawn: one went across the other as the sketch followed its model edges",
        };
        return new Trouble(SideChanged, words, about == "origin" || !s.Contains(Head(about)) ? [geometry] : [geometry, Head(about)]);
    }

    // Whether a reference is to the maker's own geometry: not a model edge, nor the origin.
    private static bool Ours(ConstrainedSketch s, string reference) => s.Contains(Head(reference)) && !s.Entity(Head(reference)).IsReference;

    private static string Head(string reference) =>
        reference.Contains('.', System.StringComparison.Ordinal) ? reference[..reference.IndexOf('.', System.StringComparison.Ordinal)] : reference;

    // ----- Small things

    // Each kind of trouble said once for the same geometry.
    private static void Once(System.Collections.Generic.List<Trouble> troubles, Trouble trouble)
    {
        if (!System.Linq.Enumerable.Any(troubles, t => t.Code == trouble.Code && string.Join(",", t.Geometry) == string.Join(",", trouble.Geometry)))
        {
            troubles.Add(trouble);
        }
    }

    // Of what Kerf names, the maker's geometry (else all it names).
    private static string[] Drawn(ConstrainedSketch s, System.Collections.Generic.IEnumerable<string> ids)
    {
        var ours = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(ids, id => s.Contains(id) && s.Entity(id) is { IsReference: false }));
        return ours.Length > 0 ? ours : [.. ids];
    }

    private static string Listed(string[] names) =>
        names.Length switch { 0 => "Part of the sketch", 1 => names[0], _ => string.Join(", ", names[..^1]) + " and " + names[^1] };

    private static string Percent(double t) =>
        t <= 0 ? "at the very start" : $"about {System.Math.Round(100 * t).ToString(System.Globalization.CultureInfo.InvariantCulture)}%";

    private static double Apart(Point2D a, Point2D b) => System.Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    private static double Apart((double X, double Y) a, (double X, double Y) b) => System.Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));

    private static Point2D Mid(Point2D a, Point2D b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static Point2D Lerp(Point2D a, Point2D b, double t) => new(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));

    private static (double X, double Y) Unit(Point2D a, Point2D b)
    {
        var length = Apart(a, b);
        return length == 0 ? (1, 0) : ((b.X - a.X) / length, (b.Y - a.Y) / length);
    }

    // </exported>

    /// <summary>The members between the markers, as the exported code's nested class <c>SketchFollow</c> (C9): this very file,
    /// embedded in Swarf, so the code that runs there is the code that runs here.</summary>
    public static string ExportedCode()
    {
        using var stream = typeof(SketchFollow).Assembly.GetManifestResourceStream("Kerf.Swarf.Core.Sketching.SketchFollow.cs")
                           ?? throw new InvalidOperationException("Swarf's own SketchFollow.cs isn't embedded in it.");
        using var reader = new StreamReader(stream);
        // Read whatever line endings the file was checked out with (Windows writes \r\n), and written with \n.
        var lines = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var from = Array.FindIndex(lines, l => l.Trim() == "// <exported>");
        var to = Array.FindIndex(lines, l => l.Trim() == "// </exported>");
        var body = lines[(from + 1)..to].Select(l => l.Length == 0 ? l : "    " + l);
        return "\n    /// <summary>How a sketch follows its model edges (C9, C20): Swarf's own code, as Swarf runs it.</summary>\n" +
               "    private static class SketchFollow\n    {\n" + string.Join('\n', body).TrimEnd() + "\n    }\n";
    }
}
