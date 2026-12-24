using System.Globalization;
using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Sketching;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;

namespace Kerf.Swarf.Core.Sketching;

/// <summary>
/// What the constraint solver is given, read from a sketch's nodes (docs/format-4.md, D11: the solve is built from the
/// nodes, not through the text): each point, line, circle and arc where it was drawn, the solve's starting guess; each
/// constraint and dimension with its references; each dimension's value as it was typed, with its unit (D8), or the name
/// of the number it takes. The nodes are read once, here (<see cref="SketchNodes"/>' reading), and both the solve
/// (<see cref="Build"/>) and the text form (<see cref="SketchNodes.Text"/>) are made from what was read, so the two
/// can't disagree, and what a sketch can hold next (model edges, an origin) is added in one place.
/// </summary>
public sealed partial class SketchInput
{
    /// <summary>
    /// One node as the solver takes it: its kind and Kerf's id for it (an entity's name; a constraint's name, the name of
    /// what gives its value, or its kind and a count), with what the kind has: drawn points in its arguments' order, a
    /// circle's radius as typed, references to entities or their points (<c>bottom.end</c>), a fix's place, whether a point
    /// on a curve is kept within its ends, whether it's construction, a dimension's label, and its value, typed or named.
    /// </summary>
    public sealed record Item(NodeId Node, string Kind, string Id)
    {
        /// <summary>A constraint's or dimension's own name ("width: length bottom = 40 mm"), if it has one.</summary>
        public string? Name { get; init; }

        public IReadOnlyList<VectorValue> Points { get; init; } = [];

        public Literal? Radius { get; init; }

        public IReadOnlyList<string> References { get; init; } = [];

        public bool Within { get; init; }

        public VectorValue? At { get; init; }

        public bool Construction { get; init; }

        public VectorValue? Label { get; init; }

        /// <summary>A dimension's value as typed, in its unit.</summary>
        public Literal? Value { get; init; }

        /// <summary>The name a dimension's value is given to the solver by, when it isn't typed: the value comes from
        /// <see cref="Build"/>'s values under this name.</summary>
        public string? Key { get; init; }

        /// <summary>A model edge's edge, seen on the sketch's plane (F11b): where the model puts it, from the evaluation, so
        /// null where that isn't known (or the edge couldn't be projected).</summary>
        public ModelEdges.Projection? Projected { get; init; }

        /// <summary>Where a model edge was when the sketch was last drawn, as its node stores it; null where nothing is.</summary>
        public ModelEdges.Projection? Stored { get; init; }

        /// <summary>For a pattern or an offset (C20): what it copies or offsets, by Kerf's ids as the text form writes them
        /// (<c>hole</c>, <c>row[2]/hole</c>, a pattern's own name for all of it), in order.</summary>
        public IReadOnlyList<string> Of { get; init; } = [];

        /// <summary>For a pattern or an offset: each of its sizes (count, spacing, angle, distance) as typed, or the name it is
        /// given to the solve by where it refers to something (as a dimension's value is).</summary>
        public IReadOnlyDictionary<string, (Literal? Typed, string? Key)> Sizes { get; init; } = new Dictionary<string, (Literal?, string?)>();

        /// <summary>A pattern in a line with a driven spacing (C20, draft 38): one copy's step, signed along the pattern's
        /// way, where the sketch last put it, where the next solve starts from; null where none is stored.</summary>
        public double? Step { get; init; }

        /// <summary>For a pattern or an offset: each of its choices by key (spacing-is, side, corners).</summary>
        public IReadOnlyDictionary<string, string> Choices { get; init; } = new Dictionary<string, string>();

        /// <summary>For a pattern or an offset: why it can't be made, where what it copied is gone (deleted, or not pasted with it).</summary>
        public string? Lost { get; init; }

        public bool IsEntity => Drawing.Entities.Contains(Kind);

        /// <summary>Whether it makes geometry from the sketch's own: a pattern or an offset.</summary>
        public bool IsDerived => Drawing.Derived.Contains(Kind);
    }

    private SketchInput(IReadOnlyList<Item> items) => Items = items;

    /// <summary>The sketch's geometry, constraints and dimensions, in its block's order.</summary>
    public IReadOnlyList<Item> Items { get; }

    /// <summary>
    /// A sketch's nodes read for the solver; or why one can't be, and which. A dimension's value that refers to a node is
    /// named as <paramref name="value"/> names it (the evaluator: a name of its own for the value it worked out; the
    /// graph: a reference as it reads); without that, a node of the sketch by its name.
    /// </summary>
    /// <param name="edges">Where each model edge is now, by its node: its result (the evaluator's projection, or the
    /// results the view has). Given, the input is the solve's: a model edge that has none and that nothing is held to is
    /// left out (it is a warning, and stops nothing), and the solve's start and check follow each model edge from where it
    /// was stored (<see cref="Solve"/>). Not given, it is the drawing as stored, for the text form; a model edge can then be
    /// written, but not built for the solve.</param>
    public static (SketchInput? Input, string? Problem, NodeId? At) Of(Node sketch, Func<Node, Argument, string?>? value = null,
        Func<NodeId, Value?>? edges = null)
    {
        var nodes = SketchNodes.NodesOf(sketch);
        var names = SketchNodes.Names(sketch);
        if (Clash(nodes, names) is { } clash)
        {
            return (null, clash.Problem, clash.At);
        }

        var items = new List<Item>();
        // Dimensions whose value went with what it used: each is named, not only the first (a delete of a Number two
        // dimensions used leaves both without one). Any other problem after them is for later: what is missing is said first.
        var missing = new List<Node>();
        foreach (var node in nodes.Where(n => SketchNodes.InSketchOnly(n.Operation)))
        {
            var (item, problem) = SketchNodes.Read(node, names, nodes, value);
            if (problem is not null && Drawing.Dimensions.Contains(SketchNodes.KindOf(node.Operation) ?? "") && node.Arguments.GetValueOrDefault("value") is Missing)
            {
                missing.Add(node);
                continue;
            }

            if (problem is not null)
            {
                return missing.Count > 0 ? (null, SketchNodes.MissingValues(nodes, missing), missing[0].Id) : (null, problem, node.Id);
            }

            if (item!.Kind == ModelEdges.Kind && edges is not null)
            {
                var (now, then) = (ModelEdges.Projection.From(edges(node.Id)), ModelEdges.Projection.Stored(node));
                item = item with { Projected = now, Stored = then };
            }

            items.Add(item);
        }

        if (missing.Count > 0)
        {
            return (null, SketchNodes.MissingValues(nodes, missing), missing[0].Id);
        }

        items = Ids(items);
        if (edges is null)
        {
            return (new SketchInput(items), null, null);
        }

        // A model edge the model can't give, that nothing is held to, is said on itself and left out of the solve (C20).
        items = [.. items.Where(i => i.Kind != ModelEdges.Kind || i.Projected is not null || HeldTo(items, i.Id))];
        return (new SketchInput(items), null, null);
    }

    /// <summary>
    /// Two of a sketch's nodes that go by exactly one name (a point, line, circle or arc by the name its text gives it;
    /// anything else by its own name): the later of the two, and why. Swarf never gives such a name, but a file can hold
    /// one (written by hand, or by another program), and then a constraint, a dimension, a removal or a model edge that
    /// finds geometry by name could act on either. So it is refused, loud, never solved as one of them. Names that differ
    /// only by case are accepted, as the graph accepts them outside sketches (its reader and its checks refuse neither):
    /// Kerf's ids and the sketch's lookups are exact, so each is found by its own. Swarf itself never makes such a pair,
    /// nor renames to one (<see cref="Drawing.NewId"/>, the text form's reading, the graph's rename).
    /// </summary>
    internal static (NodeId At, string Problem)? Clash(IReadOnlyList<Node> nodes, IReadOnlyDictionary<NodeId, string> names)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            var name = names.TryGetValue(node.Id, out var geometry) ? geometry : node.Name;
            if (name is not null && !seen.Add(name))
            {
                return (node.Id,
                    $"Two things in the sketch are called {name}, so what refers to that name could mean either: rename one of them in the graph " +
                    "(each is a node inside the sketch).");
            }
        }

        return null;
    }

    /// <summary>Whether anything in the sketch is held to an entity, or to one of its points: a constraint or dimension
    /// that names it.</summary>
    public static bool HeldTo(IEnumerable<Item> items, string id) =>
        items.Any(i => !i.IsEntity && i.References.Concat(i.Of).Any(r => r == id || r.StartsWith(id + ".", StringComparison.Ordinal)));

    /// <summary>A sketch solved as the evaluator and the view both solve it: built, and solved by following its model edges
    /// from where they were when it was last drawn to where they are now (<see cref="SketchFollow"/>).</summary>
    /// <param name="Sketch">What was solved, as drawn, its model edges where they are now; null if it couldn't be built.</param>
    /// <param name="Refused">Why it couldn't be built, and which node.</param>
    /// <param name="Solved">The solve at the last step; where following couldn't be finished, a failure.</param>
    /// <param name="Said">A warning for each thing following met that must be said, and Kerf's from its first step.</param>
    public sealed record Solving(ConstrainedSketch? Sketch, Refusal? Refused, Kerf.Result<SketchSolution>? Solved, IReadOnlyList<Notice> Said)
    {
        /// <summary>How many solves it took: one where nothing was followed.</summary>
        public int Solves { get; init; } = 1;

        /// <summary>Following that couldn't be finished: why, the sketch's error (<see cref="SketchFollow.Followed.Stopped"/>).
        /// <see cref="Solved"/> is then a failure, whatever it carries to be shown.</summary>
        public Notice? Unfinished { get; init; }

        /// <summary>The sketch's derived geometry (C20): its patterns' copies and its offsets' curves, as the solve holds
        /// them, each with the maker's entity it stands for.</summary>
        public IReadOnlyList<SketchDerived.Shape> Derived { get; init; } = [];

        /// <summary>Why a pattern or an offset couldn't be made, or what is held to one couldn't be: the sketch's error, at
        /// the node at fault. <see cref="Solved"/> is then the sketch solved without what couldn't be made, to be shown.</summary>
        public Refusal? DerivedRefused { get; init; }

        /// <summary>A failed solve in Swarf's words, where Kerf names what holds a copy (<see cref="SketchDerived.Explained"/>):
        /// the sketch's error in place of Kerf's own words, which stay as its detail.</summary>
        public SketchDerived.Trouble? Failed { get; init; }
    }

    /// <summary>
    /// The sketch built and solved (C20, D11): where any model edge with a place stored is now somewhere else, by following
    /// it there step by step from the drawing as stored (<see cref="SketchFollow.Follow(ConstrainedSketch, IReadOnlyList{SketchFollow.Was})"/>);
    /// else in one solve from the drawing, as before model edges. What following met is said, each a warning on the sketch;
    /// following that couldn't be finished is the sketch's error. A sketch with patterns or offsets is solved without them,
    /// then again with their geometry worked out from that solve (<see cref="SketchDerived"/>).
    /// </summary>
    public Solving Solve(IReadOnlyDictionary<string, Value> values)
    {
        var (sketch, refused) = Build(values);
        if (sketch is null)
        {
            return new Solving(null, refused, null, []);
        }

        var (rules, wrong) = Rules(values);
        if (wrong is not null)
        {
            // What a pattern or an offset was given can't be read (a count that is a length): the sketch is shown without it.
            return Plain(sketch) with { DerivedRefused = wrong };
        }

        if (rules.Count == 0)
        {
            return Plain(sketch);
        }

        // Solved in one go with its derived geometry in it (C20, request 36): each copy an entity held to what it copies, so
        // the solve (following its model edges where it has them) places copies and originals together.
        Solving? first = null;
        Kerf.Result<SketchSolution> Whole(ConstrainedSketch s) => (first = Plain(s)).Solved!.Value;
        var held = Items.Where(i => !i.IsEntity && !i.IsDerived && i.Kind != SketchNodes.NameKind && Holds(i)).ToList();
        try
        {
            // A sketch that follows its model edges is asked of another answer near (request 24) on whichever solve it ends
            // on: an offset built again is solved once more, and asked the same.
            var solved = SketchDerived.Solve(sketch, [.. rules.Select(r => r.Rule)], s => Held(s, held, values), Whole,
                [.. held.Select(h => new SketchDerived.Hold(h.Id, [.. h.References]))], Was.Count > 0 ? SketchFollow.Nearness : null);
            var at = solved.Refused is { } trouble ? Items.First(i => trouble.Geometry.Contains(i.Id) && (i.IsDerived || !i.IsEntity)).Node : (NodeId?)null;
            var said = first!.Said.Concat(solved.Said.Select(t => new Notice(t.Code, t.Words + ".") { Where = [.. t.Geometry.Select(Explain.Sketch)] })).ToList();
            var sketched = solved.Result.TryGetValue(out var final) ? final.Sketch : sketch;
            if (final is not null && solved.Refused is null && solved.Built is { } built)
            {
                // So a drag from this solution is checked against its rules as it goes (SketchDerived.Again).
                SketchDerived.Keep(final, [.. rules.Select(r => r.Rule)], built);
            }

            return new Solving(sketched, null, solved.Result, said)
            {
                Solves = first.Solves + solved.Solves - 1, Unfinished = first.Unfinished, Derived = solved.Shapes,
                DerivedRefused = solved.Refused is { } t2 ? new Refusal(at!.Value, t2.Words + ".") { Code = t2.Code } : null,
                Failed = solved.Failed,
            };
        }
        catch (HeldGone gone)
        {
            return (first ?? Plain(sketch)) with { DerivedRefused = new Refusal(gone.Item.Node, gone.Words) { Code = SketchNodes.CopyGone } };
        }
    }

    // The sketch solved as it was before patterns and offsets: one solve, or following its model edges.
    private Solving Plain(ConstrainedSketch sketch)
    {
        var was = Was;
        if (was.Count == 0)
        {
            return new Solving(sketch, null, Solved(sketch), []);
        }

        var followed = Followed(sketch, was);
        var said = followed.Troubles.Select(Said).ToList();
        if (followed.Stopped is { } stopped)
        {
            return new Solving(sketch, null, followed.Solved, said) { Solves = followed.Solves, Unfinished = Stop(stopped) };
        }

        return new Solving(sketch, null, followed.Solved, said) { Solves = followed.Solves };
    }

    // ----- Patterns and offsets (C20)

    // Whether a constraint or dimension names derived geometry (a copy, an offset's curve, or a pattern or an offset itself),
    // so it is added once that geometry is there.
    private bool Holds(Item item) => item.References.Any(r => IsDerivedId(r.Split('.')[0]));

    private bool IsDerivedId(string id) => id.Contains('/', StringComparison.Ordinal) || Items.Any(i => i.IsDerived && i.Id == id);

    // What a constraint held to derived geometry names that the solve hasn't got (a copy gone with a count made smaller).
    private sealed class HeldGone(Item item, string words) : Exception(words)
    {
        public Item Item { get; } = item;

        public string Words { get; } = words;
    }

    // The constraints held to derived geometry, added to a sketch that has it; a reference to what it hasn't got is the
    // constraint's error, saying what there is.
    private ConstrainedSketch Held(ConstrainedSketch s, IReadOnlyList<Item> held, IReadOnlyDictionary<string, Value> values)
    {
        foreach (var item in held)
        {
            foreach (var reference in item.References)
            {
                var entity = reference.Split('.')[0];
                if (IsDerivedId(entity) && !s.Contains(entity))
                {
                    throw new HeldGone(item, SketchNodes.Gone(Items, item, entity));
                }
            }

            var (added, refused) = Add(s, item, values);
            s = added ?? throw new HeldGone(item, refused!);
        }

        return s;
    }

    // Each pattern and offset as the derived geometry's rule, its sizes given their values; or why one can't be read.
    private (List<(Item Item, SketchDerived.Rule Rule)> Rules, Refusal? Wrong) Rules(IReadOnlyDictionary<string, Value> values)
    {
        var rules = new List<(Item, SketchDerived.Rule)>();
        foreach (var item in Items.Where(i => i.IsDerived))
        {
            if (item.Lost is { } lost)
            {
                return (rules, new Refusal(item.Node, lost) { Code = SketchDerived.Source });
            }

            double? Size(string name, Dimension dimension, double fallback, out string? problem)
            {
                problem = null;
                if (!item.Sizes.TryGetValue(name, out var size))
                {
                    return fallback;
                }

                var given = size.Typed is { } typed ? Number(typed) : size.Key is { } key && values.TryGetValue(key, out var v) ? v as NumberValue : null;
                if (given is null)
                {
                    problem = size.Key is { } k && values.ContainsKey(k) ? $"its {name}, {k}, isn't a number." : $"its {name}, {size.Key}, isn't a number the sketch can see.";
                    return null;
                }

                if (given.Dimension != dimension && !(dimension == Dimension.Length && given.Dimension == Dimension.None))
                {
                    problem = $"its {name} needs {Kerf.Swarf.Core.Operations.Parameter.Describe(dimension)}, and {size.Key ?? InWords.AsTyped(SketchNodes.Typed(size.Typed!))} is {given.Worded}.";
                    return null;
                }

                return given.Number;
            }

            string? p1 = null, p2 = null, p3 = null;
            SketchDerived.Rule? rule = item.Kind switch
            {
                // A spacing left out is driven (draft 38): the solve sets it, from where the sketch last put the step.
                SketchNodes.PatternLine when Size("count", Dimension.None, 3, out p1) is { } count &&
                                             (!item.Sizes.ContainsKey("spacing") || Size("spacing", Dimension.Length, 10, out p2) is not null) &&
                                             Size("angle", Dimension.Angle, 0, out p3) is { } angle =>
                    new SketchDerived.Line(item.Id, [.. item.Of], count, item.Sizes.ContainsKey("spacing") ? Size("spacing", Dimension.Length, 10, out _) : null, angle,
                        item.References.Count > 0 ? item.References[0] : null, item.Choices.GetValueOrDefault("spacing-is") == "whole", item.Step),
                SketchNodes.PatternCircle when Size("count", Dimension.None, 6, out p1) is { } count && Size("angle", Dimension.Angle, 360, out p2) is { } angle =>
                    new SketchDerived.Circle(item.Id, [.. item.Of], count, item.References.Count > 0 ? item.References[0] : SketchNodes.Origin, angle),
                SketchNodes.OffsetKind when Size("distance", Dimension.Length, 2, out p1) is { } distance =>
                    new SketchDerived.Offset(item.Id, [.. item.Of], distance, item.Choices.GetValueOrDefault("side") ?? "outside", item.Choices.GetValueOrDefault("corners") == "round"),
                _ => null,
            };
            if (rule is null)
            {
                return (rules, new Refusal(item.Node, $"{item.Id} can't be made: {p1 ?? p2 ?? p3}") { Code = "swarf.sketch-value" });
            }

            rules.Add((item, rule));
        }

        return (rules, null);
    }

    /// <summary>The curves that make the sketch's faces once it is solved: its own that aren't construction (<see cref="Profile"/>),
    /// and every derived curve that stands for one of them.</summary>
    public static IReadOnlySet<string> ProfileWith(IReadOnlySet<string> profile, IEnumerable<SketchDerived.Shape> derived) =>
        profile.Concat(derived.Where(d => d.Kind != "point" && profile.Contains(d.From)).Select(d => d.Id)).ToHashSet(StringComparer.Ordinal);

    /// <summary>The points kept in the sketch once it is solved: its own that aren't construction, and every derived point that
    /// stands for one of them.</summary>
    public static IReadOnlyList<string> PointsWith(IReadOnlyList<string> points, IEnumerable<SketchDerived.Shape> derived) =>
        [.. points, .. derived.Where(d => d.Kind == "point" && points.Contains(d.From)).Select(d => d.Id)];

    // A sketch as built solved in one go, kept where the same sketch was solved before (the evaluation, the view and an
    // edit's snapshot asking for the same solve).
    private static readonly List<(ConstrainedSketch Sketch, Kerf.Result<SketchSolution> Solved)> Once = [];

    private static Kerf.Result<SketchSolution> Solved(ConstrainedSketch sketch)
    {
        lock (Once)
        {
            foreach (var kept in Once)
            {
                if (Equals(kept.Sketch.Frame, sketch.Frame) && kept.Sketch.Entities.SequenceEqual(sketch.Entities) && kept.Sketch.Constraints.SequenceEqual(sketch.Constraints))
                {
                    return kept.Solved;
                }
            }
        }

        var solved = sketch.Solve();
        lock (Once)
        {
            Once.Insert(0, (sketch, solved));
            if (Once.Count > 16)
            {
                Once.RemoveAt(Once.Count - 1);
            }
        }

        return solved;
    }

    // Where each model edge that is where the model puts it now was when the sketch was last drawn.
    private List<SketchFollow.Was> Was =>
        [.. Items.Where(i => i.Kind == ModelEdges.Kind && i.Projected is not null && i.Stored is not null).Select(i => i.Stored!.Was(i.Id))];

    // ----- One follow for one change (C20)

    // The evaluation, the view's solve (SketchMarks) and an edit's snapshot (SketchCommands.Snapshot) each solve the same
    // sketch against the same model: the sketch is followed once, and the others are given that answer. Kept here, keyed by
    // the whole of what following is given, compared exactly: the sketch as built (every entity's numbers, every
    // constraint's references and value, records' equality, so every number to the bit) and every model edge's place in the
    // snapshot. Following reads nothing else, and is the same arithmetic every time, so an answer kept can't be stale: any
    // change to what it depends on is another key. A few are kept, the latest first, as the app has one sketch open and a
    // graph of a few.
    private static readonly List<(ConstrainedSketch Sketch, SketchFollow.Was[] Was, SketchFollow.Followed Followed)> Kept = [];

    private static SketchFollow.Followed Followed(ConstrainedSketch sketch, List<SketchFollow.Was> was)
    {
        lock (Kept)
        {
            foreach (var kept in Kept)
            {
                if (Same(kept.Sketch, sketch) && kept.Was.SequenceEqual(was))
                {
                    return kept.Followed;
                }
            }
        }

        var followed = SketchFollow.Follow(sketch, was);
        lock (Kept)
        {
            Kept.Insert(0, (sketch, [.. was], followed));
            if (Kept.Count > 16)
            {
                Kept.RemoveAt(Kept.Count - 1);
            }
        }

        return followed;

        static bool Same(ConstrainedSketch a, ConstrainedSketch b) =>
            Equals(a.Frame, b.Frame) && a.Entities.SequenceEqual(b.Entities) && a.Constraints.SequenceEqual(b.Constraints);
    }

    /// <summary>Following that couldn't be finished, as the sketch's error: its words, what to do, the geometry, Kerf's
    /// words where it had them.</summary>
    private static Notice Stop(SketchFollow.Trouble stopped) =>
        new(stopped.Code, stopped.Words + ".")
        {
            Try = "Open the sketch and draw, add or delete something, or type a value: that edit solves it afresh, " +
                  "in one go, against the model as it now is, and stores it so. Then look at where everything landed, as what is held to a model edge may have " +
                  "landed on another side of it or at its other end, and put right what isn't where it was meant to be.",
            Where = [.. stopped.Geometry.Select(Explain.Sketch)],
            Detail = stopped.Detail,
        };

    /// <summary>What following met, as a warning on the sketch, with what to do.</summary>
    private static Notice Said(SketchFollow.Trouble trouble) =>
        new(trouble.Code, trouble.Words + ".")
        {
            Try = "Open the sketch and look: if something isn't where it was meant to be, put it right (hold it with a dimension from a model edge, or drag " +
                  "it). Any edit in sketch mode stores the sketch as it is now, and it is followed from there.",
            Where = [.. trouble.Geometry.Select(Explain.Sketch)],
            Detail = trouble.Detail,
        };

    // Each constraint's id, as Kerf's messages will name it: a dimension by its node's name (width), else by the name of
    // what gives its value, else its kind and a count (horizontal1, horizontal2); the same every time, so a message keeps
    // naming the same one. The text form's ids are these (Drawing.Ids gives the same from the text).
    private static List<Item> Ids(List<Item> items)
    {
        // The origin's id is the origin's, whether or not anything holds to it, so no constraint is ever given it. A pattern
        // or an offset is named by its id, as an entity is.
        var used = items.Where(i => i.IsEntity || i.IsDerived).Select(i => i.Id).Concat([SketchNodes.Origin, SketchNodes.XAxis, SketchNodes.YAxis])
                        .ToHashSet(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var k = 0; k < items.Count; k++)
        {
            var item = items[k];
            if (item.IsEntity || item.IsDerived)
            {
                continue;
            }

            var named = item.Name ?? (item.Key is { } v && Drawing.Literal(v) is null ? v : null);
            if (named is not null && used.Add(named))
            {
                items[k] = item with { Id = named };
                continue;
            }

            var stem = named ?? item.Kind;
            string id;
            do
            {
                counts[stem] = counts.GetValueOrDefault(stem) + 1;
                id = $"{stem}{counts[stem]}";
            }
            while (!used.Add(id));

            items[k] = item with { Id = id };
        }

        return items;
    }

    /// <summary>Whether anything in the sketch holds something to its origin.</summary>
    public bool UsesOrigin => Items.Any(i => i.References.Any(SketchNodes.IsOrigin));

    /// <summary>Whether anything in the sketch holds something to one of its own axes (draft 37).</summary>
    public bool UsesAxis(string axis) => Items.Any(i => i.References.Contains(axis));

    /// <summary>The item for a node, if it's one of the sketch's geometry, constraints or dimensions.</summary>
    public Item? Of(NodeId node) => Items.FirstOrDefault(i => i.Node == node);

    /// <summary>The lines, circles, arcs, ellipses and splines that aren't construction: what the sketch's faces are made of.</summary>
    public IReadOnlySet<string> Profile =>
        Items.Where(i => Drawing.Curves.Contains(i.Kind) && !i.Construction).Select(i => i.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>The points that aren't construction, in the order drawn: kept in the sketch as points, where holes go.</summary>
    public IReadOnlyList<string> Points => [.. Items.Where(i => i.Kind == "point" && !i.Construction).Select(i => i.Id)];

    /// <summary>The lines, arcs and splines that aren't construction and enclose nothing (<see cref="Drawing.Loose"/>, the
    /// same rule from the same drawn positions).</summary>
    public IReadOnlySet<string> Loose =>
        Drawing.LooseOf(
            Items.Where(i => Drawing.Open.Contains(i.Kind) && !i.Construction)
                 .Select(i => (i.Id, P(i.Points[i.Kind == "arc" ? 1 : 0]), P(i.Points[i.Kind == "arc" ? 2 : ^1]))),
            Items.Where(i => i.Kind == "coincident" && i.References.Count == 2).Select(i => (i.References[0], i.References[1])),
            Items.Where(i => i.Kind == "on" && i.References.Count >= 2).Select(i => i.References[0]));

    private static Point2D? P(VectorValue v) => new Point2D(v.X, v.Y);

    /// <summary>
    /// Why the solve wasn't built: the node at fault and the problem, in Swarf's words. Where it was Kerf that refused
    /// (an id it doesn't know, the wrong kind of entity), <see cref="Words"/> is the node as the text form writes it and
    /// <see cref="Detail"/> Kerf's own words (D17).
    /// </summary>
    public sealed record Refusal(NodeId At, string Problem, string? Words = null, string? Detail = null)
    {
        /// <summary>Its code, where it isn't the drawing's own (<c>swarf.drawing</c>): a pattern's or an offset's (C20).</summary>
        public string? Code { get; init; }
    }

    /// <summary>
    /// The sketch as Kerf's, in XY, each dimension given its value: typed, or found in <paramref name="values"/> by its
    /// <see cref="Item.Key"/>. Or why not, naming the node. Items go to Kerf in the block's order, never sorted or hashed,
    /// so the same sketch is given to the solver the same way on every run and every platform, and solves the same.
    /// </summary>
    public (ConstrainedSketch? Sketch, Refusal? Refused) Build(IReadOnlyDictionary<string, Value> values)
    {
        var sketch = new ConstrainedSketch(Frame3D.XY);
        // The sketch's origin (D11): a point at (0, 0) that the solve never moves, Kerf's reference geometry, given only to a
        // sketch that holds something to it, so every other sketch is given to the solver exactly as before.
        if (UsesOrigin)
        {
            sketch = sketch.Point(SketchNodes.Origin, new Point2D(0, 0)).Reference(SketchNodes.Origin);
        }

        // Its own axes (draft 37), likewise: lines through the origin along X and Y that the solve never moves, as a model
        // edge is, given only to a sketch that holds something to one. Kerf takes them as they are, a line made reference
        // geometry; an angle is measured along each from the origin outward.
        foreach (var (axis, end) in new[] { (SketchNodes.XAxis, new Point2D(1, 0)), (SketchNodes.YAxis, new Point2D(0, 1)) })
        {
            if (UsesAxis(axis))
            {
                sketch = sketch.Line(axis, new Point2D(0, 0), end).Reference(axis);
            }
        }

        foreach (var item in Items)
        {
            if (Unwritable(item) is { } unwritable)
            {
                return (null, new Refusal(item.Node, unwritable));
            }

            // A point's name holds nothing: the solve is never given it, and it goes on the sketch the solve gives.
            if (item.Kind == SketchNodes.NameKind)
            {
                continue;
            }

            // A pattern's or an offset's geometry, and what is held to it, come once the rest is solved (Solve).
            if (item.IsDerived || !item.IsEntity && Holds(item))
            {
                continue;
            }

            if (Shape(item) is { } problem)
            {
                return (null, new Refusal(item.Node, problem));
            }

            try
            {
                var (added, refused) = Add(sketch, item, values);
                if (refused is not null)
                {
                    return (null, new Refusal(item.Node, refused));
                }

                sketch = added!;
            }
            catch (Exception e) when (KerfFaults.Catches(e, asWas: e is ArgumentException, out var threw))
            {
                // Kerf's word for misuse (an id it doesn't know, the wrong kind of entity, a negative length): the node
                // named in Swarf's words, Kerf's kept as the detail (D17). A bug in Kerf is said as Kerf's (C10).
                KerfFaults.Caught(e, threw, $"the sketch's {SketchNodes.Words(item)}, added to Kerf's sketch");
                return (null, new Refusal(item.Node, "Kerf can't add this to the sketch.", SketchNodes.Words(item), e.Message));
            }
        }

        return (sketch, null);
    }

    // A name the text form can't carry: the drawing's text is what the view, the assistants and the command line read, so
    // a sketch it can't be written as would solve here and be wrong or unreadable everywhere else. Refused, saying why.
    private static string? Unwritable(Item item)
    {
        // A / or a [ is how a copy is named (row[2]/hole), so no name of the maker's has one.
        static bool Plain(string name) => name.Length > 0 && !name.Any(c => char.IsWhiteSpace(c) || c is '#' or '=' or ':' or '(' or ')' or '/' or '[' or ']');
        if ((item.IsEntity || item.IsDerived) && (!Plain(item.Id) || item.Id.Equals("construction", StringComparison.OrdinalIgnoreCase)))
        {
            return $"\"{item.Id}\" can't be written in the sketch's text form: a point's, line's, circle's, arc's, pattern's or offset's name has no spaces, " +
                   "#, =, :, / or brackets, and isn't \"construction\". Rename it.";
        }

        // The sketch's own origin has the name (D11): a point of the maker's called origin would be two things by one name.
        if (item.IsEntity && SketchNodes.IsAxis(item.Id))
        {
            return $"\"{item.Id}\" is the sketch's own axis, a line through its origin, which every sketch has: a {item.Kind} can't be called that. Rename it.";
        }

        if (item.IsEntity && item.Id == SketchNodes.Origin)
        {
            return $"\"{SketchNodes.Origin}\" is the sketch's own origin, the point (0, 0) on its plane, which every sketch has: a {item.Kind} " +
                   "can't be called that. Rename it.";
        }

        // A point's name is this node's name, and a Kerf tag: said here, before the words for a constraint's.
        if (item.Kind == SketchNodes.NameKind && (item.Name is null ? "It has no name: a point's name is this node's own name. Rename it to what the point is to be called." : PointNames.Problem(item.Name)) is { } unnamed)
        {
            return unnamed;
        }

        if (item.Name is { } name && !ConstraintName().IsMatch(name))
        {
            return $"\"{name}\" can't be written in the sketch's text form: a constraint's or dimension's name starts with a letter and " +
                   "has only letters, digits, _ and spaces. Rename it.";
        }

        return item.Key is { } key && (key.Length == 0 || key.Any(c => c is '#' or '='))
            ? $"\"{key}\" can't be written in the sketch's text form: a value's name has no # or =. Rename it."
            : null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^[A-Za-z_][\w ]*(?<! )$")]
    private static partial System.Text.RegularExpressions.Regex ConstraintNamePattern();

    private static System.Text.RegularExpressions.Regex ConstraintName() => ConstraintNamePattern();

    // What's wrong with an item's points and numbers, if anything, in the words the text form's reading used: a point or a
    // radius that isn't a finite number.
    private static string? Shape(Item item)
    {
        foreach (var p in item.At is { } at ? [.. item.Points, at] : item.Points)
        {
            if (!double.IsFinite(p.X) || !double.IsFinite(p.Y))
            {
                return $"\"{SketchNodes.Point(p)}\" isn't a point: write (x, y), in millimetres.";
            }
        }

        if (item.Radius is { } r && Number(r) is not { Dimension: Dimension.Length or Dimension.None, Number: > 0 })
        {
            return $"\"{SketchNodes.RadiusWord(r, units: false)}\" isn't a radius: write it in millimetres, more than 0.";
        }

        return null;
    }

    // A number as typed, in millimetres or degrees (a plain one as it is); null if it isn't finite.
    private static NumberValue? Number(Literal literal)
    {
        var (x, unit) = literal.Written;
        return double.IsFinite(x) ? new NumberValue(unit?.ToValue(x) ?? x, unit?.Dimension ?? Dimension.None) : null;
    }

    private static Point2D Point(VectorValue v) => new(v.X, v.Y);

    private static (ConstrainedSketch? Sketch, string? Problem) Add(ConstrainedSketch s, Item item, IReadOnlyDictionary<string, Value> values)
    {
        var p = item.Points;
        var w = item.References;
        var id = item.Id;
        switch (item.Kind)
        {
            case "point": return (s.Point(id, Point(p[0])), null);
            case "line": return (s.Line(id, Point(p[0]), Point(p[1])), null);
            case "circle": return (s.Circle(id, Point(p[0]), Number(item.Radius!)!.Number), null);
            case "arc": return (s.Arc(id, Point(p[0]), Point(p[1]), Point(p[2])), null);
            case "ellipse":
                // Kerf refuses an ellipse whose axis has no length: said in Swarf's words, as a drawing can hold one.
                return p[0].X == p[1].X && p[0].Y == p[1].Y
                    ? (null, $"The ellipse's major axis has no length: its centre and the end of its major axis are both at {SketchNodes.Point(p[0])}. " +
                             "Move the end of its major axis (major) away from its centre.")
                    : (s.Ellipse(id, Point(p[0]), Point(p[1]), Number(item.Radius!)!.Number), null);
            case "spline": return (s.Spline(id, p.Select(Point), Drawing.SplineDegree(p.Count)), null);
            case ModelEdges.Kind:
                // Where the model puts its edge, held there: Kerf's reference geometry, which the solve never moves.
                return item.Projected is { } projected
                    ? (projected.AddTo(s, id), null)
                    : (null, $"{id} refers to an edge of the model, and where that edge is isn't known yet.");
            case "coincident": return (s.Coincident(id, w[0], w[1]), null);
            case "parallel": return (s.Parallel(id, w[0], w[1]), null);
            case "perpendicular": return (s.Perpendicular(id, w[0], w[1]), null);
            case "collinear": return (s.Collinear(id, w[0], w[1]), null);
            case "tangent": return (s.Tangent(id, w[0], w[1]), null);
            case "equal": return (s.Equal(id, w[0], w[1]), null);
            case "concentric": return (s.Concentric(id, w[0], w[1]), null);
            case "midpoint": return (s.Midpoint(id, w[0], w[1]), null);
            case "on": return (s.On(id, w[0], w[1], withinEnds: item.Within), null);
            case "horizontal": return (w.Count == 1 ? s.Horizontal(id, w[0]) : s.Horizontal(id, w[0], w[1]), null);
            case "vertical": return (w.Count == 1 ? s.Vertical(id, w[0]) : s.Vertical(id, w[0], w[1]), null);
            case "symmetric": return (s.Symmetric(id, w[0], w[1], w[2]), null);
            case "fix": return (item.At is { } at ? s.Fix(id, w[0], Point(at)) : s.Fix(id, w[0]), null);
        }

        // A dimension: driving with a value, driven (measuring) without one.
        double? value = null;
        if (item.Value is not null || item.Key is not null)
        {
            // Typed, with its unit (D8): its number in millimetres or degrees, a plain number as a length in millimetres.
            var text = item.Value is { } typed ? SketchNodes.Typed(typed) : item.Key!;
            var written = item.Value is { } literal ? Number(literal) : null;
            var given = written ?? (item.Value is null && values.TryGetValue(text, out var node) ? node as NumberValue : null);
            if (given is null)
            {
                return (null, item.Value is null && values.ContainsKey(text) ? $"the dimension node {text} isn't a number." : $"there's no dimension node called {text} under the sketch.");
            }

            var wanted = item.Kind is "angle" or "arc-angle" ? Dimension.Angle : Dimension.Length;
            if (given.Dimension != wanted && !(written is not null && given.Dimension == Dimension.None && wanted == Dimension.Length))
            {
                return (null, $"{item.Kind} needs {(wanted == Dimension.Angle ? "an angle" : "a length")}, and {InWords.AsTyped(text)} is {given.Worded}.");
            }

            value = given.Number;
        }

        var (a, b) = (w[0], w.Count > 1 ? w[1] : "");
        return (item.Kind switch
        {
            "distance" => value is { } v1 ? s.Distance(id, a, b, v1) : s.Distance(id, a, b),
            "hdistance" => value is { } v2 ? s.HorizontalDistance(id, a, b, v2) : s.HorizontalDistance(id, a, b),
            "vdistance" => value is { } v3 ? s.VerticalDistance(id, a, b, v3) : s.VerticalDistance(id, a, b),
            "length" => value is { } v4 ? s.Length(id, a, v4) : s.Length(id, a),
            "radius" => value is { } v5 ? s.Radius(id, a, v5) : s.Radius(id, a),
            "diameter" => value is { } v6 ? s.Diameter(id, a, v6) : s.Diameter(id, a),
            "angle" => value is { } v7 ? s.Angle(id, a, b, Angle.FromDegrees(v7)) : s.Angle(id, a, b),
            "major-radius" => value is { } v9 ? s.MajorRadius(id, a, v9) : s.MajorRadius(id, a),
            "minor-radius" => value is { } v10 ? s.MinorRadius(id, a, v10) : s.MinorRadius(id, a),
            _ => value is { } v8 ? s.SweepAngle(id, a, Angle.FromDegrees(v8)) : s.SweepAngle(id, a),
        }, null);
    }
}
