// This file is compiled into Swarf, and what lies between the two markers below is also written, as it is, into the C# a
// graph is exported as (C9), wherever a sketch has a pattern or an offset: so the app and the exported code work out the
// copies and the offset curves by the very same code, not two copies that could drift apart. It uses only Kerf and
// System, with names written in full where the exported file has no using for them.
using Kerf.Geometry;
using Kerf.Sketching;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// A sketch's derived geometry (C20, 22 November 2026): a pattern's copies and an offset's curves, worked out from what
/// they copy each time the sketch is solved, never stored. Kerf.Sketching 0.9.0 has no constraint that holds one entity as
/// a moved, turned or offset image of another, so the copies don't take part in the solve as unknowns: the sketch is
/// solved without them; the copies are worked out from where that solve put what they copy; and they are given to a second
/// solve as Kerf's reference geometry (fixed, counting no freedoms, as a model edge is), with whatever the maker holds to a
/// copy. Where that second solve moves what is copied (something held to a copy is also held to its source), the copies are
/// worked out again and the sketch solved again, until nothing moves; where that doesn't settle, it is the sketch's error.
/// So a copy is real geometry for everything after the solve (faces, crossings, what is held to it, the view), adds no
/// freedom, and can't be dragged away from its place.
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
    /// or from <paramref name="Along"/>'s direction (a line's id, start to end).</summary>
    public sealed record Line(string Id, string[] Of, double Count, double Spacing, double Angle = 0, string? Along = null, bool Whole = false) : Rule(Id, Of);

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

    /// <summary>Something to be said: its code, its words, the geometry it concerns.</summary>
    public sealed record Trouble(string Code, string Words, string[] Geometry);

    /// <summary>What the rules make from where the geometry is: the shapes, in order; why not, where a rule can't (the
    /// sketch's error); and what must be said beside them (a pattern of one).</summary>
    public sealed record Derived(Shape[] Shapes, Trouble? Refused, Trouble[] Said);

    /// <summary>A sketch solved with its derived geometry: the last solve (with the copies in it, or, where the rules
    /// couldn't be followed or the sketch's own solve failed, without), the shapes it holds, why the rules couldn't be
    /// followed (the sketch's error), what must be said, and how many solves it took.</summary>
    public sealed record Solving(Kerf.Result<SketchSolution> Result, Shape[] Shapes, Trouble? Refused, Trouble[] Said, int Solves);

    /// <summary>The codes (D17): a count that isn't a whole number from 1 to 1000; a pattern of one, which copies nothing (a
    /// warning); copies that land on what they copy; what a rule copies that the sketch hasn't got, or can't copy (a model
    /// edge); a direction or a centre that can't be found; an offset of what isn't one chain of lines and arcs; an offset that
    /// collapses or crosses itself; and copies that couldn't be settled.</summary>
    public const string Whole = "swarf.whole-number", One = "swarf.pattern-one", Same = "swarf.pattern-same", Source = "swarf.pattern-source",
                        Direction = "swarf.pattern-direction", Chain = "swarf.offset-chain", Collapses = "swarf.offset-collapses",
                        Crosses = "swarf.offset-crosses", Unsettled = "swarf.copies-not-settled";

    /// <summary>The most copies a pattern makes, the original included, as a solid's pattern takes.</summary>
    public const int Most = 1000;

    /// <summary>How many times the sketch is solved again with its copies worked out afresh before it is said not to settle.</summary>
    public const int MostRounds = 12;

    /// <summary>
    /// The sketch solved with its derived geometry. <paramref name="sketch"/> is the sketch without it, nor anything held to
    /// it; <paramref name="first"/> solves that (the app follows its model edges there); <paramref name="held"/> adds what is
    /// held to a copy, once the copies are there.
    /// </summary>
    public static Solving Solve(ConstrainedSketch sketch, System.Collections.Generic.IReadOnlyList<Rule> rules,
        System.Func<ConstrainedSketch, ConstrainedSketch> held, System.Func<ConstrainedSketch, Kerf.Result<SketchSolution>> first)
    {
        var last = first(sketch);
        if (!last.TryGetValue(out var solution))
        {
            return new Solving(last, [], null, [], 1);
        }

        // The sketch as the first solve left it (its model edges where they now are), each round's copies added to it.
        var start = solution.Sketch;
        var current = solution;
        var solves = 1;
        Shape[]? used = null;
        for (var round = 0; round <= MostRounds; round++)
        {
            var derived = Derive(rules, current);
            if (derived.Refused is not null)
            {
                return new Solving(last, derived.Shapes, derived.Refused, derived.Said, solves);
            }

            if (used is not null && Alike(used, derived.Shapes))
            {
                Made.AddOrUpdate(current, used);
                return new Solving(last, used, null, derived.Said, solves);
            }

            if (round == MostRounds)
            {
                break;
            }

            var stage = round == 0 ? start : Moved(start, current);
            foreach (var shape in derived.Shapes)
            {
                stage = Add(stage, shape);
            }

            last = held(stage).Solve();
            solves++;
            if (!last.TryGetValue(out var again))
            {
                return new Solving(last, derived.Shapes, null, derived.Said, solves);
            }

            (used, current) = (derived.Shapes, again);
        }

        var names = string.Join(", ", rules.Select(r => r.Id));
        return new Solving(last, used ?? [], new Trouble(Unsettled,
            $"The copies of {names} couldn't be settled: something held to a copy also moves what it is copied from, so working the copies out again " +
            $"moved them again, {MostRounds} times", [.. rules.Select(r => r.Id)]), [], solves);
    }

    // The derived geometry each solution holds, by the solution, so what reads a solution later (its faces, its points) can
    // tell a copy from what it copies.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SketchSolution, Shape[]> Made = new();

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
    public static System.Collections.Generic.IEnumerable<Kerf.Topology.IShape> Curves(SketchSolution solution, string[] ids)
    {
        var kept = With(solution, ids);
        return solution.Edges(true).Where(e => kept.Contains(e.Id)).Select(e => (Kerf.Topology.IShape)e.Edge);
    }

    /// <summary>The solution of a sketch solved with its derived geometry; where a rule couldn't be followed, or the solve
    /// failed, an exception saying why, as the app's error does.</summary>
    public static SketchSolution Value(Solving solving)
    {
        if (solving.Refused is { } refused)
        {
            throw new System.InvalidOperationException(refused.Words + ".");
        }

        return solving.Result.Value;
    }

    /// <summary>The sketch's derived geometry, worked out from where <paramref name="solution"/> has what it copies.</summary>
    public static Derived Derive(System.Collections.Generic.IReadOnlyList<Rule> rules, SketchSolution solution)
    {
        SketchEntity? Entity(string id) => solution.Entities.FirstOrDefault(e => e.Id == id);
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
        foreach (var rule in rules)
        {
            var (sources, refused) = Sources(rule, whole, byId, entity);
            if (refused is not null)
            {
                return new Derived([.. shapes], refused, [.. said]);
            }

            var (made, problem) = rule switch
            {
                Line line => Copies(line, sources!, Step(line, entity, byId)),
                Circle circle => Copies(circle, sources!, Turn(circle, point, byId)),
                Offset offset => Offsetting(offset, sources!),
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

        return new Derived([.. shapes], null, [.. said]);
    }

    /// <summary>A derived shape as Kerf's reference geometry: drawn where it is worked out, never moved by the solve.</summary>
    public static ConstrainedSketch Add(ConstrainedSketch sketch, Shape shape)
    {
        var p = shape.Points;
        var added = shape.Kind switch
        {
            "point" => sketch.Point(shape.Id, p[0]),
            "line" => sketch.Line(shape.Id, p[0], p[1]),
            "circle" => sketch.Circle(shape.Id, p[0], shape.Size),
            "arc" => sketch.Arc(shape.Id, p[0], p[1], p[2]),
            "ellipse" => sketch.Ellipse(shape.Id, p[0], p[1], shape.Size),
            _ => sketch.Spline(shape.Id, p, System.Math.Min(3, p.Length - 1)),
        };
        return added.Reference(shape.Id);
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
            if (e.IsReference)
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
        SketchEllipse el => new Shape(e.Id, "ellipse", [el.Center, el.Major], el.MinorRadius, from),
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

    // How a pattern moves its copy k from what it copies; or why it can't be found.
    private sealed record Motion(System.Func<int, System.Func<Point2D, Point2D>>? Copy, Trouble? Refused);

    private static Motion Step(Line line, System.Func<string, SketchEntity?> entity, System.Collections.Generic.Dictionary<string, Shape> derived)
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

        var (c, s) = (Cos(line.Angle), Sin(line.Angle));
        var (ux, uy) = (dx * c - dy * s, dx * s + dy * c);
        var step = line.Whole ? (line.Count > 1 ? line.Spacing / (line.Count - 1) : 0) : line.Spacing;
        return new Motion(k => p => new Point2D(p.X + k * step * ux, p.Y + k * step * uy), null);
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
            return new Motion(null, new Trouble(Same, $"{circle.Id}'s angle is {N(circle.Angle)}°: give one from −360° to 360° (all the way round is 360°)", [circle.Id]));
        }

        var full = System.Math.Abs(circle.Angle) == 360;
        var step = full ? circle.Angle / circle.Count : circle.Count > 1 ? circle.Angle / (circle.Count - 1) : 0;
        return new Motion(k => p =>
        {
            var (c, s) = (Cos(k * step), Sin(k * step));
            var (x, y) = (p.X - at.X, p.Y - at.Y);
            return new Point2D(at.X + x * c - y * s, at.Y + x * s + y * c);
        }, null);
    }

    private static (System.Collections.Generic.List<Shape>? Made, Trouble? Refused) Copies(Rule rule, System.Collections.Generic.List<Copied> sources, Motion motion)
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
                onItself &= points.Zip(source.Shape.Points).All(z => Apart(z.First, z.Second) <= ConstrainedSketch.Tolerance);
                made.Add(new Shape($"{rule.Id}[{k.ToString(System.Globalization.CultureInfo.InvariantCulture)}]/{source.Id}", source.Shape.Kind, points, source.Shape.Size,
                    source.Shape.From));
            }

            if (onItself)
            {
                return (null, new Trouble(Same, rule is Line
                    ? $"{rule.Id}'s copy {k} lands on what it copies, so the copies would lie on top of one another: give it a spacing that isn't 0"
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

    private static (System.Collections.Generic.List<Shape>? Made, Trouble? Refused) Offsetting(Offset offset, System.Collections.Generic.List<Copied> sources)
    {
        if (!double.IsFinite(offset.Distance) || offset.Distance <= 0)
        {
            return (null, new Trouble(Collapses, $"{offset.Id}'s distance must be more than 0; it is {N(offset.Distance)} mm", [offset.Id]));
        }

        var (made, problem) = Offsetting(offset, sources, offset.Distance);
        if (problem is null || problem.Code is not (Collapses or Crosses))
        {
            return (made, problem);
        }

        // How far would work: the largest distance that neither collapses nor crosses, found by halving, said to the
        // thousandth of a millimetre below it.
        var (low, high) = (0.0, offset.Distance);
        for (var k = 0; k < 48; k++)
        {
            var middle = (low + high) / 2;
            if (Offsetting(offset, sources, middle).Refused is null)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        var most = System.Math.Floor(low * 1000) / 1000;
        var advice = most > 0 ? $": at most {N(most)} mm would work" : ": no distance would work, as the chain itself crosses or is too tight";
        return (null, problem with { Words = problem.Words + advice });
    }

    private static (System.Collections.Generic.List<Shape>? Made, Trouble? Refused) Offsetting(Offset offset, System.Collections.Generic.List<Copied> sources, double d)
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

            return radius <= ConstrainedSketch.Tolerance
                ? (null, new Trouble(Collapses, $"{id} collapses: {sources[0].Id}'s radius is {N(circle.Size)} mm, so an offset {N(d)} mm inside it has nothing left", [id]))
                : ([new Shape($"{id}/{sources[0].Id}", "circle", [circle.Points[0]], radius, circle.From)], null);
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
        var moved = new System.Collections.Generic.List<Piece>();
        foreach (var p in pieces!)
        {
            if (!p.Arc)
            {
                var length = Apart(p.A, p.B);
                var (nx, ny) = (-(p.B.Y - p.A.Y) / length, (p.B.X - p.A.X) / length);
                moved.Add(p with { A = new Point2D(p.A.X + s * d * nx, p.A.Y + s * d * ny), B = new Point2D(p.B.X + s * d * nx, p.B.Y + s * d * ny) });
                continue;
            }

            // Gone round counter-clockwise, its left is towards its centre.
            var r = p.Ccw ? p.R - s * d : p.R + s * d;
            if (r <= ConstrainedSketch.Tolerance)
            {
                return (null, new Trouble(Collapses, $"{id} collapses: {p.Id}'s radius is {N(p.R)} mm, so an offset {N(d)} mm to its inside has nothing left", [id, p.Id]));
            }

            moved.Add(p with { R = r, A = Toward(p.C, p.A, r), B = Toward(p.C, p.B, r) });
        }

        var made = new System.Collections.Generic.List<Shape>();
        var corners = new System.Collections.Generic.List<(int After, Piece Arc)>();
        var joints = closed ? moved.Count : moved.Count - 1;
        for (var i = 0; i < joints; i++)
        {
            var (a, b) = (moved[i], moved[(i + 1) % moved.Count]);
            if (Apart(a.B, b.A) <= ConstrainedSketch.Tolerance)
            {
                continue; // the chain runs on smoothly here, and so does its offset
            }

            var at = pieces[i].B;
            var (ta, tb) = (Tangent(pieces[i], end: true), Tangent(pieces[(i + 1) % pieces.Count], end: false));
            var turn = ta.X * tb.Y - ta.Y * tb.X;
            if (offset.Round && s * turn < 0)
            {
                // A corner the offset opens, rounded about the corner: an arc of the distance, from one curve's end to the next one's start.
                var ccw = (a.B.X - at.X) * (b.A.Y - at.Y) - (a.B.Y - at.Y) * (b.A.X - at.X) > 0;
                corners.Add((i, new Piece($"{id}/{pieces[i].Id}_{pieces[(i + 1) % pieces.Count].Id}", true, a.B, b.A, at, d, ccw, pieces[i].From)));
                continue;
            }

            if (Meeting(a, b, Mid(a.B, b.A)) is not { } meet)
            {
                return (null, new Trouble(Collapses, $"{id} collapses at the corner of {pieces[i].Id} and {pieces[(i + 1) % pieces.Count].Id}: offset {N(d)} mm, they no longer meet", [id]));
            }

            moved[i] = a with { B = meet };
            moved[(i + 1) % moved.Count] = moved[(i + 1) % moved.Count] with { A = meet };
        }

        // Each piece must keep its way: a line still running as it did, with a length; an arc still going round as it did.
        for (var i = 0; i < moved.Count; i++)
        {
            var (was, now) = (pieces[i], moved[i]);
            var keeps = was.Arc
                ? Sweep(now) is var sweep && sweep > 1e-9 && System.Math.Abs(sweep - Sweep(was)) < System.Math.PI
                : (now.B.X - now.A.X) * (was.B.X - was.A.X) + (now.B.Y - now.A.Y) * (was.B.Y - was.A.Y) > 0 && Apart(now.A, now.B) > ConstrainedSketch.Tolerance;
            if (!keeps)
            {
                return (null, new Trouble(Collapses, $"{id} collapses: offset {N(d)} mm, {was.Id} shrinks to nothing between its neighbours", [id, was.Id]));
            }
        }

        var all = new System.Collections.Generic.List<Piece>();
        for (var i = 0; i < moved.Count; i++)
        {
            all.Add(moved[i] with { Id = $"{id}/{pieces[i].Id}" });
            all.AddRange(corners.Where(c => c.After == i).Select(c => c.Arc));
        }

        if (Crossing(all, closed) is { } crossing)
        {
            return (null, new Trouble(Crosses, $"{id} crosses itself, where {crossing.A} meets {crossing.B}: offset {N(d)} mm, the chain's sides run into each other", [id]));
        }

        foreach (var p in all)
        {
            made.Add(p.Arc
                ? new Shape(p.Id, "arc", p.Ccw ? [p.C, p.A, p.B] : [p.C, p.B, p.A], 0, p.From)
                : new Shape(p.Id, "line", p.Ccw ? [p.A, p.B] : [p.B, p.A], 0, p.From));
        }

        return (made, null);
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
        var first = closed ? 0 : free[0].i;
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

    // The sketch with every entity of the maker's drawn where a solution has it, for the next round's start.
    private static ConstrainedSketch Moved(ConstrainedSketch sketch, SketchSolution solution)
    {
        foreach (var e in sketch.Entities.Where(e => !e.IsReference))
        {
            if (solution.Entities.FirstOrDefault(s => s.Id == e.Id) is not { } now)
            {
                continue;
            }

            foreach (var (name, at) in PointsOf(Of(now, now.Id)))
            {
                sketch = sketch.WithPoint(now is SketchPoint ? now.Id : $"{now.Id}.{name}", at);
            }

            if (now is SketchPoint p)
            {
                sketch = sketch.WithPoint(p.Id, p.Position);
            }
            else if (now is SketchCircle c)
            {
                sketch = sketch.WithRadius(c.Id, c.Radius);
            }
            else if (now is SketchEllipse el)
            {
                sketch = sketch.WithMinorRadius(el.Id, el.MinorRadius);
            }
        }

        return sketch;
    }

    private static bool Alike(Shape[] a, Shape[] b) =>
        a.Length == b.Length && a.Zip(b).All(z => z.First.Id == z.Second.Id && z.First.Kind == z.Second.Kind &&
                                                   System.Math.Abs(z.First.Size - z.Second.Size) <= 1e-9 &&
                                                   z.First.Points.Length == z.Second.Points.Length &&
                                                   z.First.Points.Zip(z.Second.Points).All(p => Apart(p.First, p.Second) <= 1e-9));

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

    private static string N(double x) => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    // </exported>

    // ----- Following a drag (the app's own: exported code doesn't drag)

    // The rules each solution's derived geometry was made by, so a drag step from it can make its geometry again.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SketchSolution, Rule[]> Rules = new();

    /// <summary>Keeps the rules a solution's derived geometry was made by (<see cref="Again"/>).</summary>
    public static void Keep(SketchSolution solution, IReadOnlyList<Rule> rules) => Rules.AddOrUpdate(solution, [.. rules]);

    /// <summary>The rules a solution's derived geometry was made by; none for a sketch without patterns or offsets.</summary>
    public static Rule[] RulesOf(SketchSolution solution) => Rules.TryGetValue(solution, out var rules) ? rules : [];

    /// <summary>
    /// A drag step's solution with its derived geometry made again from where the step moved what it copies (C20): the
    /// copies and offsets taken out with what is held to them, worked out afresh, and put back, the sketch solved from the
    /// step; so they follow the drag, and what is held to them with them. The step as it was where there is nothing derived;
    /// null where it can't be made again (the drag went somewhere a rule refuses), so the drag stops where it could go.
    /// </summary>
    public static SketchSolution? Again(SketchSolution step, IReadOnlyList<Rule> rules)
    {
        var shapes = ShapesOf(step);
        if (rules.Count == 0)
        {
            return step;
        }

        var derived = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in step.Entities.Where(e => e.IsReference && (e.Id.Contains('/', StringComparison.Ordinal) || rules.Any(r => e.Id.StartsWith(r.Id + "[", StringComparison.Ordinal)))))
        {
            derived.Add(e.Id);
        }

        bool Names(SketchConstraint c) => c.References.Any(r => derived.Contains(r.Split('.')[0]));
        var held = step.Sketch.Constraints.Where(Names).ToList();
        var sketch = step.Sketch;
        foreach (var c in held)
        {
            sketch = sketch.Remove(c.Id);
        }

        foreach (var id in step.Sketch.Entities.Where(e => derived.Contains(e.Id)).Select(e => e.Id))
        {
            sketch = sketch.Remove(id);
        }

        var made = Derive(rules, step);
        if (made.Refused is not null)
        {
            return null;
        }

        foreach (var shape in made.Shapes)
        {
            sketch = Add(sketch, shape);
        }

        try
        {
            foreach (var c in held)
            {
                sketch = Readd(sketch, c);
            }
        }
        catch (ArgumentException)
        {
            return null; // what was held is no longer there to hold to: the drag stops short of it
        }

        if (!sketch.Solve().TryGetValue(out var again))
        {
            return null;
        }

        Made.AddOrUpdate(again, made.Shapes);
        Keep(again, rules);
        return again;
    }

    // A constraint added again as Kerf made it: its kind, its references, its value (driven where it was).
    private static ConstrainedSketch Readd(ConstrainedSketch s, SketchConstraint c)
    {
        var (id, r) = (c.Id, c.References);
        var v = c.IsDriven ? null : c.Value;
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
            SketchConstraintKind.Angle => v is { } a ? s.Angle(id, r[0], r[1], a) : s.Angle(id, r[0], r[1]),
            SketchConstraintKind.Sweep => v is { } w ? s.Sweep(id, r[0], w) : s.Sweep(id, r[0]),
            SketchConstraintKind.MajorRadius => v is { } m ? s.MajorRadius(id, r[0], m) : s.MajorRadius(id, r[0]),
            _ => v is { } n ? s.MinorRadius(id, r[0], n) : s.MinorRadius(id, r[0]),
        };
    }

    /// <summary>For a piece of derived geometry grabbed in the view: the maker's point it stands for, and how a move of the
    /// copy's point is a move of that point (a pattern round a circle turns it back); null for what isn't derived.</summary>
    public static (string Point, Func<double, double, (double X, double Y)> Back)? Original(string reference, IReadOnlyList<Rule> rules)
    {
        var dot = reference.IndexOf('.', StringComparison.Ordinal);
        var (entity, part) = dot < 0 ? (reference, null) : (reference[..dot], reference[(dot + 1)..]);
        if (!entity.Contains('/', StringComparison.Ordinal))
        {
            return null;
        }

        // Peeled one rule at a time: row[2]/hole is hole moved by row's step twice; wall/bottom is bottom moved out.
        var turn = 0.0;
        var at = entity;
        while (at.IndexOf('/', StringComparison.Ordinal) is var slash and > 0)
        {
            var head = at[..slash];
            var open = head.IndexOf('[', StringComparison.Ordinal);
            var name = open < 0 ? head : head[..open];
            if (rules.FirstOrDefault(r => r.Id == name) is Circle circle && open > 0 &&
                int.TryParse(head[(open + 1)..^1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var k))
            {
                var full = Math.Abs(circle.Angle) == 360;
                turn += k * (full ? circle.Angle / circle.Count : circle.Count > 1 ? circle.Angle / (circle.Count - 1) : 0);
            }

            at = at[(slash + 1)..];
        }

        var (c, s) = (Cos(-turn), Sin(-turn));
        var point = part is null ? at : $"{at}.{part}";
        return (point, (dx, dy) => (dx * c - dy * s, dx * s + dy * c));
    }

    /// <summary>The members between the markers, as the exported code's nested class <c>SketchDerived</c> (C9): this very file,
    /// embedded in Swarf, so the code that runs there is the code that runs here.</summary>
    public static string ExportedCode()
    {
        using var stream = typeof(SketchDerived).Assembly.GetManifestResourceStream("Kerf.Swarf.Core.Sketching.SketchDerived.cs")
                           ?? throw new InvalidOperationException("Swarf's own SketchDerived.cs isn't embedded in it.");
        using var reader = new StreamReader(stream);
        // Read whatever line endings the file was checked out with (Windows writes \r\n), and written with \n.
        var lines = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var from = Array.FindIndex(lines, l => l.Trim() == "// <exported>");
        var to = Array.FindIndex(lines, l => l.Trim() == "// </exported>");
        var body = lines[(from + 1)..to].Select(l => l.Length == 0 ? l : "    " + l);
        return "\n    /// <summary>A sketch's patterns and offsets (C9, C20): Swarf's own code, as Swarf runs it.</summary>\n" +
               "    private static class SketchDerived\n    {\n" + string.Join('\n', body).TrimEnd() + "\n    }\n";
    }
}
