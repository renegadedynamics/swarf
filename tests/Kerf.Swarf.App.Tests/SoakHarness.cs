using System.Globalization;
using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;
using Dimension = Kerf.Swarf.Core.Values.Dimension;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What the soak (<see cref="SoakTests"/>) and the early edits (<see cref="EarlyEdits"/>) share, so there is one
/// harness: building a model's nodes, evaluating it with every selection it makes recorded, summing a result up, and
/// where a held sketch's geometry lands.
/// </summary>
internal static class SoakHarness
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The longest one evaluation may run before it is given up and recorded as a finding.</summary>
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>A point of a sketch held to a model edge: its distance from the edge must be the dimension's value now (or,
    /// with no dimension, the point at the edge's centre), and the point within the xy bounds of a solid.</summary>
    internal sealed record Held(string Sketch, string Entity, string Point, string Edge, string? Dimension, string Within);

    internal static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "tests", "files")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }

    internal static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    internal static Literal Choice(string key) => new(new ChoiceValue(key));

    internal static NodeReference Ref(Node n) => new(n.Id);

    internal static Node N(string op, params (string, Argument)[] a) => Node.Create(op, Registry.Default.Find(op)!.Version, a);

    internal static Selector Edges(Node of, string steps) => new(Selects.Edges, Ref(of), SelectorSteps.Parse(steps), null);

    internal static Node HeldSketch(Argument? plane, (string Name, Node Of, string Steps)[] edges, params string[] lines)
    {
        var sketch = (plane is null ? N(Flow.Sketch) : N(Flow.Sketch, ("plane", plane))).WithBlocks(Block.Of(SketchNodes.Nodes));
        foreach (var (name, of, steps) in edges)
        {
            sketch = ModelEdges.Add(sketch, Edges(of, steps), name).Sketch;
        }

        return SketchNodes.Add(sketch, lines).Sketch ?? throw new InvalidOperationException("The sketch's lines don't read.");
    }

    // ----- What an evaluation gives

    internal sealed record Outcome(
        string? Fault,
        List<(string Key, string Summary)> Nodes,
        Dictionary<string, string> Codes, // "node|error|code" or "node|warning|code" → what it said
        Dictionary<string, (int Count, string Summary)> Selections,
        Dictionary<string, (int Solids, int Faces, int Edges, double Volume)> Parts,
        IReadOnlyDictionary<NodeId, Value> Values,
        double Milliseconds)
    {
        /// <summary>Each call's inputs, for previewing its function's body with them.</summary>
        public IReadOnlyDictionary<NodeId, CallInputs> Calls { get; init; } = new Dictionary<NodeId, CallInputs>();

        /// <summary>What each selector gave, by where it is written: the selections themselves, for judging them.</summary>
        public IReadOnlyDictionary<SelectorPlace, Value> Raw { get; init; } = new Dictionary<SelectorPlace, Value>();
    }

    internal static string F(double x) => (Math.Round(x, 3) + 0.0).ToString("0.###", Invariant);

    internal static string G(double x) => x.ToString("G6", Invariant);

    internal static string V(VectorValue v) => $"({F(v.X)}, {F(v.Y)}, {F(v.Z)})";

    internal static string P(Kerf.Geometry.Point3D p) => $"({F(p.X)}, {F(p.Y)}, {F(p.Z)})";

    internal static string Extent(ModelShape shape)
    {
        if (shape.Faces().Count == 0 && shape.Edges().Count == 0)
        {
            return "[]";
        }

        var b = shape.Bounds().Value;
        return $"[{P(b.Minimum)}..{P(b.Maximum)}]";
    }

    internal static string Summary(Value value)
    {
        var s = value switch
        {
            PartValue p => $"part s={p.Part.Solids().Count} f={p.Part.Faces().Count} e={p.Part.Edges().Count} v={G(p.Part.Volume)} b={Extent(p.Part)}" + Holes(p.Part) + Pieces(p.Part),
            SketchValue k => $"sketch f={k.Sketch.Faces().Count} e={k.Sketch.Edges().Count} a={G(k.Sketch.Area)} b={Extent(k.Sketch)}",
            NumberValue n => $"number {G(n.Number)}",
            VectorValue v => $"vector {V(v)}",
            GroupValue g => "group " + string.Join(" ", g.Named.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value switch
            {
                VectorValue v => $"{kv.Key}={V(v)}",
                NumberValue n => $"{kv.Key}={G(n.Number)}",
                _ => $"{kv.Key}:{kv.Value.Kind}",
            })),
            EdgesValue e => $"edges n={e.Edges.Count}",
            FacesValue f => $"faces n={f.Faces.Count}",
            ErrorValue e => $"error {e.Code}",
            ListValue l => $"list n={l.Items.Count}",
            OffValue o => o.Passed is { } passed ? $"off, handing on {Summary(passed)}" : "off, handing on nothing",
            _ => value.Kind.ToString().ToLowerInvariant(),
        };
        return value.Warnings.Count == 0 ? s : s + " w=[" + string.Join(",", value.Warnings.Select(w => w.Code)) + "]";
    }

    // A part of several solids: each one's volume, smallest first, so a split moved is seen though the whole is the same.
    internal static string Pieces(Kerf.Modeling.Part part) =>
        part.Solids().Count < 2 ? "" : " pieces=[" + string.Join(" ", part.Solids().Select(s => s.Volume).Order().Select(G)) + "]";

    // Where a part's holes and bosses are: the centres of its cylindrical faces' boxes, the first eight in order.
    internal static string Holes(Kerf.Modeling.Part part)
    {
        var round = part.Faces().Where(f => f.GeometryKind == GeometryKind.Cylinder).Select(f => P(f.Bounds().Value.Center)).ToList();
        return round.Count == 0 ? "" : $" cyl={round.Count}[{string.Join(" ", round.Take(8))}]";
    }

    /// <summary>A result to the bit, as the maker sees it and what takes it reads it: its kind, measures, counts, error and
    /// every warning in order, for comparing a warm evaluator's with a cold one's.</summary>
    internal static string Exactly(Value? value)
    {
        static string R(double x) => x.ToString("R", Invariant);
        var what = value switch
        {
            null => "none",
            PartValue p => $"part {R(p.Part.Volume)} s{p.Part.Solids().Count} f{p.Part.Faces().Count} e{p.Part.Edges().Count} b={Extent(p.Part)}",
            SketchValue k => $"sketch {R(k.Sketch.Area)} f{k.Sketch.Faces().Count} e{k.Sketch.Edges().Count} b={Extent(k.Sketch)} on {k.Frame} parts " +
                             string.Join(" ", k.Parts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}=[{Exactly(kv.Value)}]")),
            ErrorValue e => $"error {e.Code}: {e.Message} | {e.Try} | {e.Detail} | {string.Join("; ", e.Where)}",
            NumberValue n => $"number {R(n.Number)} {n.Dimension}",
            VectorValue v => $"vector {R(v.X)} {R(v.Y)} {R(v.Z)}",
            GroupValue g => "group " + string.Join(" ", g.Named.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}=[{Exactly(kv.Value)}]")) +
                            (g.Shape is null ? "" : $" shape=[{Exactly(g.Shape)}]"),
            ListValue l => "list " + string.Join(" ", l.Items.Select(i => $"[{Exactly(i)}]")),
            OffValue o => $"off with {o.Root} handing on [{Exactly(o.Passed)}]",
            _ => $"{value.Kind} {value.Summary}",
        };
        return value is null || value.Warnings.Count == 0 ? what
            : what + " warns " + string.Join(" / ", value.Warnings.Select(w => $"{w.Code}: {w.Message} ({w.Try}) at {string.Join("; ", w.Where)} raised at {w.RaisedAt}"));
    }

    internal static string Selection(Value value)
    {
        IEnumerable<string> elements = value switch
        {
            EdgesValue e => e.Edges.Select(x => P(x.Bounds().Value.Center)),
            FacesValue f => f.Faces.Select(x => P(x.Bounds().Value.Center)),
            _ => [],
        };
        var list = elements.Order(StringComparer.Ordinal).ToList();
        var count = value is SelectionValue sv ? sv.Count : -1;
        var head = value is SelectionValue ? $"n={count}" : Summary(value);
        return list.Count == 0 ? head : $"{head} [{string.Join(" ", list.Take(12))}{(list.Count > 12 ? " …" : "")}]";
    }

    /// <summary>Each node's key: its place in the walk of the graph, and its name or operation, the same for every change
    /// of a model, since a change touches only a number.</summary>
    internal static Dictionary<NodeId, string> Keys(Graph graph)
    {
        var keys = new Dictionary<NodeId, string>();
        var i = 0;
        foreach (var node in graph.AllNodes())
        {
            keys[node.Id] = $"{++i}:{node.Name ?? node.Operation}";
        }

        return keys;
    }

    internal static async Task<Outcome> Evaluate(Evaluator evaluator, Graph graph, List<Task> abandoned, TimeSpan? limit = null)
    {
        var deadline = limit ?? Limit;
        var keys = Keys(graph);
        var selections = new System.Collections.Concurrent.ConcurrentDictionary<SelectorPlace, Value>();
        var started = System.Diagnostics.Stopwatch.StartNew();
        var calls = new System.Collections.Concurrent.ConcurrentDictionary<NodeId, CallInputs>();
        var work = Task.Run(() => evaluator.Evaluate(graph, CancellationToken.None, onSelection: r => selections[r.Place] = r.Value, onCall: c => calls[c.Node] = c));
        var first = await Task.WhenAny(work, Task.Delay(deadline, TestContext.Current.CancellationToken));
        if (first != work)
        {
            abandoned.Add(work);
            return new Outcome($"timeout: still running after {deadline.TotalSeconds.ToString(Invariant)} s", [], [], [], [], new Dictionary<NodeId, Value>(), started.Elapsed.TotalMilliseconds);
        }

        IReadOnlyDictionary<NodeId, Value> values;
        try
        {
            values = await work;
        }
        catch (Exception e)
        {
            return new Outcome($"exception: {e.GetType().Name}: {e.Message}", [], [], [], [], new Dictionary<NodeId, Value>(), started.Elapsed.TotalMilliseconds);
        }

        var nodes = new List<(string, string)>();
        var codes = new Dictionary<string, string>(StringComparer.Ordinal);
        var parts = new Dictionary<string, (int, int, int, double)>(StringComparer.Ordinal);
        foreach (var node in graph.AllNodes())
        {
            var key = keys[node.Id];
            if (!values.TryGetValue(node.Id, out var value))
            {
                nodes.Add((key, "no result"));
                continue;
            }

            nodes.Add((key, Summary(value)));
            if (value is ErrorValue { IsNotRun: false } e)
            {
                codes.TryAdd($"{key}|error|{e.Code}", e.Message + (e.Detail is null ? "" : $" [detail: {e.Detail}]"));
            }

            foreach (var w in value.Warnings)
            {
                codes.TryAdd($"{key}|warning|{w.Code}", w.Message + (w.Detail is null ? "" : $" [detail: {w.Detail}]"));
            }

            if (value is PartValue p)
            {
                parts[key] = (p.Part.Solids().Count, p.Part.Faces().Count, p.Part.Edges().Count, p.Part.Volume);
            }
        }

        var chosen = selections.Where(s => keys.ContainsKey(s.Key.Node))
            .ToDictionary(s => $"{keys[s.Key.Node]}|{s.Key.Path}{(s.Key.Way is { } way ? "@" + way : "")}", s => (s.Value is SelectionValue sv ? sv.Count : -1, Selection(s.Value)), StringComparer.Ordinal);
        return new Outcome(null, nodes, codes, chosen, parts, values, started.Elapsed.TotalMilliseconds) { Calls = calls, Raw = selections };
    }

    // ----- Where a held sketch's geometry lands

    internal static string? Check(Graph graph, Outcome outcome, Held[]? holds)
    {
        if (holds is null || outcome.Fault is not null)
        {
            return null;
        }

        var problems = new List<string>();
        foreach (var held in holds)
        {
            var sketch = graph.AllNodes().FirstOrDefault(n => n.Name == held.Sketch && n.Operation == Flow.Sketch);
            var inner = sketch is null ? [] : SketchNodes.NodesOf(sketch).ToList();
            var entity = inner.FirstOrDefault(n => n.Name == held.Entity);
            var edge = inner.FirstOrDefault(n => n.Name == held.Edge);
            if (entity is null || edge is null || outcome.Values.GetValueOrDefault(entity.Id) is not GroupValue e || outcome.Values.GetValueOrDefault(edge.Id) is not GroupValue m)
            {
                problems.Add($"{held.Entity}/{held.Edge}: not solved");
                continue;
            }

            if (e.Named.GetValueOrDefault(held.Point) is not VectorValue p)
            {
                problems.Add($"{held.Entity}.{held.Point}: none");
                continue;
            }

            if (held.Dimension is null)
            {
                var c = m.Named.GetValueOrDefault("center") as VectorValue;
                var off = c is null ? double.NaN : Math.Sqrt(Math.Pow(p.X - c.X, 2) + Math.Pow(p.Y - c.Y, 2));
                if (!(off < 1e-6))
                {
                    problems.Add($"{held.Entity}.{held.Point} {F(off)} from {held.Edge}'s centre");
                }
            }
            else
            {
                var dimension = inner.First(n => n.Name == held.Dimension);
                var want = dimension.Arguments.GetValueOrDefault("value") is Literal { Value: NumberValue w } ? w.Number : double.NaN;
                if (m.Named.GetValueOrDefault("start") is not VectorValue a || m.Named.GetValueOrDefault("end") is not VectorValue b)
                {
                    problems.Add($"{held.Edge}: no ends");
                    continue;
                }

                var (dx, dy) = (b.X - a.X, b.Y - a.Y);
                var d = Math.Abs((p.X - a.X) * dy - (p.Y - a.Y) * dx) / Math.Sqrt(dx * dx + dy * dy);
                if (!(Math.Abs(d - want) < 1e-6))
                {
                    problems.Add($"{held.Entity}.{held.Point} {F(d)} from {held.Edge}, not {F(want)}");
                }
            }

            // On the solid: within its box seen from above (the soak's sketches are on its top, bottom or the bed, with the
            // sketch's x and y the model's).
            var within = graph.AllNodes().FirstOrDefault(n => n.Name == held.Within);
            if (within is not null && outcome.Values.GetValueOrDefault(within.Id) is PartValue part)
            {
                var box = part.Part.Bounds().Value;
                if (p.X < box.Minimum.X || p.X > box.Maximum.X || p.Y < box.Minimum.Y || p.Y > box.Maximum.Y)
                {
                    problems.Add($"{held.Entity}.{held.Point} at ({F(p.X)}, {F(p.Y)}) is off {held.Within}");
                }
            }
        }

        return problems.Count == 0 ? "held" : "HELD WRONG: " + string.Join("; ", problems);
    }

    // ----- Drawing, as the app stores a sketch: its model edges' places where they are

    internal static async Task<(Graph Graph, string? Problem)> Drawn(Graph graph, Evaluator evaluator)
    {
        var results = await evaluator.Evaluate(graph, TestContext.Current.CancellationToken);
        var s = Commands.Opened(graph, "soak.swarf");
        s = Commands.WithResults(s, s.Graph, results, evaluating: false);
        var drawn = s.Graph;
        foreach (var sketch in s.Graph.AllNodes().Where(n => n.Operation == Flow.Sketch && SketchNodes.NodesOf(n).Any(ModelEdges.Is)).ToList())
        {
            if (SketchCommands.Snapshot(s, sketch.Id) is not { } snapshot)
            {
                return (graph, $"{sketch.Name ?? "a sketch"}: no snapshot (its model edges' places aren't known)");
            }

            drawn = drawn.Replace(snapshot);
        }

        return (drawn, null);
    }

}
