using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.Scene;
using Kerf.Swarf.State;

namespace Kerf.Swarf.Spikes.Aot;

/// <summary>
/// The AOT spike's workload (docs/spikes/browser-aot.md), the same code on the desktop and in the browser: every
/// example, three heavier graphs and every graph under tests/files, each evaluated by the app's evaluator (a fresh one a
/// run, so nothing comes from its cache) and its last solid meshed as the view meshes it. One JSON line a case.
/// </summary>
public static class AotBench
{
    public static async Task Run(Func<IEnumerable<(string Name, string Text)>> files, Action<string> write, int warmRuns)
    {
        var cases = new List<(string Name, Func<Graph> Graph)>
        {
            ("example/bracket", Examples.Bracket), ("example/sketched-link", Examples.SketchedLink),
            ("example/constrained-link", Examples.ConstrainedLink), ("example/spacer", Examples.Spacer),
            ("example/hole-plate", Examples.HolePlate),
            ("heavy/fillet-shell", FilletShell), ("heavy/hole-grid", HoleGrid), ("heavy/sketch-chain", SketchChain),
        };
        foreach (var (name, text) in files().OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            cases.Add(("file/" + name, () => GraphFile.Read(text)));
        }

        var total = Stopwatch.StartNew();
        foreach (var (name, make) in cases)
        {
            var graph = make();
            var times = new List<double>();
            var meshTimes = new List<double>();
            Dictionary<string, string>? results = null;
            string mesh = "";
            for (var run = 0; run <= warmRuns; run++)
            {
                var evaluator = new Evaluator();
                var watch = Stopwatch.StartNew();
                var values = await Task.Run(() => evaluator.Evaluate(graph));
                times.Add(watch.Elapsed.TotalMilliseconds);
                results ??= Results(graph, values);
                var last = graph.Nodes.Select(n => values[n.Id]).OfType<PartValue>().LastOrDefault();
                if (last is not null)
                {
                    watch.Restart();
                    var item = SceneItem.FromShape("x", last.Part.Shape);
                    meshTimes.Add(watch.Elapsed.TotalMilliseconds);
                    mesh = $"{item.TriangleCount} {Hash(item)}";
                }
            }

            // Written by hand: the serializer's reflection would need trimming warnings answered.
            static string Q(string s) => "\"" + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
            static string Times(List<double> t) => "[" + string.Join(",", t.Select(x => x.ToString("F2", CultureInfo.InvariantCulture))) + "]";
            write("bench {" + $"\"case\":{Q(name)},\"results\":{{" + string.Join(",", results!.Select(r => $"{Q(r.Key)}:{Q(r.Value)}")) +
                  $"}},\"mesh\":{Q(mesh)},\"evaluate\":{Times(times)},\"meshing\":{Times(meshTimes)}" + "}");
        }

        write($"bench-done {total.Elapsed.TotalMilliseconds:F0}");
    }

    /// <summary>The graphs under tests/files, embedded in the browser head for the spike.</summary>
    public static IEnumerable<(string Name, string Text)> Embedded(System.Reflection.Assembly assembly)
    {
        foreach (var resource in assembly.GetManifestResourceNames().Where(r => r.StartsWith("files/", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
            yield return (resource["files/".Length..], reader.ReadToEnd());
        }
    }

    // Each top-level node's result, as FileCompatibilityTests writes them, but with the mesh's measures to every bit.
    private static Dictionary<string, string> Results(Graph graph, IReadOnlyDictionary<NodeId, Value> values)
    {
        var results = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < graph.Nodes.Count; i++)
        {
            results[(i + 1).ToString(CultureInfo.InvariantCulture)] = values[graph.Nodes[i].Id] switch
            {
                PartValue p => $"solid {Number(p.Part.Volume)} {Number(p.Part.Area)}",
                SketchValue k => $"sketch {Number(k.Sketch.Area)}",
                NumberValue n => $"number {Number(n.Number)} {n.Dimension}",
                ErrorValue e => $"error {e.Code}",
                var v => v.Kind.ToString(),
            };
        }

        return results;
    }

    private static string Number(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    // A hash of every float and index of the mesh: the same bits, or not.
    private static string Hash(SceneItem item)
    {
        ulong h = 14695981039346656037;
        void Add(uint x)
        {
            h = (h ^ x) * 1099511628211;
        }

        foreach (var f in item.Vertices)
        {
            Add(BitConverter.SingleToUInt32Bits(f));
        }

        foreach (var i in item.Indices)
        {
            Add(i);
        }

        foreach (var f in item.EdgePoints)
        {
            Add(BitConverter.SingleToUInt32Bits(f));
        }

        return h.ToString("X16", CultureInfo.InvariantCulture);
    }

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));

    private static Node Node(string operation, params (string, Argument)[] arguments) => Core.Graphs.Node.Create(operation, 1, arguments);

    private static Call Selector(Core.Selection.SelectorOf of, string steps) =>
        Selectors.Inline(of, Core.Selection.SelectorSteps.Parse(steps), Above.Instance);

    /// <summary>A box with every edge filleted, shelled to 2 mm walls with its top open: an enclosure.</summary>
    private static Graph FilletShell()
    {
        var box = Node("part.box", ("length", Mm(80)), ("width", Mm(60)), ("height", Mm(40)));
        var rounded = Node("op.fillet", ("shape", Above.Instance), ("edges", Selector(Core.Selection.SelectorOf.Edges, "")), ("radius", Mm(5)));
        var shell = Node("op.shell", ("shape", Above.Instance), ("openings", Selector(Core.Selection.SelectorOf.Faces, ".GroupBy(Axis.Z).Last()")),
                         ("thickness", Mm(2)), ("side", new Literal(new ChoiceValue("Inside"))));
        return Graph.Of(box, rounded, shell);
    }

    /// <summary>A plate with a 14 × 14 grid of holes: a pattern of a pattern, cut from it.</summary>
    private static Graph HoleGrid()
    {
        var plate = Node("part.box", ("length", Mm(150)), ("width", Mm(150)), ("height", Mm(6))).WithName("plate");
        var pin = Node("part.cylinder", ("radius", Mm(2.5)), ("height", Mm(20)));
        var placed = Node("op.move", ("shape", Above.Instance), ("offset", new Literal(new VectorValue(-65, -65, -5))));
        var row = Node("op.pattern-line", ("shape", Above.Instance), ("step", new Literal(new VectorValue(10, 0, 0))), ("count", Plain(14)),
                       ("result", new Literal(new ChoiceValue("New solid"))));
        var grid = Node("op.pattern-line", ("shape", Above.Instance), ("step", new Literal(new VectorValue(0, 10, 0))), ("count", Plain(14)),
                        ("result", new Literal(new ChoiceValue("Cut"))), ("target", new NodeReference(plate.Id)));
        return Graph.Of(plate, pin, placed, row, grid);
    }

    /// <summary>A constrained sketch of 41 lines, a staircase closed by a diagonal, every step's length a dimension;
    /// extruded.</summary>
    private static Graph SketchChain()
    {
        const int steps = 20;
        var text = new StringBuilder();
        var names = new List<string>();
        double x = 0, y = 0;
        for (var i = 0; i < steps; i++)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"line h{i} ({x}, {y}) ({x + 4}, {y})");
            text.AppendLine(CultureInfo.InvariantCulture, $"line v{i} ({x + 4}, {y}) ({x + 4}, {y + 3})");
            names.Add($"h{i}");
            names.Add($"v{i}");
            x += 4;
            y += 3;
        }

        text.AppendLine(CultureInfo.InvariantCulture, $"line back ({x}, {y}) (0, 0)");
        names.Add("back");
        for (var i = 0; i < names.Count; i++)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"coincident {names[i]}.end {names[(i + 1) % names.Count]}.start");
        }

        for (var i = 0; i < steps; i++)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"horizontal h{i}");
            text.AppendLine(CultureInfo.InvariantCulture, $"vertical v{i}");
            text.AppendLine(CultureInfo.InvariantCulture, $"length h{i} = 4 mm");
            text.AppendLine(CultureInfo.InvariantCulture, $"length v{i} = 3 mm");
        }

        text.AppendLine("fix h0.start");
        var outline = Core.Sketching.SketchNodes.Create(text.ToString()).WithName("outline");
        var solid = Node("op.extrude-sketch", ("sketch", Above.Instance), ("distance", Mm(5)));
        return Graph.Of(outline, solid);
    }
}
