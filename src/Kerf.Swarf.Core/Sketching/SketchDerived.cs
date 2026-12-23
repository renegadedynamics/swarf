// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever a sketch has a pattern or an offset: so the app and the exported code work out the
// copies and the offset curves by the very same code, not two copies that could drift apart. It uses only Kerf and
// System, with names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Sketching;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch's derived geometry (C20): a pattern's copies and an offset's curves. Since Kerf request 36 (Kerf
/// 0.10.0-offline.19) each is an ordinary entity of the one sketch that is solved, held to what it copies by Kerf's
/// <c>Translated</c>, <c>Rotated</c> or <c>Offset</c> (each taking exactly the copy's freedoms, so a copy adds none), so
/// it takes part in the solve: what is held to a copy can move its original, and a dimension on a copy can set a driven
/// spacing. What this works out is what a rule makes and how it is held: which copies, which pieces of an offset and how
/// they meet (its structure), and where each starts. The same working out, run again from where the solve put the
/// originals, checks the answer: a copy that isn't what its rule says, or an offset whose structure changed as the sketch
/// solved, is the sketch's error, never shown as right.
/// </summary>
public static class SketchDerived
{
    // <exported>
    /// <summary>What makes derived geometry: a pattern or an offset, by its id, and the ids of what it copies or offsets, in
    /// order (an entity's, or an earlier rule's for all it makes: a pattern's copies with what it copies, an offset's
    /// curves).</summary>
    public abstract record Rule(string Id, string[] Of);

    /// <summary>Copies in a line: <paramref name="Count"/> in all, the original the first, <paramref name="Spacing"/> apart
    /// (or, <paramref name="Whole"/>, from the first to the last), at <paramref name="Angle"/> degrees from the sketch's X,
    /// or from <paramref name="Along"/>'s direction (a line's id, start to end). A spacing of null is driven: the solve
    /// sets it, starting from <paramref name="Step"/> (one copy's step, signed along the pattern's way, where the sketch last
    /// put it: one figure, so it can never disagree with the angle or the line) or, without one, 10 mm the pattern's way.</summary>
    public sealed record Line(string Id, string[] Of, double Count, double? Spacing, double Angle = 0, string? Along = null, bool Whole = false,
        double? Step = null) : Rule(Id, Of);

    /// <summary>Copies turned about <paramref name="Center"/> (a point: <c>origin</c>, a point's id, or an entity's point,
    /// <c>c.center</c>): <paramref name="Count"/> in all, spread over <paramref name="Angle"/> degrees (360° or −360°: all the
    /// way round, evenly; less, the first and the last that far apart), counter-clockwise where positive.</summary>
    public sealed record Circle(string Id, string[] Of, double Count, string Center, double Angle = 360) : Rule(Id, Of);

    /// <summary>A chain of lines and arcs (or one circle) offset by <paramref name="Distance"/> to one side: of a closed
    /// chain <c>outside</c> or <c>inside</c>; of an open one <c>left</c> or <c>right</c>, going along it from its start.
    /// Corners the offset opens are met sharp, the lines carried on until they meet, or, <paramref name="Round"/>, rounded
    /// about the corner; corners it closes are cut where the curves meet.</summary>
    public sealed record Offset(string Id, string[] Of, double Distance, string Side, bool Round = false) : Rule(Id, Of);

    /// <summary>One piece of derived geometry: its id (<c>row[2]/hole</c>, <c>wall/bottom</c>), its kind (point, line,
    /// circle, arc, ellipse, spline), its points as Kerf takes them, its size (a circle's radius, an ellipse's minor
    /// radius), and the maker's entity it stands for (whose construction it shares).</summary>
    public sealed record Shape(string Id, string Kind, Point2D[] Points, double Size, string From);

    /// <summary>One constraint Swarf adds to hold derived geometry: its id (Swarf's own, holding <c>/[</c>, which no
    /// maker's name can), its kind (<c>translated</c>, <c>rotated</c>, <c>offset</c>, <c>coincident</c>, <c>tangent</c>,
    /// <c>radius</c>, <c>fix-at</c>, <c>fix-end</c>, <c>length</c>, <c>angle</c>), what it names, its value (a turn's step in degrees, an
    /// offset's signed distance, a length, an angle, a radius), its multiplier, and an offset's ends.</summary>
    public sealed record Tie(string Id, string Kind, string[] References, double Value = 0, int K = 0, SketchOffsetEnds Ends = SketchOffsetEnds.Moved)
    {
        /// <summary>For <c>fix-end</c>: where the point is held.</summary>
        public Point2D At { get; init; }
    }

    /// <summary>Something to be said: its code, its words, the geometry it concerns.</summary>
    public sealed record Trouble(string Code, string Words, string[] Geometry);

    /// <summary>What the rules make from where the geometry is: the shapes, in order; why not, where a rule can't (the
    /// sketch's error); and what must be said beside them (a pattern of one).</summary>
    public sealed record Derived(Shape[] Shapes, Trouble? Refused, Trouble[] Said)
    {
        /// <summary>Each line pattern's step, a line from the origin by one copy's step (<c>row/[step]</c>): never drawn,
        /// never a curve of the sketch's, there only so the copies have a step to be held by.</summary>
        public Shape[] Steps { get; init; } = [];

        /// <summary>The constraints that hold the shapes and steps, in the order they are added.</summary>
        public Tie[] Ties { get; init; } = [];
    }

    /// <summary>A sketch solved with its derived geometry: the solve (with the copies in it, or, where the rules couldn't
    /// be followed, without), the shapes it holds, why the rules couldn't be followed or the answer isn't one (the sketch's
    /// error), Swarf's words for a failed solve that names derived geometry, what must be said, and how many solves it took.</summary>
    public sealed record Solving(Kerf.Result<SketchSolution> Result, Shape[] Shapes, Trouble? Refused, Trouble[] Said, int Solves)
    {
        /// <summary>A failed solve said in Swarf's words, where Kerf's issues name a copy's hold (a fixed angle or distance a
        /// dimension would need moved, an offset past its arc's centre); null where Kerf's own words serve.</summary>
        public Trouble? Failed { get; init; }

        /// <summary>What the answer's derived geometry is and how it is held, where it agrees with its rules.</summary>
        public Derived? Built { get; init; }
    }

    /// <summary>The codes (D17): a count that isn't a whole number from 1 to 1000; a pattern of one, which copies nothing (a
    /// warning); copies that land on what they copy; what a rule copies that the sketch hasn't got, or can't copy (a model
    /// edge); a direction or a centre that can't be found; an offset of what isn't one chain of lines and arcs; an offset that
    /// collapses or crosses itself, or would come nearer the chain than its distance; a copy that isn't made now; and an
    /// offset whose structure changes as the sketch solves; and copies the solve didn't hold where their rule puts them.</summary>
    public const string Whole = "swarf.whole-number", One = "swarf.pattern-one", Same = "swarf.pattern-same", Source = "swarf.pattern-source",
                        Direction = "swarf.pattern-direction", Angle = "swarf.pattern-angle", Chain = "swarf.offset-chain",
                        Collapses = "swarf.offset-collapses", Crosses = "swarf.offset-crosses", Gone = "swarf.copy-gone",
                        Near = "swarf.offset-too-near", Changed = "swarf.offset-changed", NotHeld = "swarf.copies-not-held";

    /// <summary>The most copies a pattern makes, the original included, as a solid's pattern takes.</summary>
    public const int Most = 1000;

    /// <summary>How near a copy may come to what it copies, every point of it, before it is said to land on it: a thousandth
    /// of a millimetre, the precision a sketch's drawing is stored to.</summary>
    public const double OnItself = 1e-3;

    /// <summary>A constraint or dimension the maker holds to derived geometry: its id and what it names, as Kerf's references.</summary>
    public sealed record Hold(string Id, string[] References);

    /// <summary>How the ids of what Swarf adds are told from the maker's: they hold <c>/[</c>, which no name in a sketch may.</summary>
    public const string Own = "/[";

    /// <summary>Whether an entity or constraint id is one Swarf adds to hold derived geometry (a step, a copy's hold, a
    /// join), never the maker's.</summary>
    public static bool IsOwn(string id) => id.Contains(Own, System.StringComparison.Ordinal);

    /// <summary>A line pattern's step line's id: <c>row/[step]</c>.</summary>
    public static string StepOf(string rule) => rule + "/[step]";

    /// <summary>A line pattern's way, with a driven spacing: a fixed line through the origin its step's end is held on: <c>row/[way]</c>.</summary>
    public static string WayOf(string rule) => rule + "/[way]";

    /// <summary>Whether an entity is a pattern's step line or its way, which are never drawn, snapped to, selected or grabbed.</summary>
    public static bool IsStep(string id) => id.EndsWith("/[step]", System.StringComparison.Ordinal) || id.EndsWith("/[way]", System.StringComparison.Ordinal);

    /// <summary>The id of the constraint that holds a copy to what it copies: <c>row[2]/hole/[held]</c>.</summary>
    public static string HeldId(string copy) => copy + "/[held]";

    /// <summary>
    /// The sketch solved with its derived geometry, in one solve (C20, request 36): <paramref name="sketch"/> is the sketch
    /// without it, nor anything held to it; the derived geometry is worked out from where the sketch has what it copies and
    /// added with the constraints that hold it; <paramref name="held"/> adds what the maker holds to it; and
    /// <paramref name="solve"/> solves the whole (following its model edges, where it has them; null, a plain solve). The answer is checked by working
    /// the derived geometry out again from where the solve put the originals: where an offset's structure changed (a corner
    /// turned the other way, a piece shrunk to nothing), it is built again from there and solved once more; where it still
    /// doesn't agree, the sketch's error.
    /// </summary>
    public static Solving Solve(ConstrainedSketch sketch, System.Collections.Generic.IReadOnlyList<Rule> rules,
        System.Func<ConstrainedSketch, ConstrainedSketch> held, System.Func<ConstrainedSketch, Kerf.Result<SketchSolution>>? solve,
        System.Collections.Generic.IReadOnlyList<Hold> holds, SketchSolveOptions? again = null)
    {
        var derived = Derive(rules, sketch);
        if ((derived.Refused ?? Missing(rules, derived.Shapes, holds)) is { } refused)
        {
            // Shown without what can't be made, so the rest is seen; the rule's refusal is the sketch's error.
            return new Solving(solve is null ? sketch.Solve() : solve(sketch), derived.Shapes, refused, derived.Said, 1);
        }

        // Solved plainly where nothing is given to solve it with (the sketch follows no model edge).
        var built = held(Add(sketch, derived));
        var last = solve is null ? built.Solve() : solve(built);
        if (!last.TryGetValue(out var solution))
        {
            return new Solving(last, derived.Shapes, null, derived.Said, 1) { Failed = Explained(last) };
        }

        var (final, built2, trouble, solves) = Checked(solution, rules, derived, again);
        if (final is not null)
        {
            Made.AddOrUpdate(final, built2!.Shapes);
            Stepped.AddOrUpdate(final, built2.Steps);
            var result = ReferenceEquals(final, solution) ? last : Kerf.Result<SketchSolution>.Success(final, final.Diagnostics);
            return new Solving(result, built2.Shapes, null, derived.Said, solves) { Built = built2 };
        }

        return new Solving(last, derived.Shapes, trouble, derived.Said, solves);
    }

    /// <summary>
    /// A solution checked against its rules: the derived geometry worked out again from where the solve put the originals
    /// must be what the solve holds, piece for piece, hold for hold and point for point. Where it isn't (an offset's corner
    /// or side changed, a piece dropped out), the sketch is built again from the answer as the answer has it and solved once
    /// more, from there, with <paramref name="options"/> (asked of another answer near, where the first solve was: request
    /// 24); the solution that agrees, with how it is held and how many solves it took (1 or 2), or why none does: a hold to a
    /// piece no longer made (<c>swarf.copy-gone</c>), no answer with the shape the answer has, or a shape that won't
    /// settle (<c>swarf.offset-changed</c>).
    /// </summary>
    public static (SketchSolution? Solution, Derived? Built, Trouble? Refused, int Solves) Checked(SketchSolution solution,
        System.Collections.Generic.IReadOnlyList<Rule> rules, Derived built, SketchSolveOptions? options = null)
    {
        var again = Derive(rules, solution);
        if (again.Refused is not null)
        {
            return (null, null, again.Refused, 1);
        }

        if (Agrees(again, built, solution) is null)
        {
            return (solution, again, null, 1);
        }

        // It differs: built again from where the solve put everything, as the answer has it, and solved from there.
        var (rebuilt, gone) = Rebuilt(solution, again, rules);
        if (rebuilt is null)
        {
            return (null, null, gone, 2);
        }

        var second = options is null ? rebuilt.Solve() : rebuilt.Solve(options);
        if (!second.TryGetValue(out var two))
        {
            return (null, null, ChangedTrouble(rules, built, again, unanswered: true), 2);
        }

        // <not-exported>
        two = s_afterRebuild?.Invoke(two) ?? two;
        // </not-exported>
        var third = Derive(rules, two);
        if (third.Refused is not null)
        {
            return (null, null, third.Refused, 2);
        }

        return Agrees(third, again, two) is null ? (two, third, null, 2) : (null, null, ChangedTrouble(rules, again, third, unanswered: false), 2);
    }

    // How far a solution's derived geometry is from what its rules make from it: null where it agrees (the same shapes and
    // holds, every point within a millionth of a millimetre, or of its size); else what differs, in words. An offset's
    // signed distance isn't part of its structure: a side that flips (a loop turned the other way round) is caught by
    // where its copies are.
    private static string? Agrees(Derived wanted, Derived built, SketchSolution solution)
    {
        if (!wanted.Ties.Select(Key).SequenceEqual(built.Ties.Select(Key)) || !wanted.Shapes.Select(s => s.Id + " " + s.Kind).SequenceEqual(built.Shapes.Select(s => s.Id + " " + s.Kind)))
        {
            return "structure";
        }

        foreach (var shape in wanted.Shapes.Concat(wanted.Steps))
        {
            var e = solution.Entities.FirstOrDefault(x => x.Id == shape.Id);
            if (e is null)
            {
                return shape.Id;
            }

            var held = Of(e, shape.From);
            if (held.Points.Length != shape.Points.Length || !shape.Id.EndsWith("/[step]", System.StringComparison.Ordinal) && System.Math.Abs(held.Size - shape.Size) > Close(shape.Size) ||
                held.Points.Zip(shape.Points).Any(z => Apart(z.First, z.Second) > Close(System.Math.Max(System.Math.Abs(z.Second.X), System.Math.Abs(z.Second.Y)))))
            {
                return shape.Id;
            }
        }

        return null;

        static string Key(Tie t) => $"{t.Id} {t.Kind} {string.Join(",", t.References)} {t.K} {t.Ends}";
        static double Close(double size) => 1e-6 * System.Math.Max(1, System.Math.Abs(size));
    }

    // Why an answer couldn't be held: an offset's structure differs between where the sketch started and where it solved to,
    // said by what changed, and whether the sketch then had no answer; or, where no offset's did, a pattern's copies aren't
    // where its rule puts them.
    private static Trouble ChangedTrouble(System.Collections.Generic.IReadOnlyList<Rule> rules, Derived before, Derived after, bool unanswered)
    {
        foreach (var offset in rules.OfType<Offset>())
        {
            var prefix = offset.Id + "/";
            var was = before.Shapes.Where(s => s.Id.StartsWith(prefix, System.StringComparison.Ordinal)).Select(s => s.Id).ToList();
            var now = after.Shapes.Where(s => s.Id.StartsWith(prefix, System.StringComparison.Ordinal)).Select(s => s.Id).ToList();
            var gone = was.Except(now).ToList();
            var come = now.Except(was).ToList();
            var meets = before.Ties.Where(t => t.Id.StartsWith(prefix, System.StringComparison.Ordinal)).Select(t => t.Id + t.Ends + t.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture))
                .SequenceEqual(after.Ties.Where(t => t.Id.StartsWith(prefix, System.StringComparison.Ordinal)).Select(t => t.Id + t.Ends + t.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
            if (gone.Count == 0 && come.Count == 0 && meets)
            {
                continue;
            }

            var what = gone.Count > 0 ? $"{string.Join(", ", gone)} {(gone.Count == 1 ? "drops" : "drop")} out"
                : come.Count > 0 ? $"{string.Join(", ", come)} {(come.Count == 1 ? "comes" : "come")} in"
                : "a corner of it changes between smooth and sharp, or its side turns over";
            var then = unanswered ? $"and with that shape the sketch has no answer" : "and with that shape it changes back";
            return new Trouble(Changed, $"{offset.Id}'s shape changes as the sketch solves: from where the sketch starts to where it solves to, {what}, {then}, so Swarf can't " +
                                        $"hold one shape of it. Draw the chain nearer to where its dimensions put it, or change {offset.Id}'s distance or what is held to it",
                [offset.Id]);
        }

        var patterns = rules.Where(r => r is not Offset).Select(r => r.Id).ToList();
        return new Trouble(NotHeld, $"{string.Join(", ", patterns)}'s copies aren't where {(patterns.Count == 1 ? "its rule puts" : "their rules put")} them once the sketch is " +
                                    "solved, so Swarf won't show them: draw the sketch nearer to where its dimensions put it", [.. patterns]);
    }

    /// <summary>A solution's sketch with its derived geometry taken out and added again as <paramref name="derived"/> has it,
    /// what the maker held to it added again too; or, where something held can't be (the piece it was held to is no longer
    /// made), why, naming the hold (<c>swarf.copy-gone</c>).</summary>
    public static (ConstrainedSketch? Sketch, Trouble? Gone) Rebuilt(SketchSolution solution, Derived derived, System.Collections.Generic.IReadOnlyList<Rule> rules)
    {
        var sketch = solution.Sketch;
        var old = new System.Collections.Generic.HashSet<string>(sketch.Entities.Where(e => e.Id.Contains('/')).Select(e => e.Id), System.StringComparer.Ordinal);
        bool Names(SketchConstraint c) => c.References.Any(r => old.Contains(r.Split('.')[0]));
        var holds = sketch.Constraints.Where(c => !IsOwn(c.Id) && Names(c)).ToList();
        if (Missing(rules, derived.Shapes, [.. holds.Select(c => new Hold(c.Id, [.. c.References]))]) is { } gone)
        {
            return (null, gone);
        }

        foreach (var c in sketch.Constraints.Where(c => IsOwn(c.Id) || Names(c)).ToList())
        {
            sketch = sketch.Remove(c.Id);
        }

        foreach (var id in old)
        {
            sketch = sketch.Remove(id);
        }

        sketch = Add(sketch, derived);
        foreach (var c in holds)
        {
            sketch = Readd(sketch, c);
        }

        return (sketch, null);
    }

    /// <summary>A failed solve in Swarf's words where Kerf's issues name what holds derived geometry: a dimension or
    /// constraint that would need a pattern's angle, an offset's distance or a given spacing to move (each a value the maker
    /// sets, never one the solve can change), or an offset past its arc's centre; null where nothing of Swarf's is named.</summary>
    public static Trouble? Explained(Kerf.Result<SketchSolution> failed) => failed.TryGetInvalid(out var stopped) ? Explained(stopped) : null;

    /// <summary>As <see cref="Explained(Kerf.Result{SketchSolution})"/>, of where a failed solve stopped.</summary>
    public static Trouble? Explained(SketchSolution stopped)
    {
        var errors = stopped.Diagnostics.Where(i => i.Severity == Kerf.Severity.Error || i.Code == SketchingDiagnostics.SuspectedConflict).ToList();
        var ids = errors.SelectMany(i => i.Ids).Distinct().ToList();
        var mine = ids.Where(IsOwn).ToList();
        if (mine.Count == 0)
        {
            return null;
        }

        SketchConstraint? Held(string id) => stopped.Sketch.Constraints.FirstOrDefault(c => c.Id == id);
        static string RuleOf(string id) => id.Split('/')[0].Split('[')[0];
        var degenerate = errors.FirstOrDefault(i => i.Code == SketchingDiagnostics.Degenerate && i.Ids.Any(IsOwn));
        if (degenerate?.Ids.Select(Held).FirstOrDefault(c => c is { Kind: SketchConstraintKind.Offset }) is { } offset)
        {
            var (copy, original) = (offset.References[0], offset.References[1]);
            var rule = RuleOf(copy);
            var radius = stopped.Entities.FirstOrDefault(e => e.Id == original) switch { SketchCircle c => c.Radius, SketchArc a => Apart(a.Center, a.Start), _ => double.NaN };
            return new Trouble(degenerate.Code.Value, $"{copy} would pass through {original}'s centre: {original}'s radius comes to {N(radius)} mm as the sketch solves, and " +
                                                      $"{rule} is {N(System.Math.Abs(offset.Distance ?? 0))} mm inside it. Make {rule}'s distance less than {original}'s radius, or {original} larger",
                [rule, copy, original]);
        }

        var others = ids.Where(i => !IsOwn(i) && Held(i) is not null).ToList();
        var theirs = others.Count == 0 ? "the sketch's other constraints" : string.Join(", ", others);
        // Each pattern or offset said once, by the value of it that can't move, the most telling first: a ring's angle, an
        // offset's distance, a line's spacing (and angle), else where it puts a copy. Its step's anchor at the origin, and the
        // step itself, say nothing a maker set, so they are never the words.
        var said = new System.Collections.Generic.List<string>();
        foreach (var group in mine.GroupBy(RuleOf))
        {
            var rule = group.Key;
            string Part(string id) => id[(id.IndexOf(Own, System.StringComparison.Ordinal) + 2)..];
            var kinds = group.Select(id => (Id: id, C: Held(id), Part: Part(id))).ToList();
            string? Length(string end) => kinds.FirstOrDefault(k => k.Part == end).C is { Anchor: SketchPoint at } ? N(System.Math.Sqrt(at.Position.X * at.Position.X + at.Position.Y * at.Position.Y)) : null;
            var words = kinds.Any(k => k.C?.Kind == SketchConstraintKind.Rotated)
                    ? $"{rule}'s angle (a pattern round a circle turns its copies by an angle you set, which the solve can't change)"
                : kinds.Any(k => k.C?.Kind == SketchConstraintKind.Offset)
                    ? $"{rule}'s distance (an offset keeps the distance you set, which the solve can't change)"
                : kinds.FirstOrDefault(k => k.Part == "step]-length").C is { } length
                    ? $"{rule}'s spacing ({N(length.Distance ?? 0)} mm from one copy to the next, a value you set; leave it out, and it is driven: the solve sets it)"
                : Length("step]-end") is { } end
                    ? $"{rule}'s spacing ({end} mm from one copy to the next, a value you set; leave it out, and it is driven: the solve sets it)"
                : kinds.Any(k => k.Part is "step]-on" or "step]-angle")
                    ? $"{rule}'s angle (the way its copies run, a value you set)"
                : kinds.FirstOrDefault(k => k.C?.Kind == SketchConstraintKind.Translated).C is { } moved
                    ? $"where {rule} puts {moved.References[0]}"
                : $"how {rule} holds its copies";
            said.Add(words);
        }

        var code = errors.Select(i => i.Code.Value).FirstOrDefault(c => c != SketchingDiagnostics.SuspectedConflict.Value) ?? errors[0].Code.Value;
        return new Trouble(code, $"{theirs} can't hold with {string.Join(" and ", said)}: a copy is held where its pattern or offset puts it. Change {theirs}, " +
                                 "or the pattern's or offset's own value", [.. ids.Select(i => IsOwn(i) ? RuleOf(i) : i).Distinct()]);
    }

    // A hold to derived geometry that isn't made now (a copy past the count, an offset's curve that dropped out): said by what
    // the hold names, and which pattern's count leaves it out.
    private static Trouble? Missing(System.Collections.Generic.IReadOnlyList<Rule> rules, Shape[] shapes, System.Collections.Generic.IReadOnlyList<Hold> holds)
    {
        var made = new System.Collections.Generic.HashSet<string>(shapes.Select(s => s.Id), System.StringComparer.Ordinal);
        foreach (var hold in holds)
        {
            foreach (var reference in hold.References)
            {
                var id = reference.Split('.')[0];
                if (!id.Contains('/') || made.Contains(id))
                {
                    continue;
                }

                // The pattern that leaves it out: the first of its parts numbered past its pattern's count.
                string? why = null;
                foreach (var part in id.Split('/'))
                {
                    var open = part.IndexOf('[');
                    if (open > 0 && rules.FirstOrDefault(r => r.Id == part[..open]) is { } rule &&
                        int.TryParse(part[(open + 1)..^1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var k))
                    {
                        var count = rule switch { Line l => l.Count, Circle c => c.Count, _ => 0 };
                        if (k >= count)
                        {
                            why = $"{rule.Id}'s count is {N(count)}, so its copies are {(count >= 2 ? $"1 to {N(count - 1)}" : "none")}. Give {rule.Id} a count of " +
                                  $"{N(k + 1)} or more, or hold {hold.Id} to a copy there is, or delete it";
                            break;
                        }
                    }
                }

                var offset = rules.OfType<Offset>().FirstOrDefault(o => id.StartsWith(o.Id + "/", System.StringComparison.Ordinal));
                why ??= offset is not null
                    ? $"{offset.Id} has no such curve now (offset {N(offset.Distance)} mm, it shrinks to nothing and drops out, its neighbours meeting); its curves are " +
                      $"{string.Join(", ", shapes.Where(s => s.Id.StartsWith(offset.Id + "/", System.StringComparison.Ordinal)).Select(s => s.Id))}. Hold {hold.Id} to one of those, or delete it"
                    : "nothing in the sketch makes it. Hold it to something that is there, or delete it";
                return new Trouble(Gone, $"{hold.Id} is held to {id}, which isn't made now: {why}", [hold.Id]);
            }
        }

        return null;
    }

    // The derived geometry each solution holds, by the solution, so what reads a solution later (its faces, its points) can
    // tell a copy from what it copies.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SketchSolution, Shape[]> Made = new();

    // Each solution's line patterns' steps (their size the signed step along the pattern's way), for the snapshot.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SketchSolution, Shape[]> Stepped = new();

    /// <summary>A line pattern's step in a solution, signed along its way (its angle from the sketch's X, or from the line
    /// it runs along): what a driven spacing stores; null where the solution has none of that pattern's.</summary>
    public static double? StepOf(SketchSolution solution, string rule) =>
        Stepped.TryGetValue(solution, out var steps) && steps.FirstOrDefault(st => st.Id == StepOf(rule)) is { } step ? step.Size : null;

    /// <summary>The derived geometry a solution holds (none for a solution this didn't make).</summary>
    public static Shape[] ShapesOf(SketchSolution solution) => Made.TryGetValue(solution, out var shapes) ? shapes : [];

    /// <summary>Some of the sketch's own ids (the curves that make its faces, its points) with every piece of derived
    /// geometry in <paramref name="solution"/> that stands for one of them.</summary>
    public static System.Collections.Generic.HashSet<string> With(SketchSolution solution, System.Collections.Generic.IEnumerable<string> ids)
    {
        var own = new System.Collections.Generic.HashSet<string>(ids, System.StringComparer.Ordinal);
        foreach (var shape in ShapesOf(solution).Where(s => own.Contains(s.From)).ToList())
        {
            own.Add(shape.Id);
        }

        return own;
    }

    /// <summary>The curves of a solution that make its faces, or its open curves: those of <paramref name="ids"/>, and the
    /// derived geometry that stands for them.</summary>
    /// <remarks>Edges, not shapes: a caller that needs a modelling shape converts each (<c>(Shape)e</c>), which a cast from
    /// the interface can't do (a pattern beside an open curve, exported, threw so).</remarks>
    public static System.Collections.Generic.IEnumerable<Kerf.Topology.Edge> Curves(SketchSolution solution, string[] ids)
    {
        var kept = With(solution, ids);
        return solution.Edges(true).Where(e => kept.Contains(e.Id)).Select(e => e.Edge);
    }

    /// <summary>The solution of a sketch solved with its derived geometry; where a rule couldn't be followed, or the solve
    /// failed, an exception saying why, as the app's error does.</summary>
    public static SketchSolution Value(Solving solving)
    {
        if (solving.Refused is { } refused)
        {
            throw new Refused(refused.Code, refused.Words + ".");
        }

        if (solving.Failed is { } failed)
        {
            throw new Refused(failed.Code, failed.Words + ".");
        }

        // What the app says beside the sketch (a pattern of one), kept for the code's caller as the app shows it.
        foreach (var said in solving.Said)
        {
            Warned.Add(said.Code, said.Words + ".");
        }

        // The solve's warnings are the sketch's, kept as the node keeps its solution's issues.
        return Warned.Kept(solving.Result).Value;
    }

    /// <summary>The sketch's derived geometry, worked out from where <paramref name="sketch"/> has what it copies, as it is
    /// drawn (before it is solved).</summary>
    public static Derived Derive(System.Collections.Generic.IReadOnlyList<Rule> rules, ConstrainedSketch sketch) => Derive(rules, sketch.Entities);

    /// <summary>The sketch's derived geometry, worked out from where <paramref name="solution"/> has what it copies.</summary>
    public static Derived Derive(System.Collections.Generic.IReadOnlyList<Rule> rules, SketchSolution solution) => Derive(rules, solution.Entities);

    private static Derived Derive(System.Collections.Generic.IReadOnlyList<Rule> rules, System.Collections.Generic.IEnumerable<SketchEntity> entities)
    {
        var byId = new System.Collections.Generic.Dictionary<string, SketchEntity>(System.StringComparer.Ordinal);
        foreach (var e in entities)
        {
            byId[e.Id] = e;
        }

        SketchEntity? Entity(string id) => byId.TryGetValue(id, out var e) ? e : null;
        Point2D? Point(string reference)
        {
            if (reference == "origin")
            {
                return new Point2D(0, 0);
            }

            var dot = reference.IndexOf('.');
            var entity = Entity(dot < 0 ? reference : reference[..dot]);
            return entity is null ? null
                : dot < 0 ? entity is SketchPoint p ? p.Position : null
                : PointsOf(Of(entity, entity.Id)).TryGetValue(reference[(dot + 1)..], out var q) ? q : null;
        }

        return Derive(rules, Entity, Point);
    }

    /// <summary>The sketch's derived geometry, worked out from what <paramref name="entity"/> and <paramref name="point"/>
    /// find where they are now.</summary>
    public static Derived Derive(System.Collections.Generic.IReadOnlyList<Rule> rules, System.Func<string, SketchEntity?> entity,
        System.Func<string, Point2D?> point)
    {
        var shapes = new System.Collections.Generic.List<Shape>();
        var byId = new System.Collections.Generic.Dictionary<string, Shape>(System.StringComparer.Ordinal);
        // What each rule stands for when another names it: a pattern, what it copies and its copies; an offset, its curves.
        var whole = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>>(System.StringComparer.Ordinal);
        var said = new System.Collections.Generic.List<Trouble>();
        var steps = new System.Collections.Generic.List<Shape>();
        var ties = new System.Collections.Generic.List<Tie>();
        foreach (var rule in rules)
        {
            var (sources, refused) = Sources(rule, whole, byId, entity);
            if (refused is not null)
            {
                return new Derived([.. shapes], refused, [.. said]);
            }

            var (made, problem) = rule switch
            {
                Line line => Copies(line, sources!, Step(line, entity, byId, steps, ties), ties),
                Circle circle => Copies(circle, sources!, Turn(circle, point, byId), ties),
                Offset offset => Offsetting(offset, sources!, ties),
                _ => (null, null),
            };
            if (problem is not null)
            {
                return new Derived([.. shapes], problem, [.. said]);
            }

            if (rule is not Offset && made!.Count == 0)
            {
                said.Add(new Trouble(One, $"{rule.Id} has a count of 1, so it is what it copies alone: it makes no copies", [rule.Id]));
            }

            foreach (var shape in made!)
            {
                shapes.Add(shape);
                byId[shape.Id] = shape;
            }

            whole[rule.Id] = rule is Offset ? [.. made.Select(s => s.Id)] : [.. sources!.Select(s => s.Id), .. made.Select(s => s.Id)];
        }

        return new Derived([.. shapes], null, [.. said]) { Steps = [.. steps], Ties = [.. ties] };
    }

    /// <summary>The sketch with the derived geometry added, each piece where it is worked out as a start for the solve, and
    /// the constraints that hold it (a copy's to what it copies; an offset's joins; a step's place, length and angle), so
    /// each piece adds no freedom but a driven spacing's one.</summary>
    public static ConstrainedSketch Add(ConstrainedSketch sketch, Derived derived)
    {

        // A pattern round the sketch's origin turns about it: given to the solve where nothing else named it.
        if (derived.Ties.Any(t => t.Kind == "rotated" && t.References[2] == "origin") && !sketch.Contains("origin"))
        {
            sketch = sketch.Point("origin", new Point2D(0, 0)).Reference("origin");
        }

        foreach (var shape in derived.Steps.Concat(derived.Shapes))
        {
            sketch = shape.Id.EndsWith("/[way]", System.StringComparison.Ordinal) ? AddFixed(sketch, shape) : Add(sketch, shape);
        }

        foreach (var t in derived.Ties)
        {
            var r = t.References;
            sketch = t.Kind switch
            {
                "translated" => sketch.Translated(t.Id, r[0], r[1], r[2], t.K),
                "rotated" => sketch.Rotated(t.Id, r[0], r[1], r[2], Kerf.Geometry.Angle.FromDegrees(t.Value), t.K),
                "offset" => sketch.Offset(t.Id, r[0], r[1], t.Value, t.Ends),
                "coincident" => sketch.Coincident(t.Id, r[0], r[1]),
                "on" => sketch.On(t.Id, r[0], r[1]),
                "tangent" => sketch.Tangent(t.Id, r[0], r[1]),
                "radius" => sketch.Radius(t.Id, r[0], t.Value),
                "fix-at" => sketch.Fix(t.Id, r[0], new Point2D(0, 0)),
                "fix-end" => sketch.Fix(t.Id, r[0], t.At),
                "length" => sketch.Length(t.Id, r[0], t.Value),
                "angle" => sketch.Angle(t.Id, r[0], r[1], Kerf.Geometry.Angle.FromDegrees(t.Value)),
                _ => throw new System.ArgumentException($"Swarf adds no constraint of the kind {t.Kind}.", nameof(derived)),
            };
        }

        return sketch;
    }

    /// <summary>A derived shape as an entity of the sketch, drawn where it is worked out (the solve's start).</summary>
    public static ConstrainedSketch Add(ConstrainedSketch sketch, Shape shape)
    {
        var p = shape.Points;
        return shape.Kind switch
        {
            "point" => sketch.Point(shape.Id, p[0]),
            "line" => sketch.Line(shape.Id, p[0], p[1]),
            "circle" => sketch.Circle(shape.Id, p[0], shape.Size),
            "arc" => sketch.Arc(shape.Id, p[0], p[1], p[2]),
            "ellipse" => sketch.Ellipse(shape.Id, p[0], p[1], shape.Size),
            _ => sketch.Spline(shape.Id, p, System.Math.Min(3, p.Length - 1)),
        };
    }

    /// <summary>A shape as Kerf's reference geometry (fixed, counting no freedom): a tool's preview of what a rule will make.</summary>
    public static ConstrainedSketch AddFixed(ConstrainedSketch sketch, Shape shape) => Add(sketch, shape).Reference(shape.Id);

    // A constraint added again as Kerf made it: its kind, its references, its value (driven where it was). Every kind is
    // named, the copies' three too, so a kind Kerf adds is refused by name here until it is handled, never added as another.
    private static ConstrainedSketch Readd(ConstrainedSketch s, SketchConstraint c)
    {
        var (id, r) = (c.Id, c.References);
        var v = c.IsDriven ? null : c.Distance ?? c.Angle?.Degrees;
        return c.Kind switch
        {
            SketchConstraintKind.Coincident => s.Coincident(id, r[0], r[1]),
            SketchConstraintKind.On => s.On(id, r[0], r[1], c.WithinEnds),
            SketchConstraintKind.Horizontal => r.Length == 1 ? s.Horizontal(id, r[0]) : s.Horizontal(id, r[0], r[1]),
            SketchConstraintKind.Vertical => r.Length == 1 ? s.Vertical(id, r[0]) : s.Vertical(id, r[0], r[1]),
            SketchConstraintKind.Parallel => s.Parallel(id, r[0], r[1]),
            SketchConstraintKind.Perpendicular => s.Perpendicular(id, r[0], r[1]),
            SketchConstraintKind.Collinear => s.Collinear(id, r[0], r[1]),
            SketchConstraintKind.Tangent => s.Tangent(id, r[0], r[1]),
            SketchConstraintKind.Equal => s.Equal(id, r[0], r[1]),
            SketchConstraintKind.Concentric => s.Concentric(id, r[0], r[1]),
            SketchConstraintKind.Midpoint => s.Midpoint(id, r[0], r[1]),
            SketchConstraintKind.Symmetric => s.Symmetric(id, r[0], r[1], r[2]),
            SketchConstraintKind.Fix => c.Anchor is SketchPoint at ? s.Fix(id, r[0], at.Position) : s.Fix(id, r[0]),
            SketchConstraintKind.Distance => v is { } d ? s.Distance(id, r[0], r[1], d) : s.Distance(id, r[0], r[1]),
            SketchConstraintKind.HorizontalDistance => v is { } h ? s.HorizontalDistance(id, r[0], r[1], h) : s.HorizontalDistance(id, r[0], r[1]),
            SketchConstraintKind.VerticalDistance => v is { } u ? s.VerticalDistance(id, r[0], r[1], u) : s.VerticalDistance(id, r[0], r[1]),
            SketchConstraintKind.Length => v is { } l ? s.Length(id, r[0], l) : s.Length(id, r[0]),
            SketchConstraintKind.Radius => v is { } q ? s.Radius(id, r[0], q) : s.Radius(id, r[0]),
            SketchConstraintKind.Diameter => v is { } dd ? s.Diameter(id, r[0], dd) : s.Diameter(id, r[0]),
            SketchConstraintKind.Angle => v is { } a ? s.Angle(id, r[0], r[1], Kerf.Geometry.Angle.FromDegrees(a)) : s.Angle(id, r[0], r[1]),
            SketchConstraintKind.SweepAngle => v is { } w ? s.SweepAngle(id, r[0], Kerf.Geometry.Angle.FromDegrees(w)) : s.SweepAngle(id, r[0]),
            SketchConstraintKind.MajorRadius => v is { } m ? s.MajorRadius(id, r[0], m) : s.MajorRadius(id, r[0]),
            SketchConstraintKind.MinorRadius => v is { } n ? s.MinorRadius(id, r[0], n) : s.MinorRadius(id, r[0]),
            SketchConstraintKind.Translated => s.Translated(id, r[0], r[1], r[2], c.Multiplier),
            SketchConstraintKind.Rotated => s.Rotated(id, r[0], r[1], r[2], c.Angle ?? Kerf.Geometry.Angle.FromDegrees(0), c.Multiplier),
            SketchConstraintKind.Offset => s.Offset(id, r[0], r[1], c.Distance ?? 0, c.Ends),
            _ => throw new System.NotSupportedException($"A sketch with a {c.Kind} constraint can't be built again yet."),
        };
    }

    // ----- What a rule copies

    private sealed record Copied(string Id, Shape Shape);

    private static (System.Collections.Generic.List<Copied>? Sources, Trouble? Refused) Sources(Rule rule,
        System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<string>> whole,
        System.Collections.Generic.Dictionary<string, Shape> derived, System.Func<string, SketchEntity?> entity)
    {
        var ids = new System.Collections.Generic.List<string>();
        foreach (var of in rule.Of)
        {
            ids.AddRange(whole.TryGetValue(of, out var all) ? all : [of]);
        }

        if (ids.Count == 0)
        {
            return (null, new Trouble(Source, $"{rule.Id} has nothing to copy: give it geometry of the sketch", [rule.Id]));
        }

        var sources = new System.Collections.Generic.List<Copied>();
        var seen = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!seen.Add(id))
            {
                return (null, new Trouble(Source, $"{rule.Id} is given {id} twice (it may be part of something else it is given): give each thing once", [rule.Id, id]));
            }

            if (derived.TryGetValue(id, out var shape))
            {
                sources.Add(new Copied(id, shape));
                continue;
            }

            var e = entity(id);
            if (e is null)
            {
                return (null, new Trouble(Source, $"{rule.Id} copies {id}, which isn't in the sketch", [rule.Id]));
            }

            // A model edge is the model's, held where the model puts it: a copy of it would be the maker's, unheld by anything.
            if (e.IsReference && !id.Contains('/'))
            {
                return (null, new Trouble(Source, $"{id} is an edge of the model, which {rule.Id} can't copy: it is where the model puts it, and a copy of it " +
                                                  "would be held by nothing. Draw over it, held to it, and copy that", [rule.Id, id]));
            }

            sources.Add(new Copied(id, Of(e, id)));
        }

        return (sources, null);
    }

    // An entity as a shape, its points as Kerf takes them.
    private static Shape Of(SketchEntity e, string from) => e switch
    {
        SketchPoint p => new Shape(e.Id, "point", [p.Position], 0, from),
        SketchLine l => new Shape(e.Id, "line", [l.Start, l.End], 0, from),
        SketchCircle c => new Shape(e.Id, "circle", [c.Center], c.Radius, from),
        SketchArc a => new Shape(e.Id, "arc", [a.Center, a.Start, a.End], 0, from),
        SketchEllipse el => new Shape(e.Id, "ellipse", [el.Center, el.MajorAxisEnd], el.MinorRadius, from),
        SketchSpline s => new Shape(e.Id, "spline", [.. s.ControlPoints], 0, from),
        _ => new Shape(e.Id, "curve", [], 0, from),
    };

    // A shape's named points, as Kerf names them.
    private static System.Collections.Generic.Dictionary<string, Point2D> PointsOf(Shape s)
    {
        var named = new System.Collections.Generic.Dictionary<string, Point2D>(System.StringComparer.Ordinal);
        string[] names = s.Kind switch
        {
            "line" => ["start", "end"],
            "circle" => ["center"],
            "arc" => ["center", "start", "end"],
            "ellipse" => ["center", "major"],
            "spline" => [.. s.Points.Select((_, i) => i == 0 ? "start" : i == s.Points.Length - 1 ? "end" : "p" + i.ToString(System.Globalization.CultureInfo.InvariantCulture))],
            _ => [],
        };
        for (var i = 0; i < names.Length && i < s.Points.Length; i++)
        {
            named[names[i]] = s.Points[i];
        }

        return named;
    }

    // ----- Patterns

    // How a pattern moves its copy k from what it copies, and how copy k is held to what it copies in the solve; or why it
    // can't be found.
    private sealed record Motion(System.Func<int, System.Func<Point2D, Point2D>>? Copy, Trouble? Refused, System.Func<string, string, int, Tie>? Hold = null);

    private static Motion Step(Line line, System.Func<string, SketchEntity?> entity, System.Collections.Generic.Dictionary<string, Shape> derived,
        System.Collections.Generic.List<Shape> steps, System.Collections.Generic.List<Tie> ties)
    {
        var (dx, dy) = (1.0, 0.0);
        if (line.Along is { } along)
        {
            var shape = derived.TryGetValue(along, out var d) ? d : entity(along) is { } e ? Of(e, along) : null;
            if (shape is not { Kind: "line" } || Apart(shape.Points[0], shape.Points[1]) <= ConstrainedSketch.Tolerance)
            {
                return new Motion(null, new Trouble(Direction, $"{line.Id} runs along {along}, which isn't a line of the sketch with a length: give it a line to run along, or none " +
                                                               "(it then runs at its angle from the sketch's X)", [line.Id]));
            }

            var length = Apart(shape.Points[0], shape.Points[1]);
            (dx, dy) = ((shape.Points[1].X - shape.Points[0].X) / length, (shape.Points[1].Y - shape.Points[0].Y) / length);
        }

        // The pattern's way, and one copy's step signed along it: as given (Whole, a part of it); driven, where the solve has
        // put the step (projected on the way), else where the sketch last put it, else 10 mm. One figure along the way, so
        // the step can never point another way than the angle and the line say.
        var (c, s) = (Cos(line.Angle), Sin(line.Angle));
        var (ux, uy) = (dx * c - dy * s, dx * s + dy * c);
        var id = StepOf(line.Id);
        double? given = line.Spacing is { } spacing ? (line.Whole ? (line.Count > 1 ? spacing / (line.Count - 1) : 0) : spacing) : null;
        // A stored step of nothing is no start (the copies would lie on what they copy before anything holds them): it
        // starts as with none.
        var stored = line.Step is { } kept && System.Math.Abs(kept) >= OnItself ? kept : 10;
        var signed = given ?? (entity(id) is SketchLine solved ? (solved.End.X - solved.Start.X) * ux + (solved.End.Y - solved.Start.Y) * uy : stored);
        var (vx, vy) = (signed * ux, signed * uy);
        steps.Add(new Shape(id, "line", [new Point2D(0, 0), new Point2D(vx, vy)], signed, ""));
        ties.Add(new Tie(id + "-at", "fix-at", [id + ".start"], 0, 0));
        if (given is not null && line.Along is null)
        {
            // Spacing and angle both given, from the sketch's X: the step is a fixed vector, its end held where it is (two
            // linear equations, where a length and an angle would read the step's direction through its length, which
            // weighs the answer's nearness to others needlessly: request 24).
            ties.Add(new Tie(id + "-end", "fix-end", [id + ".end"], vx, 0) { At = new Point2D(vx, vy) });
        }
        else if (line.Along is null)
        {
            // A driven spacing at an angle from the sketch's X: the step's end held on a fixed line through the origin that
            // way (one linear equation), the spacing free along it, either side.
            var way = WayOf(line.Id);
            steps.Add(new Shape(way, "line", [new Point2D(0, 0), new Point2D(ux, uy)], 0, ""));
            ties.Add(new Tie(id + "-on", "on", [id + ".end", way]));
        }
        else
        {
            // Along a line the solve may turn: the step held at its angle from it (turned half round where the step runs
            // back along the way), and at its length where that is given.
            if (given is not null)
            {
                ties.Add(new Tie(id + "-length", "length", [id], System.Math.Abs(signed)));
            }

            var angle = signed < 0 ? line.Angle + 180 : line.Angle;
            ties.Add(new Tie(id + "-angle", "angle", [line.Along, id], ((angle % 360) + 360) % 360));
        }

        return new Motion(k => p => new Point2D(p.X + k * vx, p.Y + k * vy), null, (copy, original, k) => new Tie(HeldId(copy), "translated", [copy, original, id], 0, k));
    }

    private static Motion Turn(Circle circle, System.Func<string, Point2D?> point, System.Collections.Generic.Dictionary<string, Shape> derived)
    {
        var dot = circle.Center.IndexOf('.');
        Point2D? centre = dot > 0 && derived.TryGetValue(circle.Center[..dot], out var d) && PointsOf(d).TryGetValue(circle.Center[(dot + 1)..], out var q) ? q
            : derived.TryGetValue(circle.Center, out var p) && p.Kind == "point" ? p.Points[0]
            : point(circle.Center);
        if (centre is not { } at)
        {
            return new Motion(null, new Trouble(Direction, $"{circle.Id} turns about {circle.Center}, which isn't a point of the sketch: give it a point to turn about " +
                                                           "(the sketch's origin, a point, a circle's centre)", [circle.Id]));
        }

        if (!double.IsFinite(circle.Angle) || System.Math.Abs(circle.Angle) > 360)
        {
            return new Motion(null, new Trouble(Angle, $"{circle.Id}'s angle is {N(circle.Angle)}°: give one from −360° to 360° (all the way round is 360°)", [circle.Id]));
        }

        var full = System.Math.Abs(circle.Angle) == 360;
        var step = full ? circle.Angle / circle.Count : circle.Count > 1 ? circle.Angle / (circle.Count - 1) : 0;
        return new Motion(k => p =>
        {
            var (c, s) = (Cos(k * step), Sin(k * step));
            var (x, y) = (p.X - at.X, p.Y - at.Y);
            return new Point2D(at.X + x * c - y * s, at.Y + x * s + y * c);
        }, null, (copy, original, k) => new Tie(HeldId(copy), "rotated", [copy, original, circle.Center], step, k));
    }

    private static (System.Collections.Generic.List<Shape>? Made, Trouble? Refused) Copies(Rule rule, System.Collections.Generic.List<Copied> sources, Motion motion,
        System.Collections.Generic.List<Tie> ties)
    {
        var count = rule switch { Line l => l.Count, Circle c => c.Count, _ => 1 };
        if (!double.IsFinite(count) || count != System.Math.Floor(count) || count < 1 || count > Most)
        {
            return (null, new Trouble(Whole, $"{rule.Id}'s count must be a whole number from 1 to {Most}, what it copies included; it is {N(count)}", [rule.Id]));
        }

        if (motion.Refused is not null)
        {
            return (null, motion.Refused);
        }

        var made = new System.Collections.Generic.List<Shape>();
        for (var k = 1; k < (int)count; k++)
        {
            var move = motion.Copy!(k);
            var onItself = true;
            foreach (var source in sources)
            {
                var points = source.Shape.Points.Select(move).ToArray();
                onItself &= points.Zip(source.Shape.Points).All(z => Apart(z.First, z.Second) <= OnItself);
                var copy = $"{rule.Id}[{k.ToString(System.Globalization.CultureInfo.InvariantCulture)}]/{source.Id}";
                made.Add(new Shape(copy, source.Shape.Kind, points, source.Shape.Size, source.Shape.From));
                ties.Add(motion.Hold!(copy, source.Id, k));
            }

            if (onItself)
            {
                return (null, new Trouble(Same, rule is Line { Spacing: null }
                    ? $"{rule.Id}'s copy {k} lands on what it copies: its spacing is driven, and what is held to its copies drives it to nothing, so the copies would lie on top " +
                      "of one another. Change what holds its copies, or give it a spacing"
                    : rule is Line
                    ? $"{rule.Id}'s copy {k} lands on what it copies, so the copies would lie on top of one another: give it a spacing of more than a thousandth of a millimetre (the drawing's own precision)"
                    : $"{rule.Id}'s copy {k} lands on what it copies (it is turned about its own centre, or not turned), so the copies would lie on top of one another: " +
                      "turn it about a point away from its middle, or give it an angle", [rule.Id]));
            }
        }

        return (made, null);
    }

    // ----- Offsets

    // A piece of a chain as it is gone along: a line from A to B, or an arc about C of radius R from A to B, counter-clockwise
    // or not, and the id it comes from.
    private sealed record Piece(string Id, bool Arc, Point2D A, Point2D B, Point2D C, double R, bool Ccw, string From);

    // A piece of an offset as it is made: its name (the piece's, or two pieces' for the arc about their corner), what it was,
    // its carrier, and which piece of the chain it offsets (−1 for a corner's arc).
    private sealed record Item(string Name, Piece Was, Piece Carrier, int Source, string? Corner = null);

    private static (System.Collections.Generic.List<Shape>? Made, Trouble? Refused) Offsetting(Offset offset, System.Collections.Generic.List<Copied> sources,
        System.Collections.Generic.List<Tie> ties)
    {
        if (!double.IsFinite(offset.Distance) || offset.Distance <= 0)
        {
            return (null, new Trouble(Collapses, $"{offset.Id}'s distance must be more than 0; it is {N(offset.Distance)} mm", [offset.Id]));
        }

        var (made, problem) = Offsetting(offset, sources, offset.Distance, ties);
        if (problem is null || problem.Code is not (Collapses or Crosses or Near))
        {
            return (made, problem);
        }

        // How far would work: the largest distance that neither collapses nor crosses, found by halving, said to the
        // thousandth of a millimetre below it.
        var (low, high) = (0.0, offset.Distance);
        for (var k = 0; k < 48; k++)
        {
            var middle = (low + high) / 2;
            if (Offsetting(offset, sources, middle, null).Refused is null)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        var most = System.Math.Floor(low * 1000) / 1000;
        var advice = most > 0 ? $": at most {/*<*/Values.InWords.CutDown(/*>*/N(most)/*<*/)/*>*/} mm would work" : ": no distance would work, as the chain itself crosses or is too tight";
        return (null, problem with { Words = problem.Words + advice });
    }

    private static (System.Collections.Generic.List<Shape>? Made, Trouble? Refused) Offsetting(Offset offset, System.Collections.Generic.List<Copied> sources, double d,
        System.Collections.Generic.List<Tie>? ties)
    {
        var id = offset.Id;
        if (sources.Any(s => s.Shape.Kind is not ("line" or "arc" or "circle")))
        {
            var other = sources.First(s => s.Shape.Kind is not ("line" or "arc" or "circle"));
            return (null, new Trouble(Chain, $"{id} offsets lines, arcs and circles, and {other.Id} is {(other.Shape.Kind is "ellipse" ? "an" : "a")} {other.Shape.Kind}: " +
                                             "an offset of it isn't a curve the sketch can hold exactly", [id, other.Id]));
        }

        if (sources.Any(s => s.Shape.Kind == "circle"))
        {
            if (sources.Count > 1)
            {
                return (null, new Trouble(Chain, $"{id} offsets one chain, and a circle is a chain of its own: offset it alone", [id]));
            }

            var circle = sources[0].Shape;
            var radius = offset.Side == "inside" ? circle.Size - d : circle.Size + d;
            if (offset.Side is not ("inside" or "outside"))
            {
                return (null, new Trouble(Chain, $"{id} offsets a circle, which closes on itself: give its side as outside or inside", [id]));
            }

            if (radius <= ConstrainedSketch.Tolerance)
            {
                return (null, new Trouble(Collapses, $"{id} collapses: {sources[0].Id}'s radius is {N(circle.Size)} mm, so an offset {N(d)} mm inside it has nothing left", [id]));
            }

            // Kerf's offset is to the left as a circle runs, counter-clockwise: inwards for a distance more than nothing.
            ties?.Add(new Tie(HeldId($"{id}/{sources[0].Id}"), "offset", [$"{id}/{sources[0].Id}", sources[0].Id], offset.Side == "inside" ? d : -d));
            return ([new Shape($"{id}/{sources[0].Id}", "circle", [circle.Points[0]], radius, circle.From)], null);
        }

        var (pieces, closed, chainProblem) = Chained(id, sources);
        if (chainProblem is not null)
        {
            return (null, chainProblem);
        }

        if (closed ? offset.Side is not ("outside" or "inside") : offset.Side is not ("left" or "right"))
        {
            return (null, new Trouble(Chain, closed
                ? $"{id} offsets a chain that closes on itself: give its side as outside or inside"
                : $"{id} offsets an open chain: give its side as left or right, going along it from its start", [id]));
        }

        // Which way is out: a chain gone round counter-clockwise has its outside on its right.
        var left = closed ? (Area(pieces!) > 0) == (offset.Side == "inside") : offset.Side == "left";
        var s = left ? 1.0 : -1.0;
        // Each piece offset whole, as its carrier (its line, or its circle at the new radius); an arc offset to nothing is
        // gone from the start.
        var carriers = new Piece?[pieces!.Count];
        for (var i = 0; i < pieces.Count; i++)
        {
            var p = pieces[i];
            if (!p.Arc)
            {
                var length = Apart(p.A, p.B);
                var (nx, ny) = (-(p.B.Y - p.A.Y) / length, (p.B.X - p.A.X) / length);
                carriers[i] = p with { A = new Point2D(p.A.X + s * d * nx, p.A.Y + s * d * ny), B = new Point2D(p.B.X + s * d * nx, p.B.Y + s * d * ny) };
                continue;
            }

            // Gone round counter-clockwise, its left is towards its centre.
            var r = p.Ccw ? p.R - s * d : p.R + s * d;
            carriers[i] = r <= ConstrainedSketch.Tolerance ? null : p with { R = r, A = Toward(p.C, p.A, r), B = Toward(p.C, p.B, r) };
        }

        // The offset's pieces in order: each piece's carrier and, rounding, an arc of the distance about each corner the offset
        // opens, from one curve's end to the next one's start. From here a corner's arc is a piece like any other, kept against
        // itself as it was made: so past a feature smaller than the distance it drops out or is cut as a curve's offset is.
        var items = new System.Collections.Generic.List<Item>();
        for (var i = 0; i < pieces.Count; i++)
        {
            if (carriers[i] is not { } carrier)
            {
                continue;
            }

            items.Add(new Item(pieces[i].Id, pieces[i], carrier, i));
            var k = (i + 1) % pieces.Count;
            if (!offset.Round || !closed && i == pieces.Count - 1 || carriers[k] is not { } next || Apart(carrier.B, next.A) <= ConstrainedSketch.Tolerance)
            {
                continue;
            }

            var at = pieces[i].B;
            var (ta, tb) = (Tangent(pieces[i], end: true), Tangent(pieces[k], end: false));
            if (s * (ta.X * tb.Y - ta.Y * tb.X) < 0)
            {
                var ccw = (carrier.B.X - at.X) * (next.A.Y - at.Y) - (carrier.B.Y - at.Y) * (next.A.X - at.X) > 0;
                var arc = new Piece($"{pieces[i].Id}_{pieces[k].Id}", true, carrier.B, next.A, at, d, ccw, pieces[i].From);
                items.Add(new Item(arc.Id, arc, arc, -1, pieces[i].Id + (pieces[i].Ccw ? ".end" : ".start")));
            }
        }

        // A piece that shrinks to nothing drops out and its neighbours meet, as a planar offset does past a corner smaller than
        // the distance (a chamfer, a fillet's arc, a notch's side, a corner's arc); again until every piece left keeps its way.
        // An open chain's end piece can't drop: what would bound its offset there is the chain's end point, not a curve, so
        // that is refused as a collapse, with the most that works.
        var live = items;
        System.Collections.Generic.List<Piece> trimmed;
        while (true)
        {
            if (live.Count == 0 || closed && live.Count < 2)
            {
                return (null, new Trouble(Collapses, $"{id} collapses: offset {N(d)} mm, {(live.Count == 0 ? "nothing is left of it" : "its whole loop shrinks to nothing")}", [id]));
            }

            var endGone = !closed && (live[0].Source != 0 || live[^1].Source != pieces.Count - 1);
            // <not-exported>
            endGone &= !s_withoutTheEndRule;
            // </not-exported>
            if (endGone)
            {
                var end = live[0].Source != 0 ? pieces[0].Id : pieces[^1].Id;
                return (null, new Trouble(Collapses, $"{id} collapses at {end}, an end of its chain: offset {N(d)} mm, nothing is left of {end}, " +
                                                     "and an open chain's offset keeps both its ends", [id]));
            }

            trimmed = [.. live.Select(x => x.Carrier)];
            var joints = closed ? live.Count : live.Count - 1;
            for (var j = 0; j < joints; j++)
            {
                var next = (j + 1) % live.Count;
                var (a, b) = (live[j].Carrier, live[next].Carrier);
                if (Apart(a.B, b.A) <= ConstrainedSketch.Tolerance)
                {
                    continue; // the chain runs on smoothly here, or a corner's arc takes it on, and so does its offset
                }

                if (Meeting(a, b, Mid(a.B, b.A)) is not { } meet)
                {
                    return (null, new Trouble(Collapses, $"{id} collapses at the corner of {live[j].Name} and {live[next].Name}: offset {N(d)} mm, they no longer meet", [id]));
                }

                trimmed[j] = trimmed[j] with { B = meet };
                trimmed[next] = trimmed[next] with { A = meet };
            }

            // Each piece must keep its way: a line still running as it did, with a length; an arc still going round as it did.
            var dropped = live.Where((x, j) =>
            {
                var (was, now) = (x.Was, trimmed[j]);
                return !(was.Arc
                    ? Sweep(now) is var sweep && sweep > 1e-9 && System.Math.Abs(sweep - Sweep(was)) < System.Math.PI
                    : (now.B.X - now.A.X) * (was.B.X - was.A.X) + (now.B.Y - now.A.Y) * (was.B.Y - was.A.Y) > 0 && Apart(now.A, now.B) > ConstrainedSketch.Tolerance);
            }).ToList();
            if (dropped.Count == 0)
            {
                break;
            }

            live = [.. live.Where(x => !dropped.Contains(x))];
        }

        var all = live.Select((x, j) => trimmed[j] with { Id = $"{id}/{x.Name}" }).ToList();

        // A closed loop left with nothing inside it (its sides met on one another) is gone too.
        if (closed && (Area(all) is var inside && (inside * Area(pieces) <= 0 || System.Math.Abs(inside) <= 1e-6)))
        {
            return (null, new Trouble(Collapses, $"{id} collapses: offset {N(d)} mm, its loop has nothing left inside it", [id]));
        }

        if (Crossing(all, closed) is { } crossing)
        {
            return (null, new Trouble(Crosses, $"{id} crosses itself, where {crossing.A} meets {crossing.B}: offset {N(d)} mm, the chain's sides run into each other", [id]));
        }

        if (Kept(id, live, all, pieces, d) is { } near)
        {
            return (null, near);
        }

        var made = new System.Collections.Generic.List<Shape>();
        foreach (var p in all)
        {
            made.Add(p.Arc
                ? new Shape(p.Id, "arc", p.Ccw ? [p.C, p.A, p.B] : [p.C, p.B, p.A], 0, p.From)
                : new Shape(p.Id, "line", p.Ccw ? [p.A, p.B] : [p.B, p.A], 0, p.From));
        }

        if (ties is not null)
        {
            Held(ties, live, all, pieces, closed, s, d);
        }

        return (made, null);
    }

    // How an offset's pieces are held in the solve (request 36), each adding no freedom: a piece of the chain's copy by Kerf's
    // Offset, its distance signed to the side as the piece itself runs (a line start to end, an arc counter-clockwise); where
    // two copies meet smoothly their ends are the originals' moved along the normal (Moved), and meet with nothing more;
    // where the offset carries them on to a corner, or cuts them where they cross, each end is held only on its curve
    // (Meets) and the two joined; a corner's arc is joined to its neighbours at both ends and held about its corner, by a
    // tangency where both neighbours' ends are fixed, else by its centre (and, joined to two free ends, its radius).
    private static void Held(System.Collections.Generic.List<Tie> ties, System.Collections.Generic.List<Item> live, System.Collections.Generic.List<Piece> made,
        System.Collections.Generic.List<Piece> chain, bool closed, double s, double d)
    {
        var n = live.Count;
        var (meetsStart, meetsEnd) = (new bool[n], new bool[n]);
        var joints = closed ? n : n - 1;
        for (var j = 0; j < joints; j++)
        {
            var next = (j + 1) % n;
            if (Apart(live[j].Carrier.B, live[next].Carrier.A) > ConstrainedSketch.Tolerance)
            {
                meetsEnd[j] = meetsStart[next] = true;
            }
        }

        // A piece's start and end as the chain goes along it, by the names Kerf gives its copy's points.
        static string Begin(Piece p) => p.Id + (p.Ccw ? ".start" : ".end");
        static string Finish(Piece p) => p.Id + (p.Ccw ? ".end" : ".start");
        for (var j = 0; j < n; j++)
        {
            if (live[j].Source < 0)
            {
                continue;
            }

            var original = chain[live[j].Source];
            var forward = original.Ccw;
            var (atStart, atEnd) = forward ? (meetsStart[j], meetsEnd[j]) : (meetsEnd[j], meetsStart[j]);
            var ends = (atStart, atEnd) switch
            {
                (true, true) => SketchOffsetEnds.BothMeet,
                (true, false) => SketchOffsetEnds.StartMeets,
                (false, true) => SketchOffsetEnds.EndMeets,
                _ => SketchOffsetEnds.Moved,
            };
            ties.Add(new Tie(HeldId(made[j].Id), "offset", [made[j].Id, original.Id], forward ? s * d : -s * d, 0, ends));
        }

        for (var j = 0; j < joints; j++)
        {
            var next = (j + 1) % n;
            if (meetsEnd[j] || live[j].Source < 0 || live[next].Source < 0)
            {
                ties.Add(new Tie(made[j].Id + "/[meets]", "coincident", [Finish(made[j]), Begin(made[next])]));
            }
        }

        for (var j = 0; j < n; j++)
        {
            if (live[j].Corner is not { } corner)
            {
                continue;
            }

            var before = (j - 1 + n) % n;
            if (!meetsStart[j] && !meetsEnd[j])
            {
                ties.Add(new Tie(made[j].Id + "/[tangent]", "tangent", [Finish(made[before]), Begin(made[j])]));
                continue;
            }

            ties.Add(new Tie(made[j].Id + "/[center]", "coincident", [made[j].Id + ".center", corner]));
            if (meetsStart[j] && meetsEnd[j])
            {
                ties.Add(new Tie(made[j].Id + "/[radius]", "radius", [made[j].Id], d));
            }
        }
    }

    // The offset measured against the chain it offsets, whatever made it, so that no way of making it can give one that's
    // wrong: each piece of the chain left has its piece of the offset; each piece of the offset, sampled from end to end, lies
    // at the distance from what it offsets (a curve's line or circle, a corner's point); and nothing of it comes nearer the
    // chain, any of it, than the distance. An offset that fails is refused, never given.
    private static Trouble? Kept(string id, System.Collections.Generic.List<Item> live, System.Collections.Generic.List<Piece> made,
        System.Collections.Generic.List<Piece> chain, double d)
    {
        const int samples = 16;
        var within = 1e-6 * System.Math.Max(1, d);
        if (made.Count != live.Count || live.Where(x => x.Source >= 0).Select(x => x.Source).Distinct().Count() != live.Count(x => x.Source >= 0))
        {
            return new Trouble(Near, $"{id} hasn't one piece for each curve of its chain left: Swarf won't give an offset it can't account for", [id]);
        }

        var near = new Nearby(chain, d);
        for (var j = 0; j < live.Count; j++)
        {
            var (item, piece) = (live[j], made[j]);
            for (var n = 0; n <= samples; n++)
            {
                var q = Along(piece, n / (double)samples);
                var own = item.Source < 0 ? Apart(q, item.Was.C)
                    : chain[item.Source] is { Arc: true } arc ? System.Math.Abs(Apart(q, arc.C) - arc.R)
                    : FromLine(chain[item.Source], q);
                if (System.Math.Abs(own - d) > within)
                {
                    return new Trouble(Near, $"{piece.Id} is {N(own)} mm from {(item.Source < 0 ? "its corner" : chain[item.Source].Id)} at ({/*<*/Values.InWords.Alone(/*>*/N(q.X)/*<*/)/*>*/}, {/*<*/Values.InWords.Alone(/*>*/N(q.Y)/*<*/)/*>*/}), " +
                                             $"not {N(d)} mm: Swarf won't give an offset that isn't at its distance", [id]);
                }

                // Only the pieces whose box, grown by the distance, holds the point can be nearer than the distance; of
                // those, the nearest, the first in the chain's order where two are as near, as over the whole chain.
                var (nearest, by) = near.Of(q).Select(c => (Distance(chain[c], q), chain[c].Id)).DefaultIfEmpty((double.PositiveInfinity, "")).MinBy(x => x.Item1);
                if (nearest < d - within)
                {
                    return new Trouble(Near, $"{id} would pass {N(nearest)} mm from {by}, at ({/*<*/Values.InWords.Alone(/*>*/N(q.X)/*<*/)/*>*/}, {/*<*/Values.InWords.Alone(/*>*/N(q.Y)/*<*/)/*>*/}), nearer than its distance of {N(d)} mm: " +
                                             "Swarf won't give an offset that doesn't keep its distance from the whole chain", [id]);
                }
            }
        }

        return null;
    }

    // The pieces of a chain that may lie within a distance of a point: each piece's box, grown by the distance, kept in the
    // cells of a grid it covers, so a point asks only the pieces near it (near linear in the chain, where asking every
    // piece at every point was quadratic: a 500-piece profile's offset took 136 ms at every step of a drag).
    private sealed class Nearby
    {
        private readonly System.Collections.Generic.Dictionary<(long, long), System.Collections.Generic.List<int>> _cells = [];
        private readonly double _size;
        private readonly (double X0, double Y0, double X1, double Y1)[] _boxes;

        public Nearby(System.Collections.Generic.List<Piece> chain, double d)
        {
            _boxes = new (double, double, double, double)[chain.Count];
            var total = 0.0;
            for (var i = 0; i < chain.Count; i++)
            {
                var p = chain[i];
                var (x0, y0, x1, y1) = p.Arc
                    ? (p.C.X - p.R, p.C.Y - p.R, p.C.X + p.R, p.C.Y + p.R)
                    : (System.Math.Min(p.A.X, p.B.X), System.Math.Min(p.A.Y, p.B.Y), System.Math.Max(p.A.X, p.B.X), System.Math.Max(p.A.Y, p.B.Y));
                _boxes[i] = (x0 - d, y0 - d, x1 + d, y1 + d);
                total += System.Math.Max(x1 - x0, y1 - y0) + 2 * d;
            }

            // A cell about a piece's grown box across, so each piece is in a few cells and each cell holds a few pieces.
            _size = System.Math.Max(total / System.Math.Max(1, chain.Count), 1e-9);
            for (var i = 0; i < _boxes.Length; i++)
            {
                var (x0, y0, x1, y1) = _boxes[i];
                var (cx0, cy0, cx1, cy1) = (Cell(x0), Cell(y0), Cell(x1), Cell(y1));
                // A piece far larger than the rest (a long side, a big arc) would fill many cells: it is asked of every point.
                if ((cx1 - cx0 + 1) * (cy1 - cy0 + 1) > 64)
                {
                    _large.Add(i);
                    continue;
                }

                for (var cx = cx0; cx <= cx1; cx++)
                {
                    for (var cy = cy0; cy <= cy1; cy++)
                    {
                        if (!_cells.TryGetValue((cx, cy), out var list))
                        {
                            _cells[(cx, cy)] = list = [];
                        }

                        list.Add(i);
                    }
                }
            }
        }

        private readonly System.Collections.Generic.List<int> _large = [];

        private long Cell(double x) => (long)System.Math.Floor(x / _size);

        /// <summary>The pieces whose grown box holds the point, in the chain's order.</summary>
        public System.Collections.Generic.IEnumerable<int> Of(Point2D q)
        {
            var found = new System.Collections.Generic.List<int>(_large);
            if (_cells.TryGetValue((Cell(q.X), Cell(q.Y)), out var list))
            {
                found.AddRange(list);
            }

            found.Sort();
            return found.Where(i => _boxes[i].X0 <= q.X && q.X <= _boxes[i].X1 && _boxes[i].Y0 <= q.Y && q.Y <= _boxes[i].Y1);
        }
    }

    // The point a fraction of the way along a piece, the way it goes.
    private static Point2D Along(Piece p, double t)
    {
        if (!p.Arc)
        {
            return new Point2D(p.A.X + t * (p.B.X - p.A.X), p.A.Y + t * (p.B.Y - p.A.Y));
        }

        var angle = System.Math.Atan2(p.A.Y - p.C.Y, p.A.X - p.C.X) + (p.Ccw ? 1 : -1) * t * Sweep(p);
        return new Point2D(p.C.X + p.R * System.Math.Cos(angle), p.C.Y + p.R * System.Math.Sin(angle));
    }

    // How far a point is from a line piece's whole line.
    private static double FromLine(Piece p, Point2D q) =>
        System.Math.Abs((p.B.X - p.A.X) * (q.Y - p.A.Y) - (p.B.Y - p.A.Y) * (q.X - p.A.X)) / Apart(p.A, p.B);

    // How far a point is from a piece itself: its nearest point, within it.
    private static double Distance(Piece p, Point2D q)
    {
        if (!p.Arc)
        {
            var (dx, dy) = (p.B.X - p.A.X, p.B.Y - p.A.Y);
            var t = System.Math.Clamp(((q.X - p.A.X) * dx + (q.Y - p.A.Y) * dy) / (dx * dx + dy * dy), 0, 1);
            return Apart(q, new Point2D(p.A.X + t * dx, p.A.Y + t * dy));
        }

        var fromCentre = Apart(q, p.C);
        if (fromCentre > 1e-12 && On(p, Toward(p.C, q, p.R)))
        {
            return System.Math.Abs(fromCentre - p.R);
        }

        return System.Math.Min(Apart(q, p.A), Apart(q, p.B));
    }

    // The sources as one chain, gone along in order: from the first one listed (a closed chain, the way it runs), or from the
    // free end of the first listed that has one (an open chain); whether it closes; or why it isn't one chain.
    private static (System.Collections.Generic.List<Piece>? Pieces, bool Closed, Trouble? Refused) Chained(string id, System.Collections.Generic.List<Copied> sources)
    {
        static (Point2D Start, Point2D End) Ends(Shape s) => s.Kind == "arc" ? (s.Points[1], s.Points[2]) : (s.Points[0], s.Points[1]);
        bool Meets(Point2D a, Point2D b) => Apart(a, b) <= 1e-6;
        int Joined(Point2D p, int except) => sources.Select((s, i) => (s, i)).Count(x => x.i != except && (Meets(Ends(x.s.Shape).Start, p) || Meets(Ends(x.s.Shape).End, p)));
        for (var i = 0; i < sources.Count; i++)
        {
            var (a, b) = Ends(sources[i].Shape);
            if (Joined(a, i) > 1 || Joined(b, i) > 1)
            {
                return (null, false, new Trouble(Chain, $"{id} offsets one chain, and at an end of {sources[i].Id} three or more of its curves meet: offset each run on its own", [id]));
            }
        }

        var free = sources.Select((s, i) => (s, i)).Where(x => Joined(Ends(x.s.Shape).Start, x.i) == 0 || Joined(Ends(x.s.Shape).End, x.i) == 0).ToList();
        var closed = free.Count == 0;
        // An open chain runs from the free end of the end curve whose name comes first (ordinal), so its left and right don't
        // depend on the order its curves are listed in; a closed one from its first curve listed, the way that curve runs.
        var first = closed ? 0 : free.OrderBy(x => x.s.Id, System.StringComparer.Ordinal).First().i;
        var (start, end) = Ends(sources[first].Shape);
        var forward = closed || Joined(start, first) == 0;
        var pieces = new System.Collections.Generic.List<Piece>();
        var used = new System.Collections.Generic.HashSet<int>();
        var at = first;
        while (true)
        {
            used.Add(at);
            var shape = sources[at].Shape;
            var (s0, s1) = Ends(shape);
            var (from, to) = forward ? (s0, s1) : (s1, s0);
            pieces.Add(shape.Kind == "arc"
                ? new Piece(sources[at].Id, true, from, to, shape.Points[0], Apart(shape.Points[0], shape.Points[1]), forward, shape.From)
                : new Piece(sources[at].Id, false, from, to, default, 0, forward, shape.From));
            var next = sources.Select((s, i) => (s, i)).FirstOrDefault(x => !used.Contains(x.i) && (Meets(Ends(x.s.Shape).Start, to) || Meets(Ends(x.s.Shape).End, to)));
            if (next.s is null)
            {
                break;
            }

            forward = Meets(Ends(next.s.Shape).Start, to);
            at = next.i;
        }

        if (used.Count < sources.Count)
        {
            var apart = sources.Where((_, i) => !used.Contains(i)).First();
            return (null, false, new Trouble(Chain, $"{id} offsets one chain, and {apart.Id} isn't joined to the rest of it: offset each chain on its own", [id, apart.Id]));
        }

        if (closed && !Meets(pieces[^1].B, pieces[0].A))
        {
            return (null, false, new Trouble(Chain, $"{id}'s chain doesn't close where it began", [id]));
        }

        return (pieces, closed, null);
    }

    // A closed chain's area, positive where it goes round counter-clockwise: its corners' polygon, and each arc's bulge.
    private static double Area(System.Collections.Generic.List<Piece> pieces)
    {
        var area = 0.0;
        foreach (var p in pieces)
        {
            area += (p.A.X * p.B.Y - p.B.X * p.A.Y) / 2;
            if (p.Arc)
            {
                var sweep = Sweep(p);
                area += (p.Ccw ? 1 : -1) * p.R * p.R * (sweep - System.Math.Sin(sweep)) / 2;
            }
        }

        return area;
    }

    // How far round an arc goes from A to B, the way it goes, in radians in (0, 2π].
    private static double Sweep(Piece p)
    {
        var from = System.Math.Atan2(p.A.Y - p.C.Y, p.A.X - p.C.X);
        var to = System.Math.Atan2(p.B.Y - p.C.Y, p.B.X - p.C.X);
        var sweep = p.Ccw ? to - from : from - to;
        while (sweep <= 0)
        {
            sweep += 2 * System.Math.PI;
        }

        while (sweep > 2 * System.Math.PI)
        {
            sweep -= 2 * System.Math.PI;
        }

        return sweep;
    }

    // The way a piece goes at its start or end.
    private static (double X, double Y) Tangent(Piece p, bool end)
    {
        if (!p.Arc)
        {
            var length = Apart(p.A, p.B);
            return ((p.B.X - p.A.X) / length, (p.B.Y - p.A.Y) / length);
        }

        var q = end ? p.B : p.A;
        var (rx, ry) = ((q.X - p.C.X) / p.R, (q.Y - p.C.Y) / p.R);
        return p.Ccw ? (-ry, rx) : (ry, -rx);
    }

    // Where two offset pieces' lines or circles meet, nearest a point; null where they don't.
    private static Point2D? Meeting(Piece a, Piece b, Point2D near)
    {
        var found = new System.Collections.Generic.List<Point2D>();
        if (!a.Arc && !b.Arc)
        {
            var (dx, dy, ex, ey) = (a.B.X - a.A.X, a.B.Y - a.A.Y, b.B.X - b.A.X, b.B.Y - b.A.Y);
            var cross = dx * ey - dy * ex;
            if (System.Math.Abs(cross) > 1e-12 * System.Math.Max(1, dx * dx + dy * dy))
            {
                var t = ((b.A.X - a.A.X) * ey - (b.A.Y - a.A.Y) * ex) / cross;
                found.Add(new Point2D(a.A.X + t * dx, a.A.Y + t * dy));
            }
        }
        else if (a.Arc && b.Arc)
        {
            found.AddRange(Circles(a.C, a.R, b.C, b.R));
        }
        else
        {
            var (line, arc) = a.Arc ? (b, a) : (a, b);
            found.AddRange(LineCircle(line.A, line.B, arc.C, arc.R));
        }

        return found.Count == 0 ? null : found.OrderBy(p => Apart(p, near)).First();
    }

    private static System.Collections.Generic.IEnumerable<Point2D> LineCircle(Point2D a, Point2D b, Point2D c, double r)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var (fx, fy) = (a.X - c.X, a.Y - c.Y);
        var (qa, qb, qc) = (dx * dx + dy * dy, 2 * (fx * dx + fy * dy), fx * fx + fy * fy - r * r);
        var disc = qb * qb - 4 * qa * qc;
        if (disc < 0)
        {
            yield break;
        }

        var root = System.Math.Sqrt(disc);
        foreach (var t in new[] { (-qb - root) / (2 * qa), (-qb + root) / (2 * qa) })
        {
            yield return new Point2D(a.X + t * dx, a.Y + t * dy);
        }
    }

    private static System.Collections.Generic.IEnumerable<Point2D> Circles(Point2D c1, double r1, Point2D c2, double r2)
    {
        var d = Apart(c1, c2);
        if (d <= 1e-12 || d > r1 + r2 || d < System.Math.Abs(r1 - r2))
        {
            yield break;
        }

        var a = (r1 * r1 - r2 * r2 + d * d) / (2 * d);
        var h = System.Math.Sqrt(System.Math.Max(0, r1 * r1 - a * a));
        var (mx, my) = (c1.X + a * (c2.X - c1.X) / d, c1.Y + a * (c2.Y - c1.Y) / d);
        yield return new Point2D(mx + h * (c2.Y - c1.Y) / d, my - h * (c2.X - c1.X) / d);
        yield return new Point2D(mx - h * (c2.Y - c1.Y) / d, my + h * (c2.X - c1.X) / d);
    }

    // Two pieces of an offset that cross, away from where neighbours join; null where none do.
    private static (string A, string B)? Crossing(System.Collections.Generic.List<Piece> pieces, bool closed)
    {
        for (var i = 0; i < pieces.Count; i++)
        {
            for (var j = i + 1; j < pieces.Count; j++)
            {
                var neighbours = j == i + 1 || closed && i == 0 && j == pieces.Count - 1;
                foreach (var p in Meetings(pieces[i], pieces[j]))
                {
                    var shared = neighbours && (Apart(p, pieces[i].A) <= 1e-6 || Apart(p, pieces[i].B) <= 1e-6);
                    if (!shared && On(pieces[i], p) && On(pieces[j], p))
                    {
                        return (pieces[i].Id, pieces[j].Id);
                    }
                }
            }
        }

        return null;
    }

    private static System.Collections.Generic.IEnumerable<Point2D> Meetings(Piece a, Piece b)
    {
        if (!a.Arc && !b.Arc)
        {
            var (dx, dy, ex, ey) = (a.B.X - a.A.X, a.B.Y - a.A.Y, b.B.X - b.A.X, b.B.Y - b.A.Y);
            var cross = dx * ey - dy * ex;
            if (System.Math.Abs(cross) > 1e-12 * System.Math.Max(1, dx * dx + dy * dy))
            {
                var t = ((b.A.X - a.A.X) * ey - (b.A.Y - a.A.Y) * ex) / cross;
                return [new Point2D(a.A.X + t * dx, a.A.Y + t * dy)];
            }

            return [];
        }

        if (a.Arc && b.Arc)
        {
            return Circles(a.C, a.R, b.C, b.R);
        }

        var (line, arc) = a.Arc ? (b, a) : (a, b);
        return LineCircle(line.A, line.B, arc.C, arc.R);
    }

    // Whether a point on a piece's line or circle lies within the piece.
    private static bool On(Piece p, Point2D q)
    {
        if (!p.Arc)
        {
            var (dx, dy) = (p.B.X - p.A.X, p.B.Y - p.A.Y);
            var t = ((q.X - p.A.X) * dx + (q.Y - p.A.Y) * dy) / (dx * dx + dy * dy);
            return t >= -1e-9 && t <= 1 + 1e-9;
        }

        var part = p with { B = q };
        return Sweep(part) <= Sweep(p) + 1e-9;
    }

    // ----- Small things


    // Kerf's own cosine and sine, exact at multiples of 90°, as a sketch's angles are.
    private static double Cos(double degrees) => ((degrees % 360 + 360) % 360) switch { 0 => 1, 90 => 0, 180 => -1, 270 => 0, var a => System.Math.Cos(a * System.Math.PI / 180) };

    private static double Sin(double degrees) => ((degrees % 360 + 360) % 360) switch { 0 => 0, 90 => 1, 180 => 0, 270 => -1, var a => System.Math.Sin(a * System.Math.PI / 180) };

    private static Point2D Toward(Point2D centre, Point2D p, double radius)
    {
        var d = Apart(centre, p);
        return new Point2D(centre.X + (p.X - centre.X) * radius / d, centre.Y + (p.Y - centre.Y) * radius / d);
    }

    private static Point2D Mid(Point2D a, Point2D b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static double Apart(Point2D a, Point2D b) => System.Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static string N(double x) => /*<*/Values.InWords.Figure(x, /*>*/x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)/*<*/, 3)/*>*/;

    // </exported>

    /// <summary>An offset worked out at its distance without the rule that an open chain's offset keeps both its ends, so a
    /// test can show that the measuring of every offset refuses on its own what that rule refuses: for tests only.</summary>
    internal static (Shape[]? Made, Trouble? Refused) OffsetWithoutTheEndRule(Offset offset, IEnumerable<(string Id, Shape Shape)> sources)
    {
        s_withoutTheEndRule = true;
        try
        {
            var (made, refused) = Offsetting(offset, [.. sources.Select(s => new Copied(s.Id, s.Shape))], offset.Distance, null);
            return (made?.ToArray(), refused);
        }
        finally
        {
            s_withoutTheEndRule = false;
        }
    }

    // Set only by the test's own hook above, on its thread, for the one call: never in the exported text.
    [System.ThreadStatic]
    private static bool s_withoutTheEndRule;

    /// <summary>Checks a solution with the rebuilt solve's answer given by <paramref name="after"/> (a test's stand-in for an
    /// answer that changes shape again), so the exit no sketch is known to reach is tested: for tests only.</summary>
    internal static (SketchSolution? Solution, Derived? Built, Trouble? Refused, int Solves) CheckedWith(SketchSolution solution, IReadOnlyList<Rule> rules,
        Derived built, Func<SketchSolution, SketchSolution> after)
    {
        s_afterRebuild = after;
        try
        {
            return Checked(solution, rules, built);
        }
        finally
        {
            s_afterRebuild = null;
        }
    }

    // Set only by CheckedWith, on its thread, for the one call: never in the exported text.
    [System.ThreadStatic]
    private static Func<SketchSolution, SketchSolution>? s_afterRebuild;

    // ----- Following a drag (the app's own: exported code doesn't drag)

    // The rules each solution's derived geometry was made by, and how it is held, so a drag step from it can be checked.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SketchSolution, Holds> Holding = new();

    private sealed record Holds(Rule[] Rules, Derived Built);

    /// <summary>Keeps the rules a solution's derived geometry was made by and how it is held (<see cref="Again"/>).</summary>
    public static void Keep(SketchSolution solution, IReadOnlyList<Rule> rules, Derived built) => Holding.AddOrUpdate(solution, new Holds([.. rules], built));

    /// <summary>The rules a solution's derived geometry was made by; none for a sketch without patterns or offsets.</summary>
    public static Rule[] RulesOf(SketchSolution solution) => Holding.TryGetValue(solution, out var kept) ? kept.Rules : [];

    /// <summary>
    /// A drag step's solution checked against its rules (C20, request 36): the copies are in the solve, so they follow the
    /// drag as Kerf drags them, and a copy grabbed is dragged itself (what is free moves: its original, or a driven spacing).
    /// Where the step changed an offset's structure, it is built again from there and solved once more. The step as it was
    /// where nothing is derived; null where the step's answer isn't one its rules make (the drag stops where it could go).
    /// </summary>
    public static SketchSolution? Again(SketchSolution step, SketchSolution from)
    {
        if (!Holding.TryGetValue(from, out var kept))
        {
            return step;
        }

        var (solution, built, refused, _) = Checked(step, kept.Rules, kept.Built);
        if (solution is null || refused is not null)
        {
            return null;
        }

        Made.AddOrUpdate(solution, built!.Shapes);
        Stepped.AddOrUpdate(solution, built.Steps);
        Keep(solution, kept.Rules, built);
        return solution;
    }

    /// <summary>The members between the markers, as the exported code's nested class <c>SketchDerived</c> (C9): this very file,
    /// embedded in Swarf, so the code that runs there is the code that runs here.</summary>
    public static string ExportedCode() =>
        Export.ExportedSource.Nested("Kerf.Swarf.Core.Sketching.SketchDerived.cs", "SketchDerived",
            "A sketch's patterns and offsets (C9, C20): Swarf's own code, as Swarf runs it.");
}
