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
    /// collapses or crosses itself, or would come nearer the chain than its distance; a copy that isn't made now; and a hold
    /// that ties a copy back to its source.</summary>
    public const string Whole = "swarf.whole-number", One = "swarf.pattern-one", Same = "swarf.pattern-same", Source = "swarf.pattern-source",
                        Direction = "swarf.pattern-direction", Angle = "swarf.pattern-angle", Chain = "swarf.offset-chain",
                        Collapses = "swarf.offset-collapses", Crosses = "swarf.offset-crosses", Gone = "swarf.copy-gone",
                        Near = "swarf.offset-too-near", HeldToItsSource = "swarf.copy-held-to-its-source";

    /// <summary>The most copies a pattern makes, the original included, as a solid's pattern takes.</summary>
    public const int Most = 1000;

    /// <summary>How near a copy may come to what it copies, every point of it, before it is said to land on it: a thousandth
    /// of a millimetre, the precision a sketch's drawing is stored to.</summary>
    public const double OnItself = 1e-3;

    /// <summary>A constraint or dimension held to derived geometry: its id and what it names, as Kerf's references.</summary>
    public sealed record Hold(string Id, string[] References);

    /// <summary>
    /// The sketch solved with its derived geometry, one way (C20): <paramref name="sketch"/> is the sketch without it, nor
    /// anything held to it, and <paramref name="first"/> solves that (the app follows its model edges there); the derived
    /// geometry is worked out from that solve and fixed; <paramref name="held"/> adds what is held to it (<paramref name="holds"/>
    /// says what each names), and the sketch is solved once more. A hold that could move what its copy follows is refused
    /// before that solve, as is one to a copy that isn't made now: so what the second solve says of what is free is true.
    /// </summary>
    public static Solving Solve(ConstrainedSketch sketch, System.Collections.Generic.IReadOnlyList<Rule> rules,
        System.Func<ConstrainedSketch, ConstrainedSketch> held, System.Func<ConstrainedSketch, Kerf.Result<SketchSolution>> first,
        System.Collections.Generic.IReadOnlyList<Hold> holds)
    {
        var last = first(sketch);
        if (!last.TryGetValue(out var solution))
        {
            return new Solving(last, [], null, [], 1);
        }

        var derived = Derive(rules, solution);
        if (derived.Refused is not null)
        {
            return new Solving(last, derived.Shapes, derived.Refused, derived.Said, 1);
        }

        if ((Missing(rules, derived.Shapes, holds) ?? OneWay(rules, solution, holds)) is { } refused)
        {
            return new Solving(last, derived.Shapes, refused, derived.Said, 1);
        }

        // The sketch as the first solve left it (its model edges where they now are), its derived geometry added, then what
        // is held to it: solved once, what it copies already where the first solve put it.
        var stage = solution.Sketch;
        foreach (var shape in derived.Shapes)
        {
            stage = Add(stage, shape);
        }

        last = held(stage).Solve();
        if (last.TryGetValue(out var final))
        {
            Made.AddOrUpdate(final, derived.Shapes);
        }

        // The first solve was a stage the sketch is solved again from: what Kerf said of it, the second solve says of the whole.
        return new Solving(last, derived.Shapes, null, derived.Said, 2);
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

    /// <summary>
    /// The one-way rule (C20): derived geometry follows what it copies and is fixed for what is held to it, so a hold may tie
    /// a copy (or an offset's curve) only to geometry that can't move what that copy follows. Over the free geometry of the
    /// sketch solved without it (what is fully placed, the origin and model edges are fixed, and tie nothing), a hold to a
    /// copy of P is refused where it names one of P's sources, where it ties nothing free of its own (it would hold P's free
    /// sources through their copy), or where what it ties is joined, by the sketch's constraints, to P's free sources, the
    /// copies of other patterns standing for their own sources.
    /// </summary>
    public static Trouble? OneWay(System.Collections.Generic.IReadOnlyList<Rule> rules, SketchSolution solved, System.Collections.Generic.IReadOnlyList<Hold> holds)
    {
        var free = new System.Collections.Generic.HashSet<string>(solved.FreeEntities.Select(f => f.Id), System.StringComparer.Ordinal);
        string RuleOf(string id) => id.Split('/')[0].Split('[')[0];
        var byId = rules.ToDictionary(r => r.Id, System.StringComparer.Ordinal);

        // Each rule's sources, down to the maker's own geometry, and what steers it (a line it runs along, a point it turns about).
        System.Collections.Generic.HashSet<string> Roots(Rule rule)
        {
            var roots = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
            var steering = rule switch { Line { Along: { } a } => [a], Circle c => [c.Center], _ => System.Array.Empty<string>() };
            foreach (var of in rule.Of.Concat(steering))
            {
                var entity = of.Split('.')[0];
                if (byId.TryGetValue(entity, out var inner) || entity.Contains('/') && byId.TryGetValue(RuleOf(entity), out inner))
                {
                    roots.UnionWith(Roots(inner));
                }
                else
                {
                    roots.Add(entity);
                }
            }

            return roots;
        }

        foreach (var rule in rules)
        {
            var roots = Roots(rule);
            var moving = roots.Where(free.Contains).ToList();
            var mine = holds.Where(h => h.References.Any(r => r.Split('.')[0] is var e && e.Contains('/') && RuleOf(e) == rule.Id)).ToList();
            if (mine.Count == 0)
            {
                continue;
            }

            // The free geometry joined by the sketch's constraints, and by the other holds, each other rule standing for its
            // sources; this rule's own copies stand for nothing, as they are what is asked about.
            var parent = new System.Collections.Generic.Dictionary<string, string>(System.StringComparer.Ordinal);
            string Find(string x)
            {
                if (!parent.TryGetValue(x, out var p))
                {
                    parent[x] = x;
                    return x;
                }

                return p == x ? x : parent[x] = Find(p);
            }

            void Union(string a, string b) => parent[Find(a)] = Find(b);
            System.Collections.Generic.IEnumerable<string> Ties(System.Collections.Generic.IEnumerable<string> references)
            {
                foreach (var reference in references)
                {
                    var entity = reference.Split('.')[0];
                    if (free.Contains(entity))
                    {
                        yield return entity;
                    }
                    else if (entity.Contains('/') && RuleOf(entity) != rule.Id && byId.ContainsKey(RuleOf(entity)))
                    {
                        yield return "#" + RuleOf(entity);
                    }
                }
            }

            foreach (var other in rules.Where(r => r.Id != rule.Id))
            {
                foreach (var root in Roots(other).Where(free.Contains))
                {
                    Union("#" + other.Id, root);
                }
            }

            var links = solved.Sketch.Constraints.Select(c => (System.Collections.Generic.IEnumerable<string>)c.References)
                .Concat(holds.Select(h => (System.Collections.Generic.IEnumerable<string>)h.References));
            foreach (var link in links)
            {
                var tied = Ties(link).ToList();
                for (var i = 1; i < tied.Count; i++)
                {
                    Union(tied[0], tied[i]);
                }
            }

            foreach (var hold in mine)
            {
                var copy = hold.References.Select(r => r.Split('.')[0]).First(e => e.Contains('/') && RuleOf(e) == rule.Id);
                var original = copy[(copy.LastIndexOf('/') + 1)..];
                var named = hold.References.Select(r => r.Split('.')[0]).FirstOrDefault(roots.Contains);
                var tied = Ties(hold.References).ToList();
                var joined = tied.Select(t => moving.FirstOrDefault(m => Find(m) == Find(t))).FirstOrDefault(m => m is not null);
                string? how = named is not null ? $"it names {named} as well, which {copy} follows"
                    : tied.Count == 0 && moving.Count > 0 ? $"it ties {copy} to nothing that can move but {string.Join(", ", moving)}, which {copy} follows"
                    : joined is not null ? $"what it ties {copy} to is held, through the sketch's other constraints, to {joined}, which {copy} follows"
                    : null;
                if (how is null)
                {
                    continue;
                }

                return new Trouble(HeldToItsSource,
                    $"{hold.Id} holds {copy}, and {how}: a copy follows its original, made by {rule.Id}, and Swarf can't yet solve the two together (copies are " +
                    $"worked out once the rest is solved). Hold {original} itself instead; or change {rule.Id}'s spacing, count, angle or distance; or draw that one " +
                    "by hand", [hold.Id]);
            }
        }

        return null;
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

    /// <summary>The exported code's first solve of a sketch with derived geometry, before its copies are added: a stage the
    /// sketch is solved again from (<see cref="Solve"/>), so tried (<see cref="Warned.Trying"/>), as the last solve's
    /// warnings are the whole sketch's (<see cref="Value"/>), as the node says its last solution's issues.</summary>
    public static Kerf.Result<SketchSolution> FirstSolve(ConstrainedSketch sketch) => Warned.Trying(() => sketch.Solve());

    /// <summary>The solution of a sketch solved with its derived geometry; where a rule couldn't be followed, or the solve
    /// failed, an exception saying why, as the app's error does.</summary>
    public static SketchSolution Value(Solving solving)
    {
        if (solving.Refused is { } refused)
        {
            throw new Refused(refused.Code, refused.Words + ".");
        }

        // What the app says beside the sketch (a pattern of one), kept for the code's caller as the app shows it.
        foreach (var said in solving.Said)
        {
            Warned.Add(said.Code, said.Words + ".");
        }

        // The last solve's warnings are the sketch's, kept as the node keeps its solution's issues.
        return Warned.Kept(solving.Result).Value;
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
            return new Motion(null, new Trouble(Angle, $"{circle.Id}'s angle is {N(circle.Angle)}°: give one from −360° to 360° (all the way round is 360°)", [circle.Id]));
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
                onItself &= points.Zip(source.Shape.Points).All(z => Apart(z.First, z.Second) <= OnItself);
                made.Add(new Shape($"{rule.Id}[{k.ToString(System.Globalization.CultureInfo.InvariantCulture)}]/{source.Id}", source.Shape.Kind, points, source.Shape.Size,
                    source.Shape.From));
            }

            if (onItself)
            {
                return (null, new Trouble(Same, rule is Line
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
    private sealed record Item(string Name, Piece Was, Piece Carrier, int Source);

    private static (System.Collections.Generic.List<Shape>? Made, Trouble? Refused) Offsetting(Offset offset, System.Collections.Generic.List<Copied> sources)
    {
        if (!double.IsFinite(offset.Distance) || offset.Distance <= 0)
        {
            return (null, new Trouble(Collapses, $"{offset.Id}'s distance must be more than 0; it is {N(offset.Distance)} mm", [offset.Id]));
        }

        var (made, problem) = Offsetting(offset, sources, offset.Distance);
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
                items.Add(new Item(arc.Id, arc, arc, -1));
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

        return (made, null);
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
                    return new Trouble(Near, $"{piece.Id} is {N(own)} mm from {(item.Source < 0 ? "its corner" : chain[item.Source].Id)} at ({N(q.X)}, {N(q.Y)}), " +
                                             $"not {N(d)} mm: Swarf won't give an offset that isn't at its distance", [id]);
                }

                // Only the pieces whose box, grown by the distance, holds the point can be nearer than the distance; of
                // those, the nearest, the first in the chain's order where two are as near, as over the whole chain.
                var (nearest, by) = near.Of(q).Select(c => (Distance(chain[c], q), chain[c].Id)).DefaultIfEmpty((double.PositiveInfinity, "")).MinBy(x => x.Item1);
                if (nearest < d - within)
                {
                    return new Trouble(Near, $"{id} would pass {N(nearest)} mm from {by}, at ({N(q.X)}, {N(q.Y)}), nearer than its distance of {N(d)} mm: " +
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

    private static string N(double x) => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    // </exported>

    /// <summary>An offset worked out at its distance without the rule that an open chain's offset keeps both its ends, so a
    /// test can show that the measuring of every offset refuses on its own what that rule refuses: for tests only.</summary>
    internal static (Shape[]? Made, Trouble? Refused) OffsetWithoutTheEndRule(Offset offset, IEnumerable<(string Id, Shape Shape)> sources)
    {
        s_withoutTheEndRule = true;
        try
        {
            var (made, refused) = Offsetting(offset, [.. sources.Select(s => new Copied(s.Id, s.Shape))], offset.Distance);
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
            SketchConstraintKind.MinorRadius => v is { } n ? s.MinorRadius(id, r[0], n) : s.MinorRadius(id, r[0]),
            // A kind Swarf doesn't add (Kerf 0.10.0-offline.19's copies, Translated, Rotated and Offset, until request 36's
            // lane), refused by name rather than added again as another kind.
            _ => throw new System.NotSupportedException($"A sketch with a {c.Kind} constraint can't be derived from yet."),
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
    public static string ExportedCode() =>
        Export.ExportedSource.Nested("Kerf.Swarf.Core.Sketching.SketchDerived.cs", "SketchDerived",
            "A sketch's patterns and offsets (C9, C20): Swarf's own code, as Swarf runs it.");
}
