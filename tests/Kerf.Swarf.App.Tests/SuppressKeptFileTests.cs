using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Suppressing a node (D2 of docs/format-4.md, "Suppress") over every kept file, every step of the model in it: switching
/// it off and back on leaves the file byte for byte as it was; while it is off, what the evaluator says is off is exactly
/// what the rule says (HandingOn.Offs, which the rows, the tools and the exports read), nothing that was working fails
/// for it but by the input's own check, and the uncached evaluator agrees with the cached one; and what is remembered
/// (a selector's expect, a sketch's snapshot) is never paid through the step that is off.
/// </summary>
public sealed class SuppressKeptFileTests
{
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files", "4");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files/4 folder above the tests.");
    }

    // Every kept file, by its path under tests/files/4 with forward slashes, in order.
    public static TheoryData<string> Files()
    {
        var root = Root();
        var data = new TheoryData<string>();
        foreach (var path in Directory.EnumerateFiles(root, "*.swarf", SearchOption.AllDirectories)
                                      .Select(p => Path.GetRelativePath(root, p).Replace(Path.DirectorySeparatorChar, '/'))
                                      .Order(StringComparer.Ordinal))
        {
            data.Add(path);
        }

        return data;
    }

    private static Graph Open(string file) => GraphFile.Read(File.ReadAllText(Path.Combine(Root(), file)));

    [Theory]
    [MemberData(nameof(Files))]
    public async Task Each_step_suppressed_and_back_leaves_the_file_as_it_was_and_off_is_the_rules(string file)
    {
        var graph = Open(file);
        var written = GraphFile.Write(graph);
        var evaluator = new Evaluator();
        var before = await evaluator.Evaluate(graph, Token);
        foreach (var node in graph.EveryNode().Where(n => HandingOn.CanSuppress(graph, n.Id)).ToList())
        {
            var s = Commands.Opened(graph, file);
            var on = !node.Suppressed;
            var off = Commands.Suppress(s, node.Id, on);
            Assert.Null(off.Refusal);
            var back = Commands.Suppress(off, node.Id, !on);
            Assert.Equal(written, GraphFile.Write(back.Graph));
            Assert.Equal(written, GraphFile.Write(Commands.Undo(Commands.Undo(back)).Graph)); // and by undo
            if (!on)
            {
                continue; // already off in the file: its results are the file's own
            }

            // While it is off: the evaluator's off nodes are the rule's, each naming the rule's root.
            var results = await evaluator.Evaluate(off.Graph, Token);
            var offs = HandingOn.Offs(off.Graph, Registry.Default);
            foreach (var (id, value) in results)
            {
                if (value is OffValue o)
                {
                    Assert.True(offs.TryGetValue(id, out var rule), $"{file}, {Name(graph, node)} off: {Name(graph, id)} is off, and the rule doesn't say so.");
                    Assert.Equal(rule.Root, o.Root);
                    Assert.Equal(rule.Passes, o.Passed is not null);
                }
                else if (offs.ContainsKey(id) && value is not ErrorValue { Code: "swarf.not-taken" or "swarf.no-passes" })
                {
                    Assert.Fail($"{file}, {Name(graph, node)} off: the rule says {Name(graph, id)} is off, and the evaluator gave {value.Summary}.");
                }
            }

            // Nothing that is off is listed as a problem.
            Assert.DoesNotContain(Problems.Of(Commands.WithResults(off, off.Graph, results, evaluating: false)).Items, p => offs.ContainsKey(p.Node) && p.Kind == ProblemKind.Error);
        }

        // Back on, the very results: from the cache, as they were.
        var again = await evaluator.Evaluate(graph, Token);
        foreach (var (id, value) in before)
        {
            Assert.Equal(value.GetType(), again[id].GetType());
        }
    }

    [Theory]
    [MemberData(nameof(Files))]
    public async Task The_uncached_evaluator_agrees_with_a_step_suppressed(string file)
    {
        var graph = Open(file);
        var cached = new Evaluator();
        await cached.Evaluate(graph, Token); // warm, as the app's is
        foreach (var node in graph.Nodes.Where(n => !n.Suppressed))
        {
            var off = graph.Replace(node with { Suppressed = true });
            var a = await cached.Evaluate(off, Token);
            var b = await new Evaluator { Caches = false }.Evaluate(off, Token);
            foreach (var (id, value) in a)
            {
                Assert.True(Same(value, b[id]), $"{file}, {Name(graph, node)} off: {Name(graph, id)} is {value.Summary} cached and {b[id].Summary} worked out afresh.");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Files))]
    public async Task Nothing_is_remembered_through_a_step_that_is_off(string file)
    {
        var graph = Open(file);
        foreach (var node in graph.Nodes.Where(n => !n.Suppressed))
        {
            var off = graph.Replace(node with { Suppressed = true });
            // Every selector after it made to owe what it selects, and every sketch its snapshot: a fill must pay none of
            // those downstream of the step, which would remember the model without it.
            var owing = Owing(off);
            var filled = await Selectors.Filled(owing, new Evaluator(), Token);
            var through = HandingOn.Downstream(off);
            foreach (var (place, selector) in Selectors.All(filled))
            {
                if (through.Contains(place.Node))
                {
                    Assert.True(selector.Steps is null || selector.IsOwed, // one with no rule yet is owed nothing
                        $"{file}, {Name(graph, node)} off: the selector at {Name(graph, place.Node)} was paid through it.");
                }
            }
        }
    }

    // A graph with every selector forgetting what it remembers: each owed, as one an assistant's text gave a rule is.
    private static Graph Owing(Graph graph) =>
        Selectors.All(graph).Aggregate(graph, (g, found) => found.Selector.Steps is null ? g
            : g.Replace(SelectorPlace.With(g[found.Place.Node], found.Place.Path, s => Selectors.Make(s.Selects, s.Steps, s.Of))));

    private static bool Same(Value a, Value b) => (a, b) switch
    {
        (OffValue x, OffValue y) => x.Root == y.Root && (x.Passed is null) == (y.Passed is null) && (x.Passed is null || Same(x.Passed, y.Passed!)),
        (PartValue x, PartValue y) => Math.Abs(x.Part.Volume - y.Part.Volume) <= 1e-6 * Math.Max(1, Math.Abs(x.Part.Volume)),
        (ErrorValue x, ErrorValue y) => x.Code == y.Code,
        _ => a.GetType() == b.GetType(),
    };

    private static string Name(Graph graph, Node node) => Name(graph, node.Id);

    private static string Name(Graph graph, NodeId id) => graph.Find(id)?.Node is { } n ? n.Name ?? $"{n.Operation} {id}" : id.ToString();
}
