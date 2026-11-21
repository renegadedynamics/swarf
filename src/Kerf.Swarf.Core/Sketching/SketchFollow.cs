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
/// drag</b> (<see cref="Follow(ConstrainedSketch, System.Collections.Generic.IReadOnlyList{Was})"/>). Each model edge goes
/// from its place in the snapshot to its place now along a straight, steady path (a line: its middle in a straight line,
/// its direction turning the short way, its length changing evenly; a circle or an arc: its centre in a straight line, its
/// radius evenly, an arc's ends turning the short way about it), and the sketch is solved at each step, started where the
/// steps before say it will be (a prediction). The answer at the last step is the sketch. One mechanism for every kind of
/// relation: nothing is corrected kind by kind, and a relation's side is checked against nothing but the step before.
/// Following that can't be finished has no answer: it is the sketch's error, never an answer found some other way.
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

    /// <summary>A sketch solved by following its model edges: the solve at the last step (or a failure), what was met on the
    /// way, how many solves it took, and Kerf's warnings from the first step (a dimension's new value, before any edge
    /// moved), which are Kerf's to say as for any sketch. Where following couldn't be finished, <paramref name="Stopped"/>
    /// says why, which is the sketch's error, and <paramref name="Solved"/> is a failure: it carries, to be shown as failed,
    /// the drawing as stored solved in one go with its model edges where they now are, which is what the next edit stores
    /// (or Kerf's failure of that, where it doesn't solve so either). It is never the sketch's answer.</summary>
    public sealed record Followed(Kerf.Result<SketchSolution> Solved, Trouble[] Troubles, int Solves, SketchIssue[] First, Trouble? Stopped = null);

    /// <summary>The codes of what following can meet (D17): part of the drawing turned over, or jumped, at a step that
    /// can't be made smaller (each the sketch's error); a relation's side changed on the way (a warning); following not
    /// finished (the sketch's error).</summary>
    public const string Flipped = "swarf.sketch-follow-flipped", Jumped = "swarf.sketch-follow-jumped",
                        SideChanged = "swarf.sketch-side-changed", NotFollowed = "swarf.sketch-not-followed";

    /// <summary>How far a model edge may be from where the snapshot has it and count as not moved, in millimetres: places
    /// are stored to the thousandth of a millimetre, so one stored is up to half that from where it was.</summary>
    public const double Unmoved = 1e-3;

    /// <summary>The smallest length the steps are measured by, in millimetres: a sketch's smallest length below this is
    /// taken as this, so that a hair of a line can't make following take for ever.</summary>
    public const double Floor = 0.1;

    /// <summary>The most solves following may take: past this it stops, and the sketch has no answer, saying so. A move or a
    /// growth of any size takes a few dozen (each step may be twice as long as the last while the answers are where they
    /// were predicted), so this is reached only where the answers keep turning away from their predictions.</summary>
    public const int MostSolves = 512;

    // The smallest step, as a part of the whole way: a step this small that still fails, turns over or jumps is not halved
    // again, and following stops there.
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
    /// now (what a sketch whose parameter changed does); then each model edge goes along its path in steps, and each step's
    /// solve starts from a prediction: every point of the drawing where it was at the last step, moved on as it moved over
    /// the step before, in proportion to the step's length (a secant). Something following an edge is then already beside
    /// it where the solve starts, so a step can be long. <b>A step's length is governed by how wrong its prediction was</b>:
    /// where the answer lies within a sixteenth of the sketch's smallest length (its smallest driving distance, radius or
    /// diameter's half, or drawn or model line's length or circle's or arc's radius, no less than <see cref="Floor"/>) of
    /// the prediction, the next step may be twice as long; where it lies further than a quarter of it, or the solve fails,
    /// or part of the drawing turns over (Kerf's <c>sketching.flipped</c>, or a sign Kerf keeps for a flip changing from
    /// the step before), the step is halved and taken again. Only the first step, with nothing to predict from, is made
    /// short by the edges' own move: no point of any model edge moves in it by more than that quarter.
    /// </para>
    /// <para>
    /// A signed relation (a point's distance from a line, a horizontal or vertical distance, an angle, a tangency's side or
    /// which of two circles is inside the other; driving or driven) whose side differs from the step before is said: Kerf
    /// keeps a driving one's side as it starts, so this is a measurement that something went across. A step that still
    /// fails, turns over or jumps at the smallest size (<see cref="Least"/> of the way), or <paramref name="most"/> solves
    /// reached, ends following: the sketch has no answer (<see cref="Followed.Stopped"/>). All of it is the same arithmetic
    /// on every machine: + − × ÷ and √ on the numbers, in a fixed order, so the same file gives the same answer everywhere
    /// and in the export.
    /// </para>
    /// </summary>
    public static Followed Follow(ConstrainedSketch sketch, System.Collections.Generic.IReadOnlyList<Was> was) => Follow(sketch, was, MostSolves);

    /// <summary>As <see cref="Follow(ConstrainedSketch, System.Collections.Generic.IReadOnlyList{Was})"/>, with at most
    /// <paramref name="most"/> solves before it stops.</summary>
    public static Followed Follow(ConstrainedSketch sketch, System.Collections.Generic.IReadOnlyList<Was> was, int most)
    {
        var troubles = new System.Collections.Generic.List<Trouble>();
        var paths = new System.Collections.Generic.List<Path>();
        var unfollowable = new System.Collections.Generic.List<Trouble>();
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
                unfollowable.Add(new Trouble(NotFollowed, $"The sketch couldn't follow its model edges to where they now are: {entity.Id} is a {Kind(entity)} now, and was " +
                    $"{(then.Center is null ? "a line" : then.Radius is not null && then.Start is null ? "a circle" : "an arc")} when the sketch was last drawn, " +
                    "so there is no way from one to the other to follow", [entity.Id]));
            }
        }

        var solves = 0;
        SketchIssue[] firstIssues = [];
        if (unfollowable.Count > 0)
        {
            return Stop(unfollowable[0], null);
        }

        if (paths.Count == 0)
        {
            return new Followed(sketch.Solve(), [], 1, []);
        }

        var quarter = Smallest(sketch, paths) / 4;

        // The first step: the model edges where they were, the values as they are. Where it fails (a value that doesn't fit
        // the model as it was), following starts from the drawing as stored, and has nothing to predict from until a step
        // has been made.
        var state = Placed(sketch, null, paths, 0);
        var first = state.Solve();
        solves++;
        var predictable = false;
        if (first.TryGetValue(out var begun))
        {
            state = begun.Sketch;
            predictable = true;
            firstIssues = [.. System.Linq.Enumerable.Where(begun.Issues, i => i.Severity == Kerf.Severity.Warning && i.Code == SketchCodes.Flipped)];
        }

        var sides = Sides(state);
        var turns = Turns(state);
        ConstrainedSketch? before = null; // the answer at the step before, to predict from
        var (t, tBefore) = (0.0, 0.0);
        var h = 1.0;
        while (h > Least && Moves(paths, 0, h) > quarter)
        {
            h /= 2;
        }

        Kerf.Result<SketchSolution>? last = null;
        while (t < 1)
        {
            h = System.Math.Min(h, 1 - t);
            if (solves >= most)
            {
                return Stop(new Trouble(NotFollowed, $"The sketch couldn't follow its model edges to where they now are: it would take more than {most} solves to " +
                    $"follow {Listed(Ids(paths))} there, and it stopped {When(paths, t)}", Ids(paths)), null);
            }

            var next = t + h >= 1 - Least / 2 ? 1.0 : t + h;
            var predicted = before is null ? Drawn(state) : Predicted(state, before, (next - t) / (t - tBefore));
            var trial = Placed(sketch, predicted, paths, next);
            var solved = trial.Solve();
            solves++;
            var ok = solved.TryGetValue(out var solution);
            var flip = ok && System.Linq.Enumerable.Any(solution!.Issues, i => i.Code == SketchCodes.Flipped);
            var turned = ok ? TurnedOver(solution!.Sketch, turns) : [];
            var off = ok ? Off(predicted, solution!.Sketch) : 0.0;
            var (jumped, jumpers) = (off > quarter, ok ? Furthest(predicted, solution!.Sketch, off) : []);
            if (!ok || flip || turned.Length > 0 || jumped)
            {
                if (h > Least)
                {
                    h /= 2;
                    continue;
                }

                // At the smallest step it still fails, turns over or jumps: there is no way on from here, so no answer.
                if (!ok)
                {
                    // Named: what Kerf names of the maker's geometry where the solve stopped (a line gone to nothing, what is in
                    // conflict), then the model edges followed.
                    var named = new System.Collections.Generic.List<string>();
                    if (solved.TryGetInvalid(out var stuck))
                    {
                        foreach (var issue in stuck.Issues)
                        {
                            if (issue.Severity == Kerf.Severity.Error)
                            {
                                foreach (var id in issue.Ids)
                                {
                                    if (Ours(trial, id) && !named.Contains(id))
                                    {
                                        named.Add(id);
                                    }
                                }
                            }
                        }
                    }

                    return Stop(new Trouble(NotFollowed, $"The sketch couldn't follow its model edges to where they now are: it had no answer {When(paths, t)}",
                        [.. named, .. Ids(paths)]), solved);
                }

                if (flip || turned.Length > 0)
                {
                    var over = turned.Length > 0 ? turned
                        : Ours(trial, System.Linq.Enumerable.First(solution!.Issues, i => i.Code == SketchCodes.Flipped).Ids);
                    var kerf = System.Linq.Enumerable.FirstOrDefault(solution!.Issues, i => i.Code == SketchCodes.Flipped)?.Message;
                    var (drawn, does) = over.Length == 1 ? ("it was", "it doesn't") : ("they were", "they don't");
                    return Stop(new Trouble(Flipped, $"{Listed(over)} can't be the way round {drawn} drawn with the sketch's model edges where they now are: " +
                        $"{(over.Length == 1 ? "it" : "they")} turned over {When(paths, t)}, so as drawn {does} fit there", over, kerf), null);
                }

                return Stop(new Trouble(Jumped, $"The sketch couldn't follow its model edges to where they now are: {Listed(jumpers)} jumped {When(paths, t)}: there " +
                    "the sketch has two answers that meet, or the one followed ends, and which is meant can't be told", jumpers), null);
            }

            last = solved;
            (before, tBefore) = predictable ? (state, t) : (null, t);
            predictable = true;
            state = solution!.Sketch;
            t = next;
            foreach (var crossed in Crossed(state, sides))
            {
                Once(troubles, crossed);
            }

            Kept(turns, Turns(state));
            if (off <= quarter / 4)
            {
                h *= 2;
            }
        }

        return new Followed(last!.Value, [.. troubles], solves, firstIssues);

        // Following ended with no answer: said as the sketch's error, the drawing as stored solved in one go with its model
        // edges where they now are carried to be shown as failed (that is what an edit stores now), and never the answer.
        Followed Stop(Trouble why, Kerf.Result<SketchSolution>? failed)
        {
            var afresh = sketch.Solve();
            solves++;
            var detail = why.Detail ?? (failed is { } f && !f.TryGetValue(out _) ? f.Error?.Message : null);
            var error = Kerf.Diagnostic.Error(new Kerf.DiagnosticCode(why.Code), why.Words + ".");
            var shown = afresh.TryGetValue(out var one) ? Kerf.Result<SketchSolution>.Invalid(one, error)
                : afresh.TryGetInvalid(out var stopped) ? Kerf.Result<SketchSolution>.Invalid(stopped, error)
                : Kerf.Result<SketchSolution>.Failure(error);
            return new Followed(shown, [.. troubles], solves, firstIssues, why with { Detail = detail });
        }
    }

    /// <summary>
    /// The exported code's solve of a sketch with model edges (C9): <see cref="Follow(ConstrainedSketch, System.Collections.Generic.IReadOnlyList{Was})"/>,
    /// as the app follows them. Whatever following meets that the app says (a side changed, following not finished, part of
    /// the drawing turned over or jumped) throws, naming the geometry, since exported code has no warnings to show; a solve
    /// that fails throws as any exported solve does.
    /// </summary>
    public static SketchSolution Solve(ConstrainedSketch sketch, Was[] was)
    {
        var followed = Follow(sketch, was);
        var said = followed.Stopped is { } stopped ? [stopped, .. followed.Troubles] : followed.Troubles;
        return said.Length == 0 ? followed.Solved.Value
            : throw new System.InvalidOperationException(string.Join(" ", System.Linq.Enumerable.Select(said, f => $"{f.Words} ({f.Code}).")));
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

    private static string[] Ids(System.Collections.Generic.List<Path> paths) => [.. System.Linq.Enumerable.Select(paths, p => p.Id)];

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

    // When, on the way, following met what it met, in words that are true: as soon as the model edges began to move, or
    // how far the point of them that moves furthest had gone, of how far it goes.
    private static string When(System.Collections.Generic.List<Path> paths, double t)
    {
        var (they, have) = paths.Count == 1 ? ("it", "it has") : ("they", "they have");
        return t <= 0 ? $"as soon as {Listed(Ids(paths))} began to move"
            : $"when {Listed(Ids(paths))} had gone {Mm(Moves(paths, 0, t))} mm of the {Mm(Moves(paths, 0, 1))} mm {have} moved";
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

    // The sketch at t: every entity of the maker's where it is given (the drawing as stored, where none is), but one fixed
    // whole, which is where it was fixed; every model edge followed where its path has it at t (and every other reference
    // where the sketch has it); and every constraint as the sketch has it, with its value now. Built afresh in the sketch's
    // own order, since a reference can't be moved in place; Kerf's system depends on the ids, not the order things were
    // added, so this is the sketch the solve would be given with those positions.
    private static ConstrainedSketch Placed(ConstrainedSketch sketch, System.Collections.Generic.Dictionary<string, Guess>? at,
        System.Collections.Generic.List<Path> paths, double t)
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

            var g = entity.IsReference || at is null ? Guess.Of(entity) : WholeFix(sketch, entity.Id) is { } anchor ? Guess.Of(anchor) : at[entity.Id];
            made = entity switch
            {
                SketchPoint => made.Point(entity.Id, g.P),
                SketchLine => made.Line(entity.Id, g.P, g.Q),
                SketchCircle => made.Circle(entity.Id, g.C, g.R),
                SketchArc => made.Arc(entity.Id, g.C, g.P, g.Q),
                _ => throw new System.NotSupportedException($"A sketch with a {entity.GetType().Name} can't follow its model edges yet."),
            };
            if (entity.IsReference)
            {
                made = made.Reference(entity.Id);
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
                // A point fixed stays where it was fixed; a whole entity fixed, where it is placed (which is where it was fixed).
                SketchConstraintKind.Fix => c.Anchor is SketchPoint fixedAt ? made.Fix(c.Id, r[0], fixedAt.Position) : made.Fix(c.Id, r[0]),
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

    // Where an entity fixed whole was fixed (a line, a circle or an arc; a point fixed is fixed at a place of its own).
    private static SketchEntity? WholeFix(ConstrainedSketch sketch, string id)
    {
        foreach (var c in sketch.Constraints)
        {
            if (c.Kind == SketchConstraintKind.Fix && c.References[0] == id && c.Anchor is { } anchor and not SketchPoint)
            {
                return anchor;
            }
        }

        return null;
    }

    // Where one of the maker's entities is, or is predicted to be, as its numbers: a point's place, or a line's start and
    // end, is P (and Q); a circle's centre and radius, C and R; an arc's centre C, start P and end Q.
    private sealed record Guess(Point2D P, Point2D Q, Point2D C, double R)
    {
        public static Guess Of(SketchEntity e) => e switch
        {
            SketchPoint p => new(p.Position, p.Position, p.Position, 0),
            SketchLine l => new(l.Start, l.End, l.Start, 0),
            SketchCircle c => new(c.Center, c.Center, c.Center, c.Radius),
            SketchArc a => new(a.Start, a.End, a.Center, a.Radius),
            _ => throw new System.NotSupportedException($"A sketch with a {e.GetType().Name} can't follow its model edges yet."),
        };

        // How far an entity is from this: the furthest of its points; a circle's centre's distance and its radius's together.
        public double From(SketchEntity e) => e switch
        {
            SketchPoint p => Apart(p.Position, P),
            SketchLine l => System.Math.Max(Apart(l.Start, P), Apart(l.End, Q)),
            SketchCircle c => Apart(c.Center, C) + System.Math.Abs(c.Radius - R),
            SketchArc a => System.Math.Max(Apart(a.Center, C), System.Math.Max(Apart(a.Start, P), Apart(a.End, Q))),
            _ => 0.0,
        };
    }

    // The maker's geometry in a sketch, by id: where a step's solve starts from, with nothing to predict by.
    private static System.Collections.Generic.Dictionary<string, Guess> Drawn(ConstrainedSketch s)
    {
        var drawn = new System.Collections.Generic.Dictionary<string, Guess>(System.StringComparer.Ordinal);
        foreach (var e in s.Entities)
        {
            if (!e.IsReference)
            {
                drawn[e.Id] = Guess.Of(e);
            }
        }

        return drawn;
    }

    // The prediction: each of the maker's points where it was at the last step, moved on by f times how it moved over the
    // step before (f the step's length over the last's); a radius likewise, never to nothing or less.
    private static System.Collections.Generic.Dictionary<string, Guess> Predicted(ConstrainedSketch now, ConstrainedSketch before, double f)
    {
        Point2D On(Point2D p, Point2D q) => new(p.X + f * (p.X - q.X), p.Y + f * (p.Y - q.Y));
        var predicted = new System.Collections.Generic.Dictionary<string, Guess>(System.StringComparer.Ordinal);
        foreach (var e in now.Entities)
        {
            if (e.IsReference)
            {
                continue;
            }

            var (g, was) = (Guess.Of(e), Guess.Of(before.Entity(e.Id)));
            var r = g.R + f * (g.R - was.R);
            predicted[e.Id] = new Guess(On(g.P, was.P), On(g.Q, was.Q), On(g.C, was.C), r > 0 ? r : g.R);
        }

        return predicted;
    }

    // How far the furthest of the maker's entities lies from where it was predicted.
    private static double Off(System.Collections.Generic.Dictionary<string, Guess> predicted, ConstrainedSketch solved)
    {
        var most = 0.0;
        foreach (var e in solved.Entities)
        {
            if (!e.IsReference && predicted.TryGetValue(e.Id, out var g))
            {
                most = System.Math.Max(most, g.From(e));
            }
        }

        return most;
    }

    // Which of the maker's geometry lay furthest from its prediction (more than half as far as the furthest).
    private static string[] Furthest(System.Collections.Generic.Dictionary<string, Guess> predicted, ConstrainedSketch solved, double most)
    {
        var far = new System.Collections.Generic.List<string>();
        foreach (var e in solved.Entities)
        {
            if (!e.IsReference && predicted.TryGetValue(e.Id, out var g) && g.From(e) > most / 2)
            {
                far.Add(e.Id);
            }
        }

        return [.. far];
    }

    // ----- Turning over, from one step to the next: the signs Kerf keeps for a flip (sketching.flipped), as its
    // diagnosis measures them, each by its constraint (or an arc by its own id). Kerf compares the answer with where the
    // solve started, which is the prediction; these compare it with the step before, so that a prediction that had itself
    // gone over can't hide a turn.

    private static System.Collections.Generic.Dictionary<string, (double Sign, string[] Geometry)> Turns(ConstrainedSketch s)
    {
        var turns = new System.Collections.Generic.Dictionary<string, (double, string[])>(System.StringComparer.Ordinal);
        foreach (var (key, sign, geometry) in TurnList(s))
        {
            turns[key] = (sign, geometry);
        }

        return turns;
    }

    // The same, in the sketch's own order (its arcs, then its constraints), for whatever is said of them to be in that order.
    private static System.Collections.Generic.List<(string Key, double Sign, string[] Geometry)> TurnList(ConstrainedSketch s)
    {
        var turns = new System.Collections.Generic.List<(string, double, string[])>();
        foreach (var e in s.Entities)
        {
            if (e is SketchArc arc && !e.IsReference)
            {
                turns.Add(("arc " + e.Id, Bulge(arc.Center, arc.Start, arc.End), [e.Id]));
            }
        }

        foreach (var c in s.Constraints)
        {
            if (c.IsDriven)
            {
                continue;
            }

            var r = c.References;
            switch (c.Kind)
            {
                case SketchConstraintKind.Coincident when Corner(s, r[0], r[1]) is { } turn:
                    turns.Add((c.Id, turn, [Head(r[0]), Head(r[1])]));
                    break;
                case SketchConstraintKind.Horizontal or SketchConstraintKind.Vertical when r.Length == 1 && Line(s, r[0]) is { } l:
                    turns.Add((c.Id, c.Kind == SketchConstraintKind.Horizontal ? l.End.X - l.Start.X : l.End.Y - l.Start.Y, [r[0]]));
                    break;
                case SketchConstraintKind.Parallel or SketchConstraintKind.Collinear or SketchConstraintKind.Perpendicular
                    when Line(s, r[0]) is { } a && Line(s, r[1]) is { } b:
                    var (ux, uy, vx, vy) = (a.End.X - a.Start.X, a.End.Y - a.Start.Y, b.End.X - b.Start.X, b.End.Y - b.Start.Y);
                    var length = System.Math.Sqrt(vx * vx + vy * vy);
                    if (length > 0)
                    {
                        turns.Add((c.Id, (c.Kind == SketchConstraintKind.Perpendicular ? ux * vy - uy * vx : ux * vx + uy * vy) / length, [r[0], r[1]]));
                    }

                    break;
                case SketchConstraintKind.Tangent when r[0].Contains('.', System.StringComparison.Ordinal) && Joined(s, r[0], r[1]) is { } joined:
                    turns.Add((c.Id, joined, [Head(r[0]), Head(r[1])]));
                    break;
                case SketchConstraintKind.Symmetric when !r[2].Contains('.', System.StringComparison.Ordinal) && Line(s, r[2]) is not null:
                    turns.Add((c.Id, SideOf(s, r[2], s.Position(r[0])), [Head(r[0]), Head(r[1])]));
                    break;
            }
        }

        return turns;
    }

    // The maker's geometry that has turned over since the step before: each sign Kerf keeps for a flip that is clearly
    // signed both then and now, and the other way now.
    private static string[] TurnedOver(ConstrainedSketch s, System.Collections.Generic.Dictionary<string, (double Sign, string[] Geometry)> then)
    {
        var over = new System.Collections.Generic.List<string>();
        foreach (var (key, sign, geometry) in TurnList(s))
        {
            if (then.TryGetValue(key, out var was) && System.Math.Abs(was.Sign) > ConstrainedSketch.Tolerance && System.Math.Abs(sign) > ConstrainedSketch.Tolerance &&
                was.Sign > 0 != sign > 0)
            {
                foreach (var id in geometry)
                {
                    if (Ours(s, id) && !over.Contains(id))
                    {
                        over.Add(id);
                    }
                }
            }
        }

        return [.. over];
    }

    // The signs kept from one step to the next: each where it is clearly signed now, else as it was.
    private static void Kept(System.Collections.Generic.Dictionary<string, (double Sign, string[] Geometry)> turns,
        System.Collections.Generic.Dictionary<string, (double Sign, string[] Geometry)> now)
    {
        foreach (var (key, turn) in now)
        {
            if (System.Math.Abs(turn.Sign) > ConstrainedSketch.Tolerance)
            {
                turns[key] = turn;
            }
        }
    }

    // cross(S − c, E − c)/|E − c|: positive for an arc of less than a half turn.
    private static double Bulge(Point2D center, Point2D start, Point2D end)
    {
        var (ux, uy, vx, vy) = (start.X - center.X, start.Y - center.Y, end.X - center.X, end.Y - center.Y);
        var length = System.Math.Sqrt(vx * vx + vy * vy);
        return length == 0 ? 0 : (ux * vy - uy * vx) / length;
    }

    // The turn at a joint of two lines' ends: cross(far₁ − joint₁, far₂ − joint₂)/the longer; null if either isn't a line's end.
    private static double? Corner(ConstrainedSketch s, string p, string q)
    {
        if (End(p) is not { } i || End(q) is not { } k || Head(p) == Head(q) || Line(s, Head(p)) is not { } a || Line(s, Head(q)) is not { } b)
        {
            return null;
        }

        var (j1, f1) = i == 0 ? (a.Start, a.End) : (a.End, a.Start);
        var (j2, f2) = k == 0 ? (b.Start, b.End) : (b.End, b.Start);
        var (ux, uy, vx, vy) = (f1.X - j1.X, f1.Y - j1.Y, f2.X - j2.X, f2.Y - j2.Y);
        var length = System.Math.Max(System.Math.Sqrt(ux * ux + uy * uy), System.Math.Sqrt(vx * vx + vy * vy));
        return length == 0 ? null : (ux * vy - uy * vx) / length;
    }

    // At end points: a line and an arc, cross(P − c, d)/|d|; two arcs, dot(P₁ − c₁, P₂ − c₂)/|P₂ − c₂|.
    private static double? Joined(ConstrainedSketch s, string first, string second)
    {
        var (a, b) = (Entity(s, Head(first)), Entity(s, Head(second)));
        if (a is SketchLine || b is SketchLine)
        {
            var (line, end) = a is SketchLine l ? (l, second) : ((SketchLine)b!, first);
            if (Entity(s, Head(end)) is not SketchArc arc)
            {
                return null;
            }

            var p = s.Position(end);
            var (nx, ny) = (p.X - arc.Center.X, p.Y - arc.Center.Y);
            var (dx, dy) = (line.End.X - line.Start.X, line.End.Y - line.Start.Y);
            var length = System.Math.Sqrt(dx * dx + dy * dy);
            return length == 0 ? null : (nx * dy - ny * dx) / length;
        }

        if (a is not SketchArc u || b is not SketchArc v)
        {
            return null;
        }

        var (p1, p2) = (s.Position(first), s.Position(second));
        var (ux, uy, wx, wy) = (p1.X - u.Center.X, p1.Y - u.Center.Y, p2.X - v.Center.X, p2.Y - v.Center.Y);
        var w = System.Math.Sqrt(wx * wx + wy * wy);
        return w == 0 ? null : (ux * wx + uy * wy) / w;
    }

    // ----- Sides, from one step to the next

    // Every signed relation's side where it isn't on its line: a point's distance from a line (of a point or of a line's
    // start as Kerf measures it); a horizontal or vertical distance; an angle's sense; a tangency's side (a circle's centre
    // from a line; two circles outside each other or one inside, and which); by its constraint's id.
    private static System.Collections.Generic.Dictionary<string, double> Sides(ConstrainedSketch s)
    {
        var sides = new System.Collections.Generic.Dictionary<string, double>(System.StringComparer.Ordinal);
        foreach (var (key, _, side) in Signs(s))
        {
            if (System.Math.Abs(side) > OnTheLine)
            {
                sides[key] = side;
            }
        }

        return sides;
    }

    // What has gone across since the last step: each relation whose side, where it has one, isn't its side before, said;
    // its side kept as it now is, so going back is said too.
    private static System.Collections.Generic.IEnumerable<Trouble> Crossed(ConstrainedSketch s, System.Collections.Generic.Dictionary<string, double> sides)
    {
        foreach (var (key, c, now) in System.Linq.Enumerable.ToList(Signs(s)))
        {
            if (System.Math.Abs(now) <= OnTheLine)
            {
                continue;
            }

            if (sides.TryGetValue(key, out var then) && then > 0 != now > 0)
            {
                yield return Across(s, c, key, then, now);
            }

            sides[key] = now;
        }
    }

    // Each sign a constraint keeps, by a key of its own: most have one, a tangency of two circles two (whether they touch
    // outside each other, and, where one is inside the other, which).
    private static System.Collections.Generic.IEnumerable<(string Key, SketchConstraint Constraint, double Side)> Signs(ConstrainedSketch s)
    {
        foreach (var c in s.Constraints)
        {
            var r = c.References;
            switch (c.Kind)
            {
                case SketchConstraintKind.Distance when r.Length == 2:
                    // As Kerf measures it: of two lines, the first's start from the second's line; else the point from the line.
                    double? side = IsLine(s, r[0]) && IsLine(s, r[1]) ? SideOf(s, r[1], s.Position(r[0] + ".start"))
                        : IsLine(s, r[1]) ? SideOf(s, r[1], s.Position(r[0]))
                        : IsLine(s, r[0]) ? SideOf(s, r[0], s.Position(r[1]))
                        : null;
                    if (side is { } d)
                    {
                        yield return (c.Id, c, d);
                    }

                    break;
                case SketchConstraintKind.HorizontalDistance when r.Length == 2:
                    yield return (c.Id, c, s.Position(r[1]).X - s.Position(r[0]).X);
                    break;
                case SketchConstraintKind.VerticalDistance when r.Length == 2:
                    yield return (c.Id, c, s.Position(r[1]).Y - s.Position(r[0]).Y);
                    break;
                case SketchConstraintKind.Angle when r.Length == 2 && IsLine(s, r[0]) && IsLine(s, r[1]):
                    var (u, v) = ((SketchLine)s.Entity(r[0]), (SketchLine)s.Entity(r[1]));
                    var (ux, uy, vx, vy) = (u.End.X - u.Start.X, u.End.Y - u.Start.Y, v.End.X - v.Start.X, v.End.Y - v.Start.Y);
                    var lengths = System.Math.Sqrt(ux * ux + uy * uy) * System.Math.Sqrt(vx * vx + vy * vy);
                    // By the shorter line's length, so it is a length, as a point's distance is.
                    if (lengths > 0)
                    {
                        yield return (c.Id, c, (ux * vy - uy * vx) / lengths * System.Math.Min(u.Length, v.Length));
                    }

                    break;
                case SketchConstraintKind.Tangent when r.Length == 2 && !r[0].Contains('.', System.StringComparison.Ordinal) && !r[1].Contains('.', System.StringComparison.Ordinal):
                    var (first, second) = (Entity(s, r[0]), Entity(s, r[1]));
                    if (first is SketchLine && Round(second) is { } around)
                    {
                        yield return (c.Id, c, SideOf(s, r[0], around.Center));
                    }
                    else if (second is SketchLine && Round(first) is { } round)
                    {
                        yield return (c.Id, c, SideOf(s, r[1], round.Center));
                    }
                    else if (Round(first) is { } one && Round(second) is { } two)
                    {
                        // Outside each other where the centres are nearer the sum of the radii than their difference; one inside
                        // the other, the first the larger (positive) or the smaller (negative): where the two radii are the same,
                        // no side, as the two answers meet there.
                        var apart = Apart(one.Center, two.Center);
                        var outside = System.Math.Abs(apart - (one.Radius + two.Radius)) <= System.Math.Abs(apart - System.Math.Abs(one.Radius - two.Radius));
                        yield return (c.Id + " outside", c, outside ? one.Radius + two.Radius : -(one.Radius + two.Radius));
                        if (!outside)
                        {
                            yield return (c.Id + " inside", c, one.Radius - two.Radius);
                        }
                    }

                    break;
            }
        }
    }

    // A circle or an arc, as its centre and radius.
    private static (Point2D Center, double Radius)? Round(SketchEntity? e) => e switch
    {
        SketchCircle c => (c.Center, c.Radius),
        SketchArc a => (a.Center, a.Radius),
        _ => null,
    };

    private static bool IsLine(ConstrainedSketch s, string reference) =>
        !reference.Contains('.', System.StringComparison.Ordinal) && Entity(s, reference) is SketchLine;

    // A point's signed distance from a line, Kerf's cross(B − A, P − A)/|B − A|.
    private static double SideOf(ConstrainedSketch s, string line, Point2D p)
    {
        var l = (SketchLine)s.Entity(line);
        var length = Apart(l.Start, l.End);
        return length == 0 ? 0 : ((l.End.X - l.Start.X) * (p.Y - l.Start.Y) - (l.End.Y - l.Start.Y) * (p.X - l.Start.X)) / length;
    }

    // The words for a relation gone across: said of the maker's geometry (not a model edge, nor the origin), naming what it
    // went across as the relation names it (left, left.start, the origin), and where it is now.
    private static Trouble Across(ConstrainedSketch s, SketchConstraint c, string key, double then, double now)
    {
        var r = c.References;
        var firstOurs = Ours(s, r[0]);
        var (geometry, about) = firstOurs && !Ours(s, r[1]) ? (Head(r[0]), r[1]) : !firstOurs && Ours(s, r[1]) ? (Head(r[1]), r[0]) : (Head(r[1]), r[0]);
        var named = about == "origin" ? "the origin" : about;
        string Way(double side, bool across) => across ? (side > 0 ? "to its right" : "to its left") : (side > 0 ? "above it" : "below it");
        // Of two circles one inside the other, whether the geometry is the one inside, by which is the larger.
        bool Inside(double firstLarger) => geometry == Head(r[0]) ? firstLarger < 0 : firstLarger > 0;
        var h = c.Kind == SketchConstraintKind.HorizontalDistance;
        var words = c.Kind switch
        {
            SketchConstraintKind.Angle => $"The angle from {r[0]} to {r[1]} now turns the other way from how it was drawn: one of them went across the other's direction " +
                                          "as the sketch followed its model edges",
            SketchConstraintKind.HorizontalDistance or SketchConstraintKind.VerticalDistance =>
                $"{geometry} is now on the other side of {named} ({Way(geometry == Head(r[1]) ? now : -now, h)}, where it was drawn {Way(geometry == Head(r[1]) ? then : -then, h)}): " +
                "one went across the other as the sketch followed its model edges",
            SketchConstraintKind.Tangent when key.EndsWith(" inside", System.StringComparison.Ordinal) =>
                $"{geometry} is now {(Inside(now) ? "inside" : "round")} {named}, where it was drawn {(Inside(then) ? "inside" : "round")} it: the two came to the same size " +
                $"as the sketch followed its model edges, so {geometry} can no longer be {(Inside(then) ? "inside" : "round")} {named} as drawn",
            SketchConstraintKind.Tangent when key.EndsWith(" outside", System.StringComparison.Ordinal) =>
                now > 0 ? $"{geometry} and {named} now touch outside each other, where they were drawn with one inside the other: one went across the other as the sketch followed its model edges"
                    : $"{geometry} and {named} now touch with one inside the other, where they were drawn touching outside each other: one went across the other as the sketch followed its model edges",
            _ => $"{geometry} is now on the other side of {named} from where it was drawn: one went across the other as the sketch followed its model edges",
        };
        return new Trouble(SideChanged, words, about == "origin" || Entity(s, Head(about)) is null ? [geometry] : [geometry, Head(about)]);
    }

    // ----- Small things

    // An entity by its id, or null where none has it (Kerf's issues name constraints as well as entities, and Contains
    // answers for both, so an id is never taken for an entity's without asking for that entity).
    private static SketchEntity? Entity(ConstrainedSketch s, string id)
    {
        foreach (var e in s.Entities)
        {
            if (e.Id == id)
            {
                return e;
            }
        }

        return null;
    }

    private static SketchLine? Line(ConstrainedSketch s, string id) => Entity(s, id) as SketchLine;

    // Whether a reference is to the maker's own geometry: not a model edge, nor the origin, nor a constraint.
    private static bool Ours(ConstrainedSketch s, string reference) => Entity(s, Head(reference)) is { IsReference: false };

    // Of what Kerf names (entities and constraints alike), the maker's geometry, each once; else all it names that is
    // geometry, else all it names.
    private static string[] Ours(ConstrainedSketch s, System.Collections.Generic.IEnumerable<string> ids)
    {
        var ours = new System.Collections.Generic.List<string>();
        var geometry = new System.Collections.Generic.List<string>();
        foreach (var id in ids)
        {
            if (Entity(s, id) is { } e && !geometry.Contains(id))
            {
                geometry.Add(id);
                if (!e.IsReference)
                {
                    ours.Add(id);
                }
            }
        }

        return ours.Count > 0 ? [.. ours] : geometry.Count > 0 ? [.. geometry] : [.. ids];
    }

    private static string Head(string reference) =>
        reference.Contains('.', System.StringComparison.Ordinal) ? reference[..reference.IndexOf('.', System.StringComparison.Ordinal)] : reference;

    // Which end of a line a reference names: 0 its start, 1 its end; null if it names no end.
    private static int? End(string reference) =>
        reference.EndsWith(".start", System.StringComparison.Ordinal) ? 0 : reference.EndsWith(".end", System.StringComparison.Ordinal) ? 1 : null;

    // Each kind of trouble said once for the same geometry.
    private static void Once(System.Collections.Generic.List<Trouble> troubles, Trouble trouble)
    {
        if (!System.Linq.Enumerable.Any(troubles, t => t.Code == trouble.Code && string.Join(",", t.Geometry) == string.Join(",", trouble.Geometry)))
        {
            troubles.Add(trouble);
        }
    }

    private static string Listed(string[] names) =>
        names.Length switch { 0 => "part of the sketch", 1 => names[0], _ => string.Join(", ", names[..^1]) + " and " + names[^1] };

    // A length in millimetres in words, to the thousandth, the same on every machine whatever its culture.
    private static string Mm(double mm) => System.Math.Round(mm, 3).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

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
