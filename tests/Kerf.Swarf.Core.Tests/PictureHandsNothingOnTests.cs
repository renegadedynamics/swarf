using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Imports;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A reference image hands nothing on (<see cref="HandingOn.HandsNothingOn"/>, the one rule it shares with a node off with
/// nothing to hand on): put as the last node of every block of every kept file (a group, a list, a loop's body, a branch,
/// a function's body) or at the end of the graph, it leaves the graph's result, its STL and the built C# what they were.
/// The ordinary run takes the top-level files and every eighth of the rest; <c>SWARF_EXPORT_ALL=1</c> takes them all.
/// </summary>
[Kerf.Swarf.Tests.RunsLong(168, "One case puts a picture last in every block of every kept file: 168 s for the longest, the three slowest classes run together (25 December 2026).")]
public sealed class PictureHandsNothingOnTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Node Picture(bool fails = false) =>
        fails
            ? Node(BuiltIn.ImportImageId) // no file: the node's own error, which it still hands on to nothing
            : Node(BuiltIn.ImportImageId, ("file", new Literal(ImportFiles.Embedded("photo.png", ReferenceImageTests.PngHeader(200, 100)))));

    private static bool Same(Value? a, Value? b) => (a, b) switch
    {
        (null, null) => true,
        (ErrorValue x, ErrorValue y) => x.Code == y.Code,
        _ => a?.Summary == b?.Summary,
    };

    private static byte[]? Stl(Graph graph, IReadOnlyDictionary<NodeId, Value> results)
    {
        try
        {
            return ShapeExport.Write(graph, results, ShapeFormat.Stl, Token).Data;
        }
        catch (ShapeExportException)
        {
            return null;
        }
    }

    [Fact]
    public async Task A_picture_last_in_any_block_of_any_kept_file_leaves_the_result_the_export_and_the_code_as_they_were()
    {
        var root = ExportSweep.Root();
        var all = Environment.GetEnvironmentVariable(SuppressExportSweepTests.AllSwitch) == "1";
        var files = ExportSweep.KeptFiles(root).Where(f => !ExportSweepTests.KnownFaults.ContainsKey(f) && !ExportSweepTests.Unwritable.ContainsKey(f)).ToList();
        files = all ? files : [.. files.Where((f, i) => !f.Contains('/') || i % 8 == 0)];
        var cases = new List<(string Where, string Code, Value? Expected, IReadOnlySet<string> Warned)>();
        var failures = new List<string>();
        var evaluator = new Evaluator();
        var variantCount = 0;
        foreach (var file in files)
        {
            var graph = GraphFile.Read(await File.ReadAllTextAsync(Path.Combine(root, file), Token));
            var variants = new List<(string, Graph)> { ("top level", graph with { Nodes = graph.Nodes.Push(Picture()) }), ("top level, failed", graph with { Nodes = graph.Nodes.Push(Picture(fails: true)) }) };
            foreach (var node in graph.EveryNode().Where(n => n.Blocks.Count > 0 && n.Operation != Flow.Sketch))
            {
                foreach (var block in node.Blocks)
                {
                    variants.Add(($"{node.Name ?? node.Operation}.{block.Name}", graph.Replace(node.WithBlock(block.Name, block.Nodes.Push(Picture())))));
                }
            }

            for (var i = 0; i < graph.Functions.Count; i++)
            {
                var f = graph.Functions[i];
                variants.Add(($"function {f.Name}", graph with { Functions = graph.Functions.SetItem(i, f with { Body = f.Body.Push(Picture()) }) }));
            }

            var baseResults = await evaluator.Evaluate(graph, Token);
            var baseExpected = ExportSweep.Expected(graph, baseResults);
            var baseStl = all || !file.Contains('/') ? Stl(graph, baseResults) : null;
            foreach (var (where, g) in variants)
            {
                variantCount++;
                var results = await evaluator.Evaluate(g, Token);
                var expected = ExportSweep.Expected(g, results);
                if (!Same(baseExpected, expected))
                {
                    failures.Add($"{file} [{where}]: the graph's result changed: was {baseExpected?.Summary}, now {expected?.Summary}");
                }

                if (baseStl is not null && Stl(g, results) is var stl && !(stl ?? []).AsSpan().SequenceEqual(baseStl))
                {
                    failures.Add($"{file} [{where}]: the STL changed");
                }

                try
                {
                    cases.Add(($"{file} [{where}]", CSharpExport.Export(g), expected, ExportSweep.Warned(results)));
                }
                catch (ExportException e)
                {
                    var same = expected is ErrorValue failed ? failed.Code == e.Code : expected is null && e.Code == ExportException.Nothing;
                    if (!same)
                    {
                        failures.Add($"{file} [{where}]: the C# refused ({e.Code}) where the graph gives {expected?.Summary ?? "nothing"}: {e.Message}");
                    }
                }
            }
        }

        var built = ExportSweep.Build([.. cases.Select(c => c.Code)]);
        for (var i = 0; i < cases.Count; i++)
        {
            if (!ExportSweep.Same(cases[i].Expected, built[i], out var why, cases[i].Warned))
            {
                failures.Add($"{cases[i].Where}: {why}");
            }
        }

        output.WriteLine($"{files.Count} files, {variantCount} with a picture added, {cases.Count} built.");
        Assert.True(failures.Count == 0, $"{failures.Count} failures:\n{string.Join("\n", failures.Take(40))}");
    }

    [Fact]
    public async Task A_groups_picture_named_by_a_later_node_is_refused_by_the_code_as_by_the_graph()
    {
        // The second review: the graph gave swarf.no-property, the code a KeyNotFoundException with no code.
        var cases = new List<(Graph Graph, Value? Expected)>();
        foreach (var inner in new[] { new[] { Picture().Named("p1"), Picture().Named("p2") }, new[] { Box(3, 3, 3).Named("inner"), Picture().Named("p1") } })
        {
            var a = Box(10, 10, 10).Named("a");
            var group = Node("value.group").Named("g").WithBlocks(Block.Of("nodes", inner));
            var member = Node("op.move", ("shape", new PathReference(Ref(group), Schematiq.Collections.SchematiqList.Create<PathStep>(new NameStep("p1")))), ("by", Vector(1, 0, 0)));
            var graph = Graph.Of(a, group, member);
            var results = await new Evaluator { Caches = false }.Evaluate(graph, Token);
            Assert.Equal("swarf.no-property", Assert.IsType<ErrorValue>(results[member.Id]).Code);
            cases.Add((graph, ExportSweep.Expected(graph, results)));
        }

        var built = ExportSweep.Build([.. cases.Select(c => CSharpExport.Export(c.Graph))]);
        for (var i = 0; i < cases.Count; i++)
        {
            Assert.True(ExportSweep.Same(cases[i].Expected, built[i], out var why), why);
            var thrown = Assert.IsAssignableFrom<Exception>(built[i]);
            Assert.Equal("Refused", thrown.GetType().Name); // the program's own refusal, never KeyNotFoundException
            Assert.StartsWith("swarf.no-property", thrown.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_list_and_a_group_leave_a_picture_out_and_a_join_of_the_list_is_what_it_was()
    {
        var a = Box(10, 10, 10).Named("a");
        var box = Box(5, 5, 5);
        var tools = Node("value.list").Named("tools").WithBlocks(Block.Of("items", box, Picture().Named("photo")));
        var joined = Node("op.join", ("target", Ref(a)), ("tool", Ref(tools)));
        var count = Node("list.count", ("list", Ref(tools)));
        var group = Node("value.group").Named("g").WithBlocks(Block.Of("nodes", Box(3, 3, 3).Named("inner"), Picture().Named("photo")));
        var results = await new Evaluator { Caches = false }.Evaluate(Graph.Of(a, tools, joined, count, group), Token);
        Assert.Equal(1, Assert.IsType<NumberValue>(results[count.Id]).Number);
        Assert.Equal(1000, Assert.IsType<PartValue>(results[joined.Id]).Part.Volume, 6);
        var g = Assert.IsType<GroupValue>(results[group.Id]);
        Assert.Equal(["inner"], g.Named.Keys);
        Assert.Equal(27, Assert.IsType<PartValue>(g.Shape).Part.Volume, 6);
    }
}
