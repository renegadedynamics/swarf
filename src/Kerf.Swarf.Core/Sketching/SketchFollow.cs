// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever a sketch has a model edge: so the app and the exported code name a line's ends and
// follow the model edges by the very same code, not two copies that could drift apart. It uses only Kerf and System, with
// names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Modeling;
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
/// radius evenly, an arc's ends turning the short way about it), each driving dimension's value goes evenly from what the
/// drawing gives it to its value now (a change to the model and to the sketch's values is one change, on one path), and
/// the sketch is solved at each step, started where the steps before say it will be (a prediction). The answer at the last
/// step is the sketch. One mechanism for every kind of relation: nothing is corrected kind by kind, and a relation's side is
/// checked against nothing but the step before. Following that can't be finished has no answer: it is the sketch's error,
/// never an answer found some other way.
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
    /// way, and how many solves it took. Where following couldn't be finished, <paramref name="Stopped"/> says why, which is
    /// the sketch's error, and <paramref name="Solved"/> is a failure: it carries, to be shown as failed, the drawing as
    /// stored solved in one go with its model edges where they now are, which is what the next edit stores (or Kerf's
    /// failure of that, where it doesn't solve so either). It is never the sketch's answer.</summary>
    public sealed record Followed(Kerf.Result<SketchSolution> Solved, Trouble[] Troubles, int Solves, Trouble? Stopped = null);

    /// <summary>The codes of what following can meet (D17): part of the drawing turned over, or went through nothing, on the
    /// way, the path unbroken (a warning); a step whose answer, at the smallest step, isn't where it was predicted (the
    /// sketch's error); a relation's side changed on the way (a warning); following not finished (the sketch's error); a
    /// sketch Kerf places only loosely all of, so that no step could be judged (a warning).</summary>
    public const string Flipped = "swarf.sketch-follow-flipped", Jumped = "swarf.sketch-follow-jumped",
                        SideChanged = "swarf.sketch-side-changed", NotFollowed = "swarf.sketch-not-followed", Unchecked = "swarf.sketch-follow-unchecked";

    /// <summary>How far a model edge may be from where the snapshot has it and count as not moved, in millimetres: places
    /// are stored to the thousandth of a millimetre, so one stored is up to half that from where it was.</summary>
    public const double Unmoved = 1e-3;

    /// <summary>Two answers of a sketch closer together than this, in millimetres, can't be told apart by following: a
    /// step's answer is taken as the one followed when it lies within half this of where it was predicted.</summary>
    public const double Distinct = 0.01;

    /// <summary>
    /// How the answer of a sketch that follows its model edges is solved (Kerf request 24; C20, proposed 4 December 2026):
    /// asked whether another answer lies within <see cref="Distinct"/>, the distance following can't tell two answers
    /// apart below, so a sketch whose answers are that close is said (<c>sketching.other-answer-near</c>), never quietly
    /// either when the model next changes. Only the answer following ends on is asked, never a step on the way or a drag.
    /// </summary>
    public static readonly SketchSolveOptions Nearness = new() { AlternativeSolutionDistance = Distinct };

    /// <summary>The most solves following may take: past this it stops, and the sketch has no answer, saying so. A move or a
    /// growth takes 20 to 40 whatever its size, up to thousands of kilometres (each step may be twice as long as the last
    /// while the answers are where they were predicted), a turn of an ordinary part a few dozen and of a part hundreds of
    /// metres across about a hundred, passing through a turn over about 90; so this is reached only where the answers keep
    /// turning away from their predictions, beyond what the solve can tell.</summary>
    public const int MostSolves = 512;

    // The smallest step, as a part of the whole way, on a way of up to 1.68 m (2²⁴ ten-thousandths of a millimetre); on a
    // longer way, less (see Follow): a step this small that still fails, or whose answer still isn't where it was
    // predicted, is not halved again, and following stops there.
    private const double Least = 1.0 / (1 << 24);

    // How far the model edges may move, and a value change, in the first step, in millimetres (an angle in degrees): far
    // less than any two answers a maker could mean as different are apart, so the first step, with nothing to predict
    // from, can't land on another answer than the one drawn.
    private const double FirstMove = 1e-4;

    // A step's answer is trusted where it lies within half of Distinct of its prediction, and within this part of how far
    // the step moved things (the drawing, or the model edges, whichever moved further).
    private const double Part = 1.0 / 16;

    // Within this of its prediction, in millimetres, an answer is where it was predicted, to the solve's own rounding.
    private const double Rounding = 1e-9;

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
    /// A model edge as it is seen on the sketch's plane (the edge in the sketch's own coordinates), judged alike by Swarf
    /// and by the exported code: what Kerf projects it to, a line, a circle or an arc; or why it can't be a model edge, as
    /// the app's error says it: an edge seen end-on (a point), a circle seen edge-on (a line that is no circle) or at an
    /// angle (an ellipse), or a curve Kerf can't project, with Kerf's own words as the detail.
    /// </summary>
    public static (SketchEntity? Seen, Trouble? Refused) Seen(Kerf.Topology.Edge edge)
    {
        SketchEntity entity;
        try
        {
            entity = System.Linq.Enumerable.Single(new ConstrainedSketch(Frame3D.XY).Project("model-edge", edge).Entities);
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: e is System.ArgumentException, out var threw))
        {
            // Kerf refusing the curve is said in Swarf's words; a bug in Kerf, as Kerf's (C10).
            KerfFaults.Caught(e, threw, "a model edge projected onto the sketch's plane");
            return (null, new Trouble("swarf.model-edge-unprojectable", "This edge is a curve Kerf can't project into a sketch: only straight edges, circles and arcs can be model edges.", [], e.Message));
        }

        var straight = Straight(edge);
        var curve = straight ? "straight edge" : "curved edge";
        return entity switch
        {
            SketchPoint => (null, new Trouble("swarf.model-edge-end-on", $"This {curve} runs straight towards the sketch's plane, so on the plane it is only a point, and as a model " +
                                                                         "edge it would be no line at all.", [])),
            SketchLine when !straight => (null, new Trouble("swarf.model-edge-ellipse", "This circle stands edge-on to the sketch's plane, so seen on it it is only a line across, which isn't the " +
                                                                                         "circle: as a model edge it would mislead.", [])),
            SketchEllipse or SketchEllipseArc => (null, new Trouble("swarf.model-edge-ellipse", "This circle is at an angle to the sketch's plane, so seen on it it is an ellipse, and a model edge can't " +
                                                                                                 "be an ellipse yet: following one as the model changes isn't built.", [])),
            SketchLine or SketchCircle or SketchArc => (entity, null),
            _ => (null, new Trouble("swarf.model-edge-unprojectable", $"This edge projects to a {entity.GetType().Name}, which a model edge can't be yet.", [])),
        };
    }

    // Whether an edge is straight; one whose kind Kerf can't say isn't.
    private static bool Straight(Kerf.Topology.Edge edge)
    {
        try
        {
            return edge.GeometryKind == GeometryKind.Line;
        }
        catch (System.Exception e) when (KerfFaults.Catches(e, asWas: e is System.InvalidOperationException or System.ArgumentException or System.NotSupportedException, out var threw))
        {
            KerfFaults.Caught(e, threw, "a model edge's kind of geometry");
            return false;
        }
    }

    /// <summary>
    /// The sketch solved by following its model edges from where <paramref name="was"/> has them to where
    /// <paramref name="sketch"/> has them now (its model edges are its reference geometry, there; its drawn geometry is
    /// where it was last drawn). Where no model edge has moved (by more than <see cref="Unmoved"/>) or none has a place
    /// stored, one solve, exactly as a sketch with no model edge has.
    /// <para>
    /// Otherwise following starts from the drawing as stored, with its model edges where they were and every driving
    /// dimension the value the drawing gives it (measured on it, as a driven dimension measures, by Kerf), so the start is an
    /// answer already. Then each model edge goes along its path, and each value evenly to its value now with it, in steps;
    /// each step's solve starts from a prediction: every point of the drawing carried on along the curve through where it
    /// was at the last five steps (at the first, where it was; then from as many as there are). <b>A step is trusted by how well it was
    /// predicted</b>: where its answer lies within half of <see cref="Distinct"/> of its prediction, and within a sixteenth of
    /// how far the step moved things (over all the maker's geometry but what Kerf's <c>sketching.ambiguous</c> names, which
    /// it can place only loosely), it is taken, and where it lies within an eighth of both, the next step may be twice as
    /// long; else, or where the solve fails, or part of the drawing turns over (Kerf's <c>sketching.flipped</c>, or a sign
    /// Kerf keeps for a flip changing from the step before), the step is halved and taken again. The first step is tiny
    /// (no model edge moves in it by more than a ten-thousandth of a millimetre, nor a value changes by more, however long
    /// the way), so a straight move of any length takes a few dozen solves.
    /// </para>
    /// <para>
    /// At the smallest step (<see cref="Least"/> of the way, or less on a way longer than 1.68 m, so that it moves nothing by
    /// more than the first step), the path is unbroken where the answer lies within half of
    /// <see cref="Distinct"/> of its prediction: such a step is taken, and a part that turned over in it has passed through,
    /// and is said (a warning, naming what turned over and how it now lies). A solve that fails there, or an answer further
    /// from its prediction, is a broken path, and ends following (but a solve that fails because part of the drawing
    /// collapses there is stepped over, if the far side is near its prediction), as does
    /// <paramref name="most"/> solves reached: the sketch has no answer (<see cref="Followed.Stopped"/>). A signed relation
    /// (a point's distance from a line, a horizontal or vertical distance, a driven angle, a tangency's side or which of two
    /// circles is inside the other) whose side differs from the step before is said. All of it is the same arithmetic on
    /// every machine: + − × ÷ and √ on the numbers, in a fixed order, so the same file gives the same answer everywhere and
    /// in the export.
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
        if (unfollowable.Count > 0)
        {
            return Stop(unfollowable[0], null);
        }

        if (paths.Count == 0)
        {
            return new Followed(sketch.Solve(Nearness), [], 1);
        }

        // The start: the drawing as stored, its model edges where they were, every dimension measuring what it is there (the
        // geometry's own constraints met, as the stored places are to the thousandth): each driving dimension starts at the
        // value it measures, so the start is an answer, and goes evenly to its value now as the model edges go to their
        // places now. A drawing that doesn't solve so (not one sketch mode stores) has no answer of its own where its edges now
        // are either, most likely: then that is its error, Kerf's, not following's; where it has, it starts as stored, its
        // values as they now are.
        var measuring = Placed(sketch, null, paths, 0, _ => null).Solve();
        solves++;
        var values = new System.Collections.Generic.Dictionary<string, (double From, double By)>(System.StringComparer.Ordinal);
        var start = Drawn(sketch);
        if (measuring.TryGetValue(out var measured))
        {
            start = Drawn(measured.Sketch);
            foreach (var c in sketch.Constraints)
            {
                if (!c.IsDriven && (c.Distance ?? c.Angle?.Degrees) is { } now && Measurable(c.Kind))
                {
                    var measure = measured.Measure(c.Id);
                    var from = measure.Distance ?? measure.Angle!.Value.Degrees;
                    var by = now - from;
                    if (c.Kind == SketchConstraintKind.Angle)
                    {
                        // An angle the short way round: Kerf's angle and the same less a whole turn are one.
                        while (by > 180)
                        {
                            by -= 360;
                        }

                        while (by <= -180)
                        {
                            by += 360;
                        }
                    }

                    if (c.Kind != SketchConstraintKind.SweepAngle || from > 0 && from < 360)
                    {
                        values[c.Id] = (from, by);
                    }
                }
            }
        }
        else
        {
            var alone = sketch.Solve();
            solves++;
            if (!alone.TryGetValue(out _))
            {
                return new Followed(alone, [], solves);
            }
        }

        // A driving dimension's value at t: evenly from what the drawing gives it to its value now, exactly that at the end
        // (a length never below nothing, as it can't be).
        double? Value(SketchConstraint c, double t) =>
            c.IsDriven ? null
            : t < 1 && values.TryGetValue(c.Id, out var v) ? (c.Kind == SketchConstraintKind.Angle ? v.From + t * v.By : System.Math.Max(0, v.From + t * v.By))
            : (c.Distance ?? c.Angle?.Degrees);

        // The smallest step, as a part of the way: 2⁻²⁴ of it, or less on a long way, so that it never moves anything by more
        // than the first step may (a ten-thousandth of a millimetre); never less than 2⁻⁴⁴, which is still 256 times what a
        // double can tell apart near the end of the way.
        var drive = System.Math.Max(Moves(paths, 0, 1), Changes(values, 1));
        var least = Least;
        while (least > Floor && drive * least > FirstMove)
        {
            least /= 2;
        }

        // The last five answers, to predict from: when, and where the drawing was (five rather than three or four, by
        // measuring: the hole 10 mm from two edges of a 500 m plate turned 30° takes 92 solves from five, 154 from four and
        // more than 512 from three; the 0.2 mm hole turned 89° about (500, 300), 49, 52 and 80).
        var history = new System.Collections.Generic.List<(double T, System.Collections.Generic.Dictionary<string, Guess> At)> { (0, start) };
        var begun = Placed(sketch, start, paths, 0, c => Value(c, 0));
        var sides = Sides(begun);
        var turns = Turns(begun);
        var drawnTurns = new System.Collections.Generic.Dictionary<string, (double Sign, string[] Geometry)>(turns, System.StringComparer.Ordinal);
        var turnedOver = new System.Collections.Generic.List<string>(); // the signs that turned over on an unbroken path
        // How each arc's sweep last passed its turn: through nothing or a whole turn (true), or a half turn (false), counted.
        var wholeTurns = new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.Ordinal);
        var kerfTurned = new System.Collections.Generic.List<(string[] Ids, string Words)>(); // Kerf's flips no sign of these explained

        var t = 0.0;
        var h = 1.0;
        while (h > least && (Moves(paths, 0, h) > FirstMove || Changes(values, h) > FirstMove))
        {
            h /= 2;
        }

        // Whether a sign's turning between t0 and t1 is the maker's: a driving angle of the geometry the sign is of whose value
        // passed a multiple of a half turn there, as its sense (and a corner's between its lines) then turns with it.
        bool Typed(ConstrainedSketch s, string key, string[] geometry, double t0, double t1)
        {
            if (key.StartsWith("arc ", System.StringComparison.Ordinal))
            {
                return false;
            }

            foreach (var c in s.Constraints)
            {
                if (c.Kind == SketchConstraintKind.Angle && !c.IsDriven && Value(c, t0) is { } a && Value(c, t1) is { } b &&
                    System.Math.Floor(a / 180) != System.Math.Floor(b / 180) &&
                    System.Linq.Enumerable.Any(c.References, r => System.Array.IndexOf(geometry, Head(r)) >= 0))
                {
                    return true;
                }
            }

            return false;
        }

        var ours = System.Linq.Enumerable.Count(sketch.Entities, e => !e.IsReference);
        var unchecked_ = new System.Collections.Generic.List<string>(); // loose geometry left out of a step's judgement
        var allLoose = false; // whether, at some step, that was all of the maker's geometry
        var collapsed = new System.Collections.Generic.List<string>(); // what went through nothing on the way, in order
        var radii = new System.Collections.Generic.Dictionary<string, (double Before, double Last)>(System.StringComparer.Ordinal);
        // Each line's run (end less start) at the last three steps, with when, to find where its length went through nothing.
        var runsOf = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<(double T, double X, double Y)>>(System.StringComparer.Ordinal);
        foreach (var e in begun.Entities)
        {
            if (e is SketchLine l && !e.IsReference)
            {
                runsOf[e.Id] = [(0, l.End.X - l.Start.X, l.End.Y - l.Start.Y)];
            }
        }
        var previous = begun;
        // What the last answer's solve reported free, by entity and coordinate (Free): it starts the next step where that
        // answer left it, not carried on by the prediction. Nothing before the first step, whose prediction is the drawing
        // itself.
        var kept = new System.Collections.Generic.Dictionary<string, Left>(System.StringComparer.Ordinal);
        // The model edges (or other fixed references) each of the maker's entities is tied to, nearest first (Ties): what
        // carries what is free of it from one step to the next.
        var ties = Ties(sketch, paths);

        // A step to next, from the answers so far: its prediction, its solve, and how it went. Off is how far the answer
        // lies from its prediction, over all the maker's geometry but what Kerf says it can place only loosely (its
        // sketching.ambiguous issue, by the geometry it names) or reports free (by the coordinates it names): neither can be
        // held to a prediction, and Kerf's own warnings (and the sketch's swarf.sketch-free) already say so; everything else
        // is judged as strictly as in a sketch with nothing loose or free. What is free is not predicted either: it starts
        // where the last answer left it (kept). Where Kerf names all of it loose, nothing is left to judge: the step is taken,
        // and following says so when it ends.
        Step Take(double next)
        {
            var t0 = history[^1].T;
            var predicted = Predicted(history, next, kept, (id, at) => Carried(ties, paths, t0, next, id, at));
            var trial = Placed(sketch, predicted, paths, next, c => Value(c, next));
            // The last step, the answer following ends on, is asked whether another answer lies near (request 24); the steps
            // on the way aren't, as they are superseded and the check costs as much again as the solve.
            var solved = next >= 1 ? trial.Solve(Nearness) : trial.Solve();
            solves++;
            if (!solved.TryGetValue(out var solution))
            {
                return new Step(next, predicted, trial, solved, null, false, [], [], 0, 0, [], kept, []);
            }

            var flip = System.Linq.Enumerable.Any(solution.Diagnostics, i => i.Code == SketchingDiagnostics.Flipped);
            var loose = Loose(trial, solution);
            var unjudged = Free(trial, solution);
            var leftOut = Merged(Merged(kept, unjudged), Whole(loose));
            var off = Off(predicted, solution.Sketch, leftOut);
            // How far the step moved things: the drawing from where it was, or the model edges, whichever moved further.
            var moved = System.Math.Max(Off(history[^1].At, solution.Sketch, leftOut), Moves(paths, history[^1].T, next));
            var wrong = off <= Rounding ? 0.0 : history.Count == 1 ? off / (Distinct / 2) : System.Math.Max(off / (Distinct / 2), off / (Part * moved));
            // What turned over, but for what the maker turned by typing a driving angle's sign (the corner between the two
            // lines it measures, and the like): that is the maker's, not following's.
            var turned = new System.Collections.Generic.List<string>();
            var typed = new System.Collections.Generic.List<string>();
            foreach (var key in TurnedOver(solution.Sketch, turns))
            {
                // A sign of loose geometry alone flickers as Kerf places it (a semicircle's bulge, a hair either side of
                // nothing): left out of the judgement as its places are.
                if (System.Array.TrueForAll(turns[key].Geometry, g => loose.Contains(g)))
                {
                    continue;
                }

                if (Typed(sketch, key, turns[key].Geometry, history[^1].T, next))
                {
                    typed.AddRange(turns[key].Geometry);
                }
                else
                {
                    turned.Add(key);
                }
            }

            // Kerf's own flips, of geometry that no sign here explains: never dropped because another sign also turned.
            var kerfOnly = new System.Collections.Generic.List<string>();
            if (flip)
            {
                var covered = new System.Collections.Generic.List<string>(typed);
                covered.AddRange(loose);
                foreach (var key in turned)
                {
                    covered.AddRange(turns[key].Geometry);
                }

                foreach (var id in Ours(trial, System.Linq.Enumerable.First(solution.Diagnostics, i => i.Code == SketchingDiagnostics.Flipped).Ids))
                {
                    if (!covered.Contains(id) && !kerfOnly.Contains(id))
                    {
                        kerfOnly.Add(id);
                    }
                }
            }

            // A side gone across in the step is first a reason to take a shorter one, as a flip is: only at the smallest step,
            // where nothing moves by more than a ten-thousandth of a millimetre, is a side that still changes taken, and said.
            return new Step(next, predicted, trial, solved, solution, true, turned, kerfOnly, off, wrong, loose, unjudged, Crossing(solution.Sketch, sides));
        }

        Kerf.Result<SketchSolution>? last = null;
        while (t < 1)
        {
            h = System.Math.Min(h, 1 - t);
            if (solves >= most)
            {
                return Stop(new Trouble(NotFollowed, $"The sketch couldn't follow its model edges to where they now are: it would take more than {most} solves to " +
                    $"follow {Listed(Ids(paths))} there, and it stopped {Gone(paths, t)}", Ids(paths)), null);
            }

            var step = Take(t + h >= 1 - least / 2 ? 1.0 : t + h);

            if (!step.Ok || step.Wrong > 1 || step.KerfOnly.Count > 0 || step.Turned.Count > 0 || step.Crossing.Count > 0)
            {
                if (h > least)
                {
                    h /= 2;
                    continue;
                }

                // At the smallest step a solve that fails because part of the drawing collapses there (a line through no
                // length, an arc's end over its start) may be an instant the path passes through: it is stepped over, each try
                // twice as far on, up to 2¹⁶ smallest steps, and the first that solves near its prediction is taken. One that
                // collapses at the end of the way, or doesn't come out the other side near its prediction, has no answer.
                if (!step.Ok && Collapsed(step.Solved) && step.Next < 1)
                {
                    var failed = step;
                    for (var k = 1; k <= 16 && !step.Ok; k++)
                    {
                        var further = t + least * (1 << k) >= 1 - least / 2 ? 1.0 : t + least * (1 << k);
                        var over = Take(further);
                        if (over.Ok && over.Off <= Distinct / 2)
                        {
                            step = over;
                            // What collapsed, as Kerf names it, is said when following ends, as it came out.
                            foreach (var id in CollapsedIds(failed))
                            {
                                if (!collapsed.Contains(id))
                                {
                                    collapsed.Add(id);
                                }
                            }
                        }

                        if (further >= 1)
                        {
                            break;
                        }
                    }
                }

                // At the smallest step it still fails, or isn't near where it was predicted: the path is broken, so no answer.
                // (Near, there, is within half of Distinct alone: a step so small moves things so little that an answer that
                // near its prediction is the one followed, though where the path bends sharply, as a radius held to a
                // distance does where the distance passes nothing, it isn't near as a part of the step.)
                if (!step.Ok)
                {
                    // Named: what Kerf names of the maker's geometry where the solve stopped (a line gone to nothing, what is in
                    // conflict), then the model edges followed.
                    var named = new System.Collections.Generic.List<string>();
                    if (step.Solved.TryGetInvalid(out var stuck))
                    {
                        foreach (var issue in stuck.Diagnostics)
                        {
                            // The fewest Kerf suspects can't hold together are Kerf's warning beside the error (sketching.suspected-conflict).
                            if (issue.Severity == Kerf.Severity.Error || issue.Code == SketchingDiagnostics.SuspectedConflict)
                            {
                                foreach (var id in issue.Ids)
                                {
                                    if (Ours(step.Trial, id) && !named.Contains(id))
                                    {
                                        named.Add(id);
                                    }
                                }
                            }
                        }
                    }

                    var when = t <= 0 ? $"as soon as {Listed(Ids(paths))} began to move" : Gone(paths, t);
                    return Stop(new Trouble(NotFollowed, $"The sketch couldn't follow its model edges to where they now are: it had no answer {when}",
                        [.. named, .. Ids(paths)]), step.Solved, own: true);
                }

                if (step.Off > Distinct / 2)
                {
                    var jumpers = Furthest(step.Predicted, step.Solution!.Sketch, step.Off, Merged(Merged(kept, step.Free), Whole(step.Loose)));
                    return Stop(new Trouble(Jumped, $"The sketch couldn't follow its model edges to where they now are: {Gone(paths, t)}, {Listed(jumpers)} " +
                        $"{(jumpers.Length == 1 ? "was" : "were")} {Mm(step.Off)} mm from where following predicted, at a step as small as it makes, so whether " +
                        "that is still the answer it was following can't be told", jumpers), null);
                }
            }

            // Taken: what turned over on the way (at the smallest step, near its prediction, so on an unbroken path, or in a
            // step over a collapse) is said when following ends, as it then lies.
            var solution = step.Solution!;
            foreach (var key in step.Turned)
            {
                if (!turnedOver.Contains(key))
                {
                    turnedOver.Add(key);
                }

                if (key.StartsWith("arc ", System.StringComparison.Ordinal) && solution.Sketch.Entity(key[4..]) is SketchArc arc)
                {
                    // Through nothing or a whole turn where the start and end are on the same side of the centre; a half turn
                    // where they are on opposite sides.
                    var through = (arc.Start.X - arc.Center.X) * (arc.End.X - arc.Center.X) + (arc.Start.Y - arc.Center.Y) * (arc.End.Y - arc.Center.Y) > 0;
                    if (through)
                    {
                        wholeTurns[key] = (wholeTurns.TryGetValue(key, out var passed) ? passed : 0) + 1;
                    }
                }
            }

            if (step.KerfOnly.Count > 0)
            {
                kerfTurned.Add(([.. step.KerfOnly], System.Linq.Enumerable.First(solution.Diagnostics, i => i.Code == SketchingDiagnostics.Flipped).Message));
            }

            last = step.Solved;
            allLoose |= step.Loose.Count >= ours;
            {
                foreach (var id in step.Loose)
                {
                    if (!unchecked_.Contains(id))
                    {
                        unchecked_.Add(id);
                    }
                }
            }

            // What went through nothing in the step, though no solve failed for it: a line now running against how it ran,
            // an arc whose centre went past its start, a circle's or arc's radius that fell to a hair, within a step's change,
            // and grew again.
            foreach (var id in WentThroughNothing(previous, solution.Sketch, radii, runsOf, step.Next))
            {
                if (!collapsed.Contains(id))
                {
                    collapsed.Add(id);
                }
            }

            previous = solution.Sketch;
            kept = step.Free;
            history.Add((step.Next, Drawn(solution.Sketch)));
            if (history.Count > 5)
            {
                history.RemoveAt(0);
            }

            var grown = step.Next - t;
            t = step.Next;
            foreach (var crossed in Crossed(solution.Sketch, sides))
            {
                // Taken at the smallest step: what went across did so there, by a ten-thousandth of a millimetre, unless what
                // is said to have gone across lay far from where the step started it (it is free, so not judged): then that
                // is all that is known, and all that is said.
                var lost = System.Linq.Enumerable.FirstOrDefault(crossed.Geometry, g => Entity(solution.Sketch, g) is { IsReference: false } e &&
                    step.Predicted.TryGetValue(g, out var guess) && guess.From(e) > Distinct / 2);
                Once(troubles, lost is null ? crossed : crossed with
                {
                    Words = $"{lost} is now on the other side of {Listed(System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(crossed.Geometry, g => g != lost)))} " +
                            "from where it was drawn, and it wasn't followed there: it landed " + Mm(step.Predicted[lost].From(Entity(solution.Sketch, lost)!)) +
                            " mm from where the step started it, which following doesn't check, as it is free",
                });
            }

            Kept(turns, Turns(solution.Sketch));
            h = grown;
            if (step.Wrong <= 1.0 / 8)
            {
                h *= 2;
            }
        }

        var final = last!.Value.Value.Sketch;
        var runs = new System.Collections.Generic.List<string>(); // lines a sign's warning already says went through no length
        foreach (var said in Over(final, drawnTurns, turnedOver, wholeTurns, begun, runs))
        {
            Once(troubles, said);
        }

        // Every step over a collapse, or pass through nothing, is said, once for each thing, but where a warning already
        // says the same of it (a line's run under Horizontal, its side of a tangent line gone across).
        foreach (var id in collapsed)
        {
            if (runs.Contains(id) || System.Linq.Enumerable.Any(troubles, x => x.Code == SideChanged && System.Array.IndexOf(x.Geometry, id) >= 0))
            {
                continue;
            }

            if (Through(final, begun, id) is { } through)
            {
                Once(troubles, through);
            }
        }

        // A line that now runs more than a quarter turn from how it was drawn, though it went through no length, has turned
        // round: said, judged against the drawing, so never by where the steps fell; but not where a sign already says it
        // runs the other way, nor where it is held to a model edge that has itself turned more than 45°, which that edge's
        // own warning (swarf.model-edge-turned-far) already says may have turned everything held to it round. A line that
        // ends shorter than a place is stored to (Unmoved) has no direction left to judge: which way its rounding falls is
        // the solve's, not the sketch's (Kerf 0.10.0-offline.4's solve leaves a slot made 20 long with sides next to nothing
        // long, pointing the other way).
        foreach (var e in final.Entities)
        {
            if (e is SketchLine l && !e.IsReference && !collapsed.Contains(e.Id) && !runs.Contains(e.Id) && Entity(begun, e.Id) is SketchLine d &&
                System.Math.Sqrt(((l.End.X - l.Start.X) * (l.End.X - l.Start.X)) + ((l.End.Y - l.Start.Y) * (l.End.Y - l.Start.Y))) >= Unmoved &&
                (l.End.X - l.Start.X) * (d.End.X - d.Start.X) + (l.End.Y - l.Start.Y) * (d.End.Y - d.Start.Y) < 0 && !HeldToTurnedFar(sketch, e.Id, paths))
            {
                Once(troubles, new Trouble(Flipped, $"{e.Id} has turned round as the sketch followed its model edges, and now runs from {At(l.Start)} to {At(l.End)}", [e.Id]));
            }
        }

        if (unchecked_.Count > 0)
        {
            var ids = unchecked_.ToArray();
            var (it, its, they) = ids.Length == 1 ? ("it", "its", "it") : ("them", "their", "they");
            Once(troubles, new Trouble(Unchecked, allLoose
                ? $"{Listed(ids)} couldn't be held to where following predicted {it}, as Kerf can place the whole sketch only loosely (its own warning says so): " +
                  "which of its answers it came to as the sketch followed its model edges wasn't checked; look at where it landed"
                : $"{Listed(ids)} couldn't be held to where following predicted {it}, as Kerf can place {it} only loosely (its own warning says so): which of " +
                  $"{its} answers {they} came to as the sketch followed its model edges wasn't checked, though the rest of the sketch was; look at where {they} landed",
                ids));
        }

        foreach (var (ids, words) in kerfTurned)
        {
            Once(troubles, new Trouble(Flipped, $"{Listed(ids)} turned over as the sketch followed its model edges, by Kerf's measure, where nothing broke the way; " +
                "look at how it now lies", ids, words));
        }

        return new Followed(last.Value, [.. troubles], solves);

        // Following ended with no answer: said as the sketch's error, the drawing as stored solved in one go with its model
        // edges where they now are carried to be shown as failed (that is what an edit stores now), and never the answer.
        // Where the sketch has no answer where its edges now are either, and Kerf names no model edge that moved in saying
        // why, the reason is the sketch's own: its error is Kerf's, not following's.
        Followed Stop(Trouble why, Kerf.Result<SketchSolution>? failed, bool own = false)
        {
            var afresh = sketch.Solve();
            solves++;
            if (own && !afresh.TryGetValue(out _) && !NamesAny(afresh, Ids(paths)))
            {
                return new Followed(afresh, [.. troubles], solves);
            }

            var detail = why.Detail ?? (failed is { } f && !f.TryGetValue(out _) ? f.Error?.Message : null);
            var error = Kerf.Diagnostic.Error(new Kerf.DiagnosticCode(why.Code), why.Words + ".");
            var shown = afresh.TryGetValue(out var one) ? Kerf.Result<SketchSolution>.Invalid(one, error)
                : afresh.TryGetInvalid(out var stopped) ? Kerf.Result<SketchSolution>.Invalid(stopped, error)
                : Kerf.Result<SketchSolution>.Failure(error);
            return new Followed(shown, [.. troubles], solves, why with { Detail = detail });
        }
    }

    // A step as it went: where to, its prediction, the sketch solved, the solve, whether it solved, what turned over (by key)
    // and what only Kerf saw turn, how far the answer lay from its prediction (but what is loose or free), how wrong that was
    // as the step's trust measures it, the maker's geometry Kerf places only loosely (named when following ends), and what
    // its solve reports free, by entity and coordinate (left out of the judgement, and not predicted by the next step).
    private sealed record Step(double Next, System.Collections.Generic.Dictionary<string, Guess> Predicted, ConstrainedSketch Trial, Kerf.Result<SketchSolution> Solved,
        SketchSolution? Solution, bool Ok, System.Collections.Generic.List<string> Turned, System.Collections.Generic.List<string> KerfOnly, double Off, double Wrong,
        System.Collections.Generic.List<string> Loose, System.Collections.Generic.Dictionary<string, Left> Free, System.Collections.Generic.List<string> Crossing);

    // Each of the maker's entities' ties: the model edges that move (moving, by id) reached from it through the sketch's
    // constraints that hold something, at the fewest constraints away; through the maker's other geometry where none is
    // named beside it directly. Not through a reference: a model edge is where the model puts it, and passes nothing on.
    // A driven dimension holds nothing, so it ties nothing (after the second review: a driven distance to the origin had
    // halved the carry). A reference that doesn't move (the origin, an unmoved edge) is no tie: where something holds the
    // entity to it, the solve places it in that respect, and in what is still free it goes with the edge that moves.
    private static System.Collections.Generic.Dictionary<string, string[]> Ties(ConstrainedSketch s, System.Collections.Generic.List<Path> paths)
    {
        var beside = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>>(System.StringComparer.Ordinal);
        foreach (var c in s.Constraints)
        {
            if (c.IsDriven)
            {
                continue;
            }

            var heads = new System.Collections.Generic.List<string>();
            foreach (var r in c.References)
            {
                if (Entity(s, Head(r)) is not null && !heads.Contains(Head(r)))
                {
                    heads.Add(Head(r));
                }
            }

            foreach (var a in heads)
            {
                if (!beside.TryGetValue(a, out var list))
                {
                    beside[a] = list = [];
                }

                foreach (var b in heads)
                {
                    if (b != a && !list.Contains(b))
                    {
                        list.Add(b);
                    }
                }
            }
        }

        var ties = new System.Collections.Generic.Dictionary<string, string[]>(System.StringComparer.Ordinal);
        foreach (var e in s.Entities)
        {
            if (e.IsReference)
            {
                continue;
            }

            var seen = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal) { e.Id };
            var frontier = new System.Collections.Generic.List<string> { e.Id };
            while (frontier.Count > 0)
            {
                var next = new System.Collections.Generic.List<string>();
                foreach (var id in frontier)
                {
                    foreach (var b in beside.TryGetValue(id, out var list) ? list : [])
                    {
                        if (seen.Add(b))
                        {
                            next.Add(b);
                        }
                    }
                }

                var moving = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(next, id => System.Linq.Enumerable.Any(paths, p => p.Id == id)));
                if (moving.Length > 0)
                {
                    ties[e.Id] = moving;
                    break;
                }

                frontier = System.Linq.Enumerable.ToList(System.Linq.Enumerable.Where(next, id => Entity(s, id) is { IsReference: false }));
            }
        }

        return ties;
    }

    // A point of a free entity carried over a step, from t0 to t1, by the motion of what it is tied to: each model edge's
    // own motion over the step, as a rigid move (a line: its middle's move and its direction's turn; a circle: its
    // centre's move; an arc: its centre's move and its start's turn about it); a reference that doesn't move, none. Where
    // it is tied to several at once, the mean of where each carries it. Tied to nothing, it stays where it was.
    private static Point2D Carried(System.Collections.Generic.Dictionary<string, string[]> ties, System.Collections.Generic.List<Path> paths,
        double t0, double t1, string id, Point2D at)
    {
        if (!ties.TryGetValue(id, out var to))
        {
            return at;
        }

        var (x, y) = (0.0, 0.0);
        foreach (var reference in to)
        {
            var path = System.Linq.Enumerable.FirstOrDefault(paths, p => p.Id == reference);
            var moved = path is null ? at : Moved(path, t0, t1, at);
            (x, y) = (x + moved.X, y + moved.Y);
        }

        return new Point2D(x / to.Length, y / to.Length);
    }

    private static Point2D Moved(Path path, double t0, double t1, Point2D at)
    {
        var (a0, b0, c0, _) = At(path, t0);
        var (a1, b1, c1, _) = At(path, t1);
        (double X, double Y) still = (1, 0);
        var (from, to, u0, u1) = path.Shape switch
        {
            "line" => (Mid(a0, b0), Mid(a1, b1), Unit(a0, b0), Unit(a1, b1)),
            "circle" => (c0, c1, still, still),
            _ => (c0, c1, Unit(c0, a0), Unit(c1, a1)),
        };

        // The turn from u0 to u1, by its cosine and sine as the two unit directions give them (no trigonometry).
        var (cos, sin) = (u0.X * u1.X + u0.Y * u1.Y, u0.X * u1.Y - u0.Y * u1.X);
        var (dx, dy) = (at.X - from.X, at.Y - from.Y);
        return new Point2D(to.X + cos * dx - sin * dy, to.Y + sin * dx + cos * dy);
    }

    // The keys of the signed relations whose side differs from the last step's, without keeping the new sides.
    private static System.Collections.Generic.List<string> Crossing(ConstrainedSketch s, System.Collections.Generic.Dictionary<string, double> sides)
    {
        var crossing = new System.Collections.Generic.List<string>();
        foreach (var (key, _, now) in Signs(s))
        {
            if (System.Math.Abs(now) > OnTheLine && sides.TryGetValue(key, out var then) && then > 0 != now > 0)
            {
                crossing.Add(key);
            }
        }

        return crossing;
    }

    // The floor of the smallest step, as a part of the way.
    private const double Floor = 1.0 / (1L << 44);

    // Which of an entity's numbers (a Guess's, by their places in it) are left out of the judgement and not predicted: those
    // listed, or every one. Of any kind and any size, a spline's thirty points as a line's two (C20: no kind of geometry
    // follows less strictly for having more numbers).
    private sealed class Left : System.Collections.Generic.HashSet<int>
    {
        // Every number of the entity.
        public bool All { get; init; }

        public bool Has(int index) => All || Contains(index);

        public static Left Every => new() { All = true };
    }

    // Each coordinate of the maker's geometry a solve reports free (SketchSolution.FreeEntities: "p.x", "slot.start.y",
    // "rim.center.x", "rim.radius", "oval.minor", "wave.p2.y", by the entity's id and its point's name, never by any words),
    // by entity: what no constraint holds, so the solve leaves it wherever it is started. A prediction of it is only a
    // prediction of the drift the steps before gave it, and carried on along the curve through five answers, whose weights
    // sum to thousands at doubling steps, a hair of drift became a line flung a metre: so it is neither judged nor
    // predicted, and starts each step where the last answer left it. Loose geometry (Loose) is held, though only loosely: it
    // is left out of the judgement, which it can't meet, but still predicted, as the solve must carry it along with what
    // holds it (the reviewer's slot, unpredicted, ended with a centre 10 mm the wrong side of the edge it is held to).
    private static System.Collections.Generic.Dictionary<string, Left> Free(ConstrainedSketch s, SketchSolution solution)
    {
        var unjudged = new System.Collections.Generic.Dictionary<string, Left>(System.StringComparer.Ordinal);
        foreach (var free in solution.FreeEntities)
        {
            if (Entity(s, free.Id) is not { IsReference: false } entity)
            {
                continue;
            }

            var left = unjudged.TryGetValue(free.Id, out var had) ? had : new Left();
            foreach (var coordinate in free.Coordinates)
            {
                if (coordinate.StartsWith(free.Id + ".", System.StringComparison.Ordinal) && Place(entity, coordinate[(free.Id.Length + 1)..]) is { } index)
                {
                    left.Add(index);
                }
            }

            if (left.Count > 0)
            {
                unjudged[free.Id] = left;
            }
        }

        return unjudged;
    }

    // Which of a Guess's numbers a coordinate of an entity is, by Kerf's name for it below the entity: a point entity's "x"
    // or "y"; another's point's, "start.x", "center.y", "p3.x", by where the point is among the entity's (Guess.Names); a
    // circle's or an arc's "radius", an ellipse's "minor", after its points. Nothing for a name not known, which is then
    // judged and predicted as before.
    private static int? Place(SketchEntity entity, string name)
    {
        var names = Guess.Names(entity);
        if (entity is SketchPoint)
        {
            return name == "x" ? 0 : name == "y" ? 1 : null;
        }

        if (name is "radius" or "minor")
        {
            return Guess.Of(entity).Sizes.Length > 0 ? 2 * names.Length : null;
        }

        var dot = name.LastIndexOf('.');
        if (dot < 0 || name[(dot + 1)..] is not ("x" or "y") || System.Array.IndexOf(names, name[..dot]) is var at && at < 0)
        {
            return null;
        }

        return 2 * at + (name[(dot + 1)..] == "x" ? 0 : 1);
    }

    // Loose geometry, every number of it, as such a set.
    private static System.Collections.Generic.Dictionary<string, Left> Whole(System.Collections.Generic.List<string> ids)
    {
        var whole = new System.Collections.Generic.Dictionary<string, Left>(System.StringComparer.Ordinal);
        foreach (var id in ids)
        {
            whole[id] = Left.Every;
        }

        return whole;
    }

    // Two such sets of what is left out, together: new sets, so neither given is changed.
    private static System.Collections.Generic.Dictionary<string, Left> Merged(System.Collections.Generic.Dictionary<string, Left> a, System.Collections.Generic.Dictionary<string, Left> b)
    {
        var merged = new System.Collections.Generic.Dictionary<string, Left>(a, System.StringComparer.Ordinal);
        foreach (var (id, left) in b)
        {
            if (!merged.TryGetValue(id, out var had))
            {
                merged[id] = left;
                continue;
            }

            var both = new Left { All = had.All || left.All };
            both.UnionWith(had);
            both.UnionWith(left);
            merged[id] = both;
        }

        return merged;
    }

    // The maker's geometry a solve's sketching.ambiguous issues name, by their ids: each entity named, and each entity a
    // named constraint is of. Never their words.
    private static System.Collections.Generic.List<string> Loose(ConstrainedSketch s, SketchSolution solution)
    {
        var loose = new System.Collections.Generic.List<string>();
        void Take(string id)
        {
            if (Ours(s, id) && !loose.Contains(Head(id)))
            {
                loose.Add(Head(id));
            }
        }

        foreach (var issue in solution.Diagnostics)
        {
            if (issue.Code != SketchingDiagnostics.Ambiguous)
            {
                continue;
            }

            foreach (var id in issue.Ids)
            {
                Take(id);
                foreach (var c in s.Constraints)
                {
                    if (c.Id == id)
                    {
                        foreach (var r in c.References)
                        {
                            Take(r);
                        }
                    }
                }
            }
        }

        return loose;
    }

    // What a failed solve's sketching.degenerate errors name of the maker's geometry.
    private static System.Collections.Generic.List<string> CollapsedIds(Step failed)
    {
        var ids = new System.Collections.Generic.List<string>();
        if (failed.Solved.TryGetInvalid(out var stopped))
        {
            foreach (var issue in stopped.Diagnostics)
            {
                if (issue.Severity == Kerf.Severity.Error && issue.Code == SketchingDiagnostics.Degenerate)
                {
                    foreach (var id in issue.Ids)
                    {
                        if (Ours(failed.Trial, id) && !ids.Contains(Head(id)))
                        {
                            ids.Add(Head(id));
                        }
                    }
                }
            }
        }

        return ids;
    }

    // Whether two directions run nearly against each other: more than 150° apart.
    private static bool Against(double ux, double uy, double vx, double vy)
    {
        var lengths = System.Math.Sqrt(ux * ux + uy * uy) * System.Math.Sqrt(vx * vx + vy * vy);
        return lengths > 0 && ux * vx + uy * vy < -0.86602540378443865 * lengths;
    }

    // What of the maker's geometry went through nothing between two answers: an arc whose start now lies against where it
    // lay from its centre (the centre passed it); a line's length, or a circle's or an arc's radius, that fell and rose
    // again, its least within a step's change of nothing or less than the stored places' precision (Kerf keeps a radius a
    // hair above nothing). A line that only turns, however fast, is never said to have gone through no length.
    private static System.Collections.Generic.List<string> WentThroughNothing(ConstrainedSketch before, ConstrainedSketch now,
        System.Collections.Generic.Dictionary<string, (double Before, double Last)> radii,
        System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<(double T, double X, double Y)>> runs, double t)
    {
        var through = new System.Collections.Generic.List<string>();
        foreach (var e in now.Entities)
        {
            if (e.IsReference || Entity(before, e.Id) is not { } was)
            {
                continue;
            }

            switch (e, was)
            {
                case (SketchArc a, SketchArc p) when Against(a.Start.X - a.Center.X, a.Start.Y - a.Center.Y, p.Start.X - p.Center.X, p.Start.Y - p.Center.Y):
                    through.Add(e.Id);
                    break;
            }

            if (e is SketchLine line && runs.TryGetValue(e.Id, out var run))
            {
                run.Add((t, line.End.X - line.Start.X, line.End.Y - line.Start.Y));
                if (run.Count > 3)
                {
                    run.RemoveAt(0);
                }

                if (run.Count == 3 && ThroughNoLength(run))
                {
                    through.Add(e.Id);
                }

                continue;
            }

            if (Round(e)?.Radius is { } size)
            {
                if (radii.TryGetValue(e.Id, out var r) && r.Last <= r.Before && r.Last < size &&
                    r.Last <= System.Math.Max(Unmoved, 2 * (size - r.Last + (r.Before - r.Last))) && !through.Contains(e.Id))
                {
                    through.Add(e.Id);
                }

                radii[e.Id] = (radii.TryGetValue(e.Id, out var had) ? had.Last : size, size);
            }
        }

        return through;
    }

    // Whether a line's length went through nothing between the first and last of three steps where the middle was the least:
    // its run (end less start) taken along the curve through the three (Lagrange's, in t), and looked at in 64 places
    // between, comes within a hundredth of its length at either end, or of a thousandth of a millimetre, of nothing. A line
    // that only turns keeps its length, and is never said to have gone through no length, however few steps it took.
    private static bool ThroughNoLength(System.Collections.Generic.List<(double T, double X, double Y)> run)
    {
        double Length((double T, double X, double Y) r) => System.Math.Sqrt(r.X * r.X + r.Y * r.Y);
        var (a, b, c) = (run[0], run[1], run[2]);
        if (!(Length(b) <= Length(a) && Length(b) < Length(c)))
        {
            return false;
        }

        var least = double.PositiveInfinity;
        for (var k = 0; k <= 64; k++)
        {
            var t = a.T + (c.T - a.T) * k / 64;
            var (wa, wb, wc) = ((t - b.T) * (t - c.T) / ((a.T - b.T) * (a.T - c.T)), (t - a.T) * (t - c.T) / ((b.T - a.T) * (b.T - c.T)),
                (t - a.T) * (t - b.T) / ((c.T - a.T) * (c.T - b.T)));
            var (x, y) = (wa * a.X + wb * b.X + wc * c.X, wa * a.Y + wb * b.Y + wc * c.Y);
            least = System.Math.Min(least, System.Math.Sqrt(x * x + y * y));
        }

        return least <= System.Math.Max(Unmoved, System.Math.Max(Length(a), Length(c)) / 100);
    }

    // Whether a line of the maker's is held, by any constraint naming both, to a model edge that is a line and has turned
    // more than 45° from where it was.
    private static bool HeldToTurnedFar(ConstrainedSketch sketch, string id, System.Collections.Generic.List<Path> paths)
    {
        foreach (var p in paths)
        {
            if (p.Shape != "line")
            {
                continue;
            }

            var (u, v) = (Unit(p.A0, p.B0), Unit(p.A1, p.B1));
            if (u.X * v.X + u.Y * v.Y >= Far)
            {
                continue;
            }

            foreach (var c in sketch.Constraints)
            {
                if (System.Linq.Enumerable.Any(c.References, r => Head(r) == id) && System.Linq.Enumerable.Any(c.References, r => Head(r) == p.Id))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // What is said of one of the maker's geometry that went through nothing, as it came out, in true words for its kind.
    private static Trouble? Through(ConstrainedSketch s, ConstrainedSketch drawn, string id)
    {
        switch (Entity(s, id), Entity(drawn, id))
        {
            case (SketchLine l, SketchLine d):
                var against = Against(l.End.X - l.Start.X, l.End.Y - l.Start.Y, d.End.X - d.Start.X, d.End.Y - d.Start.Y);
                return new Trouble(Flipped, $"{id} went through no length as the sketch followed its model edges, and now runs " +
                    $"{(against ? "the other way" : "the way it was drawn")}, from {At(l.Start)} to {At(l.End)}", [id]);
            case (SketchArc a, SketchArc d):
                // The other way round where its middle now lies against where it lay from its centre.
                var (mx, my) = (Unit(a.Center, a.Start).X + Unit(a.Center, a.End).X, Unit(a.Center, a.Start).Y + Unit(a.Center, a.End).Y);
                var (dx, dy) = (Unit(d.Center, d.Start).X + Unit(d.Center, d.End).X, Unit(d.Center, d.Start).Y + Unit(d.Center, d.End).Y);
                return new Trouble(Flipped, $"{id} closed to nothing as the sketch followed its model edges and has opened again" +
                    $"{(mx * dx + my * dy < 0 ? ", the other way round" : "")}: it now runs from {At(a.Start)} to {At(a.End)} about {At(a.Center)}", [id]);
            case (SketchCircle c, _):
                return new Trouble(Flipped, $"{id}'s radius went through nothing as the sketch followed its model edges: it is now {/*<*/Values.InWords.Alone(/*>*/Mm(c.Radius)/*<*/)/*>*/} about {At(c.Center)}", [id]);
            default:
                return null;
        }
    }

    // Whether a solve failed because part of the drawing collapsed (Kerf's sketching.degenerate).
    private static bool Collapsed(Kerf.Result<SketchSolution> solved) =>
        solved.TryGetInvalid(out var stopped) && System.Linq.Enumerable.Any(stopped.Diagnostics, i => i.Severity == Kerf.Severity.Error && i.Code == SketchingDiagnostics.Degenerate);

    // Whether Kerf's error names any of these, or its warning of the fewest it suspects can't hold together does.
    private static bool NamesAny(Kerf.Result<SketchSolution> solved, string[] ids)
    {
        if (!solved.TryGetInvalid(out var stopped))
        {
            return false;
        }

        foreach (var issue in stopped.Diagnostics)
        {
            if ((issue.Severity == Kerf.Severity.Error || issue.Code == SketchingDiagnostics.SuspectedConflict) && System.Linq.Enumerable.Any(issue.Ids, id => System.Array.IndexOf(ids, id) >= 0))
            {
                return true;
            }
        }

        return false;
    }

    // The dimensions whose value the drawing gives, measured as Kerf measures a driven one: every kind following places.
    private static bool Measurable(SketchConstraintKind kind) => kind is SketchConstraintKind.Distance or SketchConstraintKind.HorizontalDistance or
        SketchConstraintKind.VerticalDistance or SketchConstraintKind.Length or SketchConstraintKind.Radius or SketchConstraintKind.Diameter or
        SketchConstraintKind.Angle or SketchConstraintKind.SweepAngle;

    // How far any value changes over the first part h of the way.
    private static double Changes(System.Collections.Generic.Dictionary<string, (double From, double By)> values, double h)
    {
        var most = 0.0;
        foreach (var (_, v) in values)
        {
            most = System.Math.Max(most, System.Math.Abs(h * v.By));
        }

        return most;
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
        // The solve's warnings kept, as the node keeps its solution's issues.
        return said.Length == 0 ? Warned.Kept(followed.Solved).Value
            // The first's code is the refusal's; any more are said after it, each with its own.
            : throw new Refused(said[0].Code, string.Join(" ", System.Linq.Enumerable.Select(said, (f, n) => n == 0 ? $"{f.Words}." : $"{f.Words} ({f.Code}).")));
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

    // How far following had got, in words that are true: how far the point of the model edges that moves furthest had gone,
    // of how far it goes.
    private static string Gone(System.Collections.Generic.List<Path> paths, double t) =>
        $"when {Listed(Ids(paths))} had gone {Mm(Moves(paths, 0, t))} mm of the {Mm(Moves(paths, 0, 1))} mm {(paths.Count == 1 ? "it has" : "they have")} moved";

    // ----- The sketch at a step

    // The sketch at t: every entity of the maker's where it is given (the drawing as stored, where none is), but one fixed
    // whole, which is where it was fixed; every model edge followed where its path has it at t (and every other reference
    // where the sketch has it); and every constraint as the sketch has it, with the value given (none: driven). Built afresh in the sketch's
    // own order, since a reference can't be moved in place; Kerf's system depends on the ids, not the order things were
    // added, so this is the sketch the solve would be given with those positions.
    private static ConstrainedSketch Placed(ConstrainedSketch sketch, System.Collections.Generic.Dictionary<string, Guess>? at,
        System.Collections.Generic.List<Path> paths, double t, System.Func<SketchConstraint, double?> value)
    {
        var made = new ConstrainedSketch(sketch.Frame);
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
            // Its points in the order Guess.Names has them, then its sizes.
            var (p, z) = (g.Points, g.Sizes);
            made = entity switch
            {
                SketchPoint => made.Point(entity.Id, p[0]),
                SketchLine => made.Line(entity.Id, p[0], p[1]),
                SketchCircle => made.Circle(entity.Id, p[0], z[0]),
                SketchArc => made.Arc(entity.Id, p[2], p[0], p[1]),
                SketchEllipse => made.Ellipse(entity.Id, p[0], p[1], z[0]),
                SketchEllipseArc => made.EllipseArc(entity.Id, p[2], p[3], z[0], p[0], p[1]),
                SketchSpline s => made.Spline(entity.Id, p, s.Degree),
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
            var v = value(c);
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
                SketchConstraintKind.Angle => v is { } a ? made.Angle(c.Id, r[0], r[1], Angle.FromDegrees(a)) : made.Angle(c.Id, r[0], r[1]),
                SketchConstraintKind.SweepAngle => v is { } s ? made.SweepAngle(c.Id, r[0], Angle.FromDegrees(s)) : made.SweepAngle(c.Id, r[0]),
                SketchConstraintKind.MajorRadius => v is { } ma ? made.MajorRadius(c.Id, r[0], ma) : made.MajorRadius(c.Id, r[0]),
                SketchConstraintKind.MinorRadius => v is { } mi ? made.MinorRadius(c.Id, r[0], mi) : made.MinorRadius(c.Id, r[0]),
                // A pattern's or an offset's copy held to what it copies (request 36): its turn and its distance are fixed
                // values, never followed from one to another.
                SketchConstraintKind.Translated => made.Translated(c.Id, r[0], r[1], r[2], c.Multiplier),
                SketchConstraintKind.Rotated => made.Rotated(c.Id, r[0], r[1], r[2], c.Angle ?? Angle.FromDegrees(0), c.Multiplier),
                SketchConstraintKind.Offset => made.Offset(c.Id, r[0], r[1], c.Distance ?? 0, c.Ends),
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

    // Where one of the maker's entities is, or is predicted to be, as its numbers, whatever its kind: its points, in the
    // order of Names (a point's place; a line's start and end; a circle's centre; an arc's start, end and centre; an
    // ellipse's centre and the end of its major axis, an elliptical arc's start, end, centre and that end; a spline's
    // control points), then its sizes (a circle's radius, an ellipse's minor radius). Number k of a Guess is its point
    // k / 2's x (k even) or y, and past its points, a size: so which of them are left out is said the same way for each.
    private sealed record Guess(Point2D[] Points, double[] Sizes)
    {
        public static Guess Of(SketchEntity e) => e switch
        {
            SketchPoint p => new([p.Position], []),
            SketchLine l => new([l.Start, l.End], []),
            SketchCircle c => new([c.Center], [c.Radius]),
            SketchArc a => new([a.Start, a.End, a.Center], []),
            SketchEllipse el => new([el.Center, el.MajorAxisEnd], [el.MinorRadius]),
            SketchEllipseArc ea => new([ea.Start, ea.End, ea.Center, ea.MajorAxisEnd], [ea.MinorRadius]),
            SketchSpline s => new([.. s.ControlPoints], []),
            _ => throw new System.NotSupportedException($"A sketch with a {e.GetType().Name} can't follow its model edges yet."),
        };

        // Kerf's names for an entity's points, in a Guess's order.
        public static string[] Names(SketchEntity e) => e switch
        {
            SketchPoint => [""],
            SketchLine => ["start", "end"],
            SketchCircle => ["center"],
            SketchArc => ["start", "end", "center"],
            SketchEllipse => ["center", "major"],
            SketchEllipseArc => ["start", "end", "center", "major"],
            SketchSpline s => SplineNames(s.ControlPoints.Length),
            _ => [],
        };

        private static string[] SplineNames(int count)
        {
            var names = new string[count];
            for (var i = 0; i < count; i++)
            {
                names[i] = i == 0 ? "start" : i == count - 1 ? "end" : "p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return names;
        }

        // How far an entity is from this: the furthest of its points, and the change in its sizes added (a circle's centre's
        // distance and its radius's together). Over the numbers judged alone: those left out (free or loose) aren't measured.
        public double From(SketchEntity e, Left? leftOut = null)
        {
            var now = Of(e);
            var most = 0.0;
            for (var i = 0; i < Points.Length && i < now.Points.Length; i++)
            {
                var dx = leftOut?.Has(2 * i) == true ? 0 : now.Points[i].X - Points[i].X;
                var dy = leftOut?.Has(2 * i + 1) == true ? 0 : now.Points[i].Y - Points[i].Y;
                most = System.Math.Max(most, System.Math.Sqrt(dx * dx + dy * dy));
            }

            for (var j = 0; j < Sizes.Length && j < now.Sizes.Length; j++)
            {
                most += leftOut?.Has(2 * Points.Length + j) == true ? 0 : System.Math.Abs(now.Sizes[j] - Sizes[j]);
            }

            return most;
        }
    }

    // The maker's geometry in a sketch, by id: where it is, to predict from.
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

    // The prediction at t: each of the maker's points carried on from where it was at the last answers, by the curve
    // through them (Lagrange's, in t): from one, where it was; from two, the line through them; from up to five, the curve
    // of that order, which carries a turn on nearly as well as a straight move. A radius likewise, never to nothing or less.
    // What the last answer's solve reported free (kept, by entity and coordinate) isn't predicted: it starts where that
    // answer left it, carried by the step's own motion of the model edges it is tied to (carry: one step of their known
    // paths, as a rigid move, never anything drawn from past answers), or as it was where it is tied to none.
    private static System.Collections.Generic.Dictionary<string, Guess> Predicted(
        System.Collections.Generic.List<(double T, System.Collections.Generic.Dictionary<string, Guess> At)> history, double t,
        System.Collections.Generic.Dictionary<string, Left> kept, System.Func<string, Point2D, Point2D> carry)
    {
        // Every point of a guess carried by what it is tied to, its sizes as they were.
        Guess Carried(string id, Guess g)
        {
            var points = new Point2D[g.Points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                points[i] = carry(id, g.Points[i]);
            }

            return new Guess(points, g.Sizes);
        }

        var n = history.Count;
        if (n == 1)
        {
            // The first step, from the drawing, with no answer yet to say what is free: each entity carried whole by what it
            // is tied to (a ten-thousandth of a millimetre at most), so what is free doesn't start following a step behind.
            var first = new System.Collections.Generic.Dictionary<string, Guess>(System.StringComparer.Ordinal);
            foreach (var (id, g) in history[0].At)
            {
                first[id] = Carried(id, g);
            }

            return first;
        }

        // Each answer's weight at t.
        var w = new double[n];
        for (var i = 0; i < n; i++)
        {
            w[i] = 1;
            for (var j = 0; j < n; j++)
            {
                if (j != i)
                {
                    w[i] = w[i] * (t - history[j].T) / (history[i].T - history[j].T);
                }
            }
        }

        double Mix(System.Func<Guess, double> of, string id)
        {
            var sum = 0.0;
            for (var i = 0; i < n; i++)
            {
                sum += w[i] * of(history[i].At[id]);
            }

            return sum;
        }

        var predicted = new System.Collections.Generic.Dictionary<string, Guess>(System.StringComparer.Ordinal);
        foreach (var (id, g) in history[n - 1].At)
        {
            var k = kept.TryGetValue(id, out var left) && (left.All || left.Count > 0) ? left : null;
            var moved = k is null ? g : Carried(id, g);
            double Of(int index, System.Func<Guess, double> number) => k?.Has(index) == true ? number(moved) : Mix(number, id);
            var points = new Point2D[g.Points.Length];
            for (var i = 0; i < points.Length; i++)
            {
                var at = i;
                points[i] = new Point2D(Of(2 * at, e => e.Points[at].X), Of(2 * at + 1, e => e.Points[at].Y));
            }

            var sizes = new double[g.Sizes.Length];
            for (var j = 0; j < sizes.Length; j++)
            {
                var at = j;
                var r = Of(2 * points.Length + at, e => e.Sizes[at]);
                sizes[j] = r > 0 ? r : g.Sizes[at];
            }

            predicted[id] = new Guess(points, sizes);
        }

        return predicted;
    }

    // How far the furthest of the maker's entities lies from where it was predicted, but what is left out (free or loose).
    private static double Off(System.Collections.Generic.Dictionary<string, Guess> predicted, ConstrainedSketch solved,
        System.Collections.Generic.Dictionary<string, Left>? leftOut = null)
    {
        var most = 0.0;
        foreach (var e in solved.Entities)
        {
            if (!e.IsReference && predicted.TryGetValue(e.Id, out var g))
            {
                most = System.Math.Max(most, g.From(e, leftOut is not null && leftOut.TryGetValue(e.Id, out var left) ? left : null));
            }
        }

        return most;
    }

    // Which of the maker's geometry lay furthest from its prediction (more than half as far as the furthest), but what is
    // left out.
    private static string[] Furthest(System.Collections.Generic.Dictionary<string, Guess> predicted, ConstrainedSketch solved, double most,
        System.Collections.Generic.Dictionary<string, Left> leftOut)
    {
        var far = new System.Collections.Generic.List<string>();
        foreach (var e in solved.Entities)
        {
            if (!e.IsReference && predicted.TryGetValue(e.Id, out var g) && g.From(e, leftOut.TryGetValue(e.Id, out var left) ? left : null) > most / 2)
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

    // The signs Kerf keeps for a flip that have turned over since the step before: each clearly signed both then and now,
    // and the other way now; by key, in the sketch's own order.
    private static System.Collections.Generic.List<string> TurnedOver(ConstrainedSketch s, System.Collections.Generic.Dictionary<string, (double Sign, string[] Geometry)> then)
    {
        var over = new System.Collections.Generic.List<string>();
        foreach (var (key, sign, _) in TurnList(s))
        {
            if (then.TryGetValue(key, out var was) && System.Math.Abs(was.Sign) > ConstrainedSketch.Tolerance && System.Math.Abs(sign) > ConstrainedSketch.Tolerance &&
                was.Sign > 0 != sign > 0)
            {
                over.Add(key);
            }
        }

        return over;
    }

    // What turned over on an unbroken path and lies the other way now from how it was drawn, said as it now lies, in the
    // sketch's own order: each sign that turned and is now the other way from the drawing's (one that turned and turned back
    // is as drawn, and nothing is said). An arc's bulge turns two ways: at a half turn, where it says nothing, as the arc is
    // the same arc, its centre, radius and ends where they are held, only longer or shorter, and nothing in it runs the
    // other way; and where its end passes over its start, its sweep through nothing or a whole turn, which is said (counted,
    // so that one passed and passed back says nothing), as a line's going through no length is. Every other sign that turns
    // is something reversed (a line run end for end, a corner turned inside out, a joint or a mirror's two sides swapped),
    // so what is held to it may not be where it was meant to be.
    private static System.Collections.Generic.List<Trouble> Over(ConstrainedSketch s, System.Collections.Generic.Dictionary<string, (double Sign, string[] Geometry)> drawn,
        System.Collections.Generic.List<string> turned, System.Collections.Generic.Dictionary<string, int> wholeTurns, ConstrainedSketch begun,
        System.Collections.Generic.List<string> runs)
    {
        var said = new System.Collections.Generic.List<Trouble>();
        foreach (var (key, sign, geometry) in TurnList(s))
        {
            if (!turned.Contains(key))
            {
                continue;
            }

            if (key.StartsWith("arc ", System.StringComparison.Ordinal))
            {
                var id = key[4..];
                if (wholeTurns.TryGetValue(key, out var passed) && passed % 2 == 1 && s.Entity(id) is SketchArc now && begun.Entity(id) is SketchArc then)
                {
                    var through = then.SweepAngle.Degrees > 180 ? "a whole turn" : "nothing";
                    said.Add(new Trouble(Flipped, $"{id} now sweeps {Degrees(now.SweepAngle.Degrees)}°, where it was drawn sweeping {Degrees(then.SweepAngle.Degrees)}°: its end went past " +
                        $"its start, its sweep through {through}, as the sketch followed its model edges", [id]));
                    runs.Add(id);
                }

                continue;
            }

            if (!drawn.TryGetValue(key, out var was) || System.Math.Abs(sign) <= ConstrainedSketch.Tolerance || was.Sign > 0 == sign > 0)
            {
                continue;
            }

            var c = s.Constraint(key);
            var r = c.References;
            var named = Ours(s, geometry);
            string words;
            switch (c.Kind)
            {
                case SketchConstraintKind.Horizontal or SketchConstraintKind.Vertical:
                    var l = (SketchLine)s.Entity(r[0]);
                    var across = c.Kind == SketchConstraintKind.Horizontal;
                    var where = across ? (l.Start.X > l.End.X ? "to the right of" : "to the left of") : (l.Start.Y > l.End.Y ? "above" : "below");
                    words = $"{r[0]} now runs the other way from how it was drawn, its start, at {At(l.Start)}, {where} its end, at {At(l.End)}: its length went " +
                            "through nothing as the sketch followed its model edges";
                    runs.Add(r[0]);
                    break;
                case SketchConstraintKind.Parallel or SketchConstraintKind.Collinear:
                    runs.AddRange([r[0], r[1]]);
                    words = $"{r[1]} now runs {(sign > 0 ? "the same way as" : "against")} {r[0]}, where it was drawn running {(sign > 0 ? "against it" : "the same way")}: " +
                            "one of them went through nothing long as the sketch followed its model edges";
                    break;
                case SketchConstraintKind.Perpendicular:
                    runs.AddRange([r[0], r[1]]);
                    words = $"{r[1]} now crosses {r[0]} the other way from how it was drawn: one of them went through nothing long as the sketch followed its model edges";
                    break;
                case SketchConstraintKind.Coincident:
                    words = $"The corner where {Head(r[0])} and {Head(r[1])} meet, at {At(s.Position(r[0]))}, now turns the other way from how it was drawn: the two " +
                            "went through a straight line as the sketch followed its model edges";
                    break;
                case SketchConstraintKind.Tangent:
                    words = Entity(s, Head(r[0])) is SketchLine || Entity(s, Head(r[1])) is SketchLine
                        ? $"{(Entity(s, Head(r[0])) is SketchLine ? Head(r[1]) : Head(r[0]))} now curves to the other side of {(Entity(s, Head(r[0])) is SketchLine ? Head(r[0]) : Head(r[1]))} " +
                          $"where they join, at {At(s.Position(r[0]))}, from how it was drawn"
                        : $"{Head(r[0])} and {Head(r[1])} now curve {(sign > 0 ? "the same way" : "opposite ways")} where they join, at {At(s.Position(r[0]))}, where they were " +
                          $"drawn curving {(sign > 0 ? "opposite ways" : "the same way")}";
                    break;
                default: // Symmetric
                    words = $"{Head(r[0])} and {Head(r[1])} have changed sides of {r[2]} from how they were drawn, {Head(r[0])} now at {At(s.Position(r[0]))}: they met on " +
                            $"it as the sketch followed its model edges";
                    break;
            }

            said.Add(new Trouble(Flipped, words, named));
        }

        return said;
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
    // start as Kerf measures it); a horizontal or vertical distance; a driven angle's sense; a tangency's side (a circle's
    // centre from a line; two circles outside each other or one inside, and which); by its constraint's id. Not which of a
    // distance between two points' two answers, nor which crossing a point on a circle takes: they have no sign to keep.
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
                // A driven angle's sense: a driving one's is its value's, which Kerf holds (never its opposite), so where it changes
                // the maker changed the value, and nothing went across.
                case SketchConstraintKind.Angle when c.IsDriven && r.Length == 2 && IsLine(s, r[0]) && IsLine(s, r[1]):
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
        // The sketch's origin and own axes (draft 37) in words, by their names written out: this file goes into every exported
        // program as it is, which has no SketchNodes to name them.
        string Said(string id) => id switch { "origin" => "the origin", "x-axis" => "the sketch's X axis", "y-axis" => "the sketch's Y axis", _ => id };
        var named = Said(about);
        string Way(double side, bool across) => across ? (side > 0 ? "to its right" : "to its left") : (side > 0 ? "above it" : "below it");
        // Of two circles one inside the other, whether the geometry is the one inside, by which is the larger.
        bool Inside(double firstLarger) => geometry == Head(r[0]) ? firstLarger < 0 : firstLarger > 0;
        var h = c.Kind == SketchConstraintKind.HorizontalDistance;
        var words = c.Kind switch
        {
            SketchConstraintKind.Angle => $"The angle from {Said(r[0])} to {Said(r[1])} now turns the other way from how it was drawn: one of them went across the other's direction " +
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
        return new Trouble(SideChanged, words, about is "origin" or "x-axis" or "y-axis" || Entity(s, Head(about)) is null ? [geometry] : [geometry, Head(about)]);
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
    private static string Mm(double mm) => /*<*/Values.InWords.Figure(mm, /*>*/(System.Math.Round(mm, 3) + 0.0).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/;

    // An angle in words, in degrees to the hundredth, the same on every machine.
    private static string Degrees(double degrees) => (System.Math.Round(degrees, 2) + 0.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    // A point in words, in the sketch's own coordinates.
    private static string At(Point2D p) => $"({/*<*/Values.InWords.Alone(/*>*/Mm(p.X)/*<*/)/*>*/}, {/*<*/Values.InWords.Alone(/*>*/Mm(p.Y)/*<*/)/*>*/})";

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
    public static string ExportedCode() =>
        Export.ExportedSource.Nested("Kerf.Swarf.Core.Sketching.SketchFollow.cs", "SketchFollow",
            "How a sketch follows its model edges (C9, C20): Swarf's own code, as Swarf runs it.");
}
