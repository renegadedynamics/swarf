using System.Globalization;
using System.Text.Json;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What the app lets a maker build and save, it can open: the per-edit check, the writer and the reader agree on how
/// deeply a graph may nest, by one count made by the walk that writes the file (<see cref="GraphFile.Depths"/>). Two
/// limits: blocks as deep as the evaluator works them out (<see cref="Evaluator.MaxBlocks"/>), and the file's JSON
/// (<see cref="GraphFile.MaxDepth"/>), which long expressions meet. Groups fifteen deep once saved and then wouldn't open.
/// </summary>
public sealed class FileDepthTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // ----- Nesting, each construct

    // Groups inside groups, a box in the innermost.
    private static Graph Groups(int n)
    {
        var inner = Box(1, 1, 1);
        for (var i = 0; i < n; i++)
        {
            inner = Node(Flow.Group).WithBlocks(Block.Of("nodes", inner));
        }

        return Graph.Of(inner);
    }

    // Loops inside loops.
    private static Graph Loops(int n)
    {
        var box = Box(1, 1, 1);
        Node? inner = null;
        for (var i = 0; i < n; i++)
        {
            var loop = Node("flow.repeat", ("count", Plain(1)));
            inner = loop.WithBlocks(Block.Of("body", inner is null ? [] : [inner]));
        }

        return Graph.Of(box, inner!);
    }

    // A function whose body holds groups inside groups.
    private static Graph InABody(int n)
    {
        var body = Groups(n).Nodes;
        return Graph.Of(Box(1, 1, 1)) with { Functions = SchematiqList.Create(new Function("fn.deep", "Deep", SchematiqList.Empty<FunctionInput>(), body)) };
    }

    // A Number node whose expression is a long sum: 1 + 1 + 1 …, each sum inside the next.
    private static Graph Expression(int n)
    {
        Argument sum = Plain(1);
        for (var i = 0; i < n; i++)
        {
            sum = S.Expression(sum, "+", Plain(1));
        }

        return Graph.Of(Node("value.number", ("value", sum), ("kind", Choice("number"))));
    }

    // Groups, with a long sum in the innermost.
    private static Graph Together(int groups, int sums)
    {
        Node inner = Expression(sums).Nodes[0];
        for (var i = 0; i < groups; i++)
        {
            inner = Node(Flow.Group).WithBlocks(Block.Of("nodes", inner));
        }

        return Graph.Of(inner);
    }

    // A fillet of the edges round a box's top face, by a selector whose step takes another selector, in groups.
    private static Graph Selectors(int n)
    {
        var box = Box(10, 10, 10);
        var top = new Selector(Selects.Faces, Ref(box), SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), null);
        Node inner = Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(box), SelectorSteps.Of([new OfStep(top, EdgeLoop.Outer)]), null)), ("radius", Mm(1)));
        for (var i = 0; i < n; i++)
        {
            inner = Node(Flow.Group).WithBlocks(Block.Of("nodes", inner));
        }

        return Graph.Of(box, inner);
    }

    public static TheoryData<string> Constructs() => ["groups", "loops", "a function's body", "an expression", "groups and an expression", "a selector's step"];

    private static Func<int, Graph> Of(string construct) => construct switch
    {
        "groups" => Groups,
        "loops" => Loops,
        "a function's body" => InABody,
        "an expression" => Expression,
        "groups and an expression" => n => Together(20, n), // twenty groups, and a sum inside them
        _ => Selectors,
    };

    // How deep JSON goes: the most containers open at once.
    private static int Depth(string json)
    {
        var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(json), new JsonReaderOptions { MaxDepth = int.MaxValue });
        var most = 0;
        while (reader.Read())
        {
            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                most = Math.Max(most, reader.CurrentDepth + 1);
            }
        }

        return most;
    }

    // The most of a construct the check lets be made.
    private static int Most(Func<int, Graph> nested)
    {
        var n = 0;
        while (GraphFile.Fault(nested(n + 1)) is null)
        {
            n++;
        }

        return n;
    }

    [Theory]
    [InlineData("groups", Evaluator.MaxBlocks, true)]
    [InlineData("loops", Evaluator.MaxBlocks, true)]
    [InlineData("a function's body", Evaluator.MaxBlocks - 1, true)]
    [InlineData("a selector's step", Evaluator.MaxBlocks, true)]
    [InlineData("an expression", 125, false)]
    [InlineData("groups and an expression", 85, false)]
    public void The_deepest_graph_the_check_allows_saves_and_opens_the_same_and_one_more_is_refused_plainly(string construct, int deepest, bool blocks)
    {
        var nested = Of(construct);
        Assert.Equal(deepest, Most(nested));
        var text = GraphFile.Write(nested(deepest));
        Assert.True(Depth(text) <= GraphFile.MaxDepth);
        Assert.Equal(text, GraphFile.Write(GraphFile.Read(text)));
        Assert.Equal(Depth(text), GraphFile.Depths(nested(deepest)).Json);

        var deeper = nested(deepest + 1);
        var problem = Assert.IsType<GraphFileException>(GraphFile.Problem(deeper));
        Assert.True(problem.IsLimit);
        Assert.Contains(blocks ? "inside each other, and Swarf works them out at most" : "nested too deeply for a file to hold", problem.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("JSON", problem.Message, StringComparison.Ordinal);
        Assert.True(problem.Message.Length < 500, problem.Message); // brief: never a level said for each level
        Assert.False(GraphFile.Fits(deeper));

        // A save refuses it too, and writes nothing.
        using var stream = new MemoryStream();
        Assert.True(Assert.Throws<GraphFileException>(() => GraphFile.Write(deeper, stream)).IsLimit);
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void The_refusal_names_the_outermost_node_and_where_inside_it_once()
    {
        var message = GraphFile.Fault(Groups(Evaluator.MaxBlocks + 1))!;
        Assert.StartsWith($"node 1, at node 1 inside it: this would put blocks", message, StringComparison.Ordinal);
        Assert.Contains($"at most {Evaluator.MaxBlocks} deep. Take something out of the blocks round it.", message, StringComparison.Ordinal);
        Assert.Contains("in a function's body, as its call is one more", GraphFile.Fault(InABody(Evaluator.MaxBlocks))!, StringComparison.Ordinal);
    }

    // ----- One count, the writer's

    private static string KeptFiles()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "files", GraphFile.Version.ToString(CultureInfo.InvariantCulture));
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("No tests/files folder above the tests.");
    }

    [Fact]
    public void The_count_is_the_written_files_depth_for_every_kept_file()
    {
        var files = Directory.GetFiles(KeptFiles(), "*.swarf", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToList();
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var graph = GraphFile.Read(File.ReadAllText(file));
            var written = GraphFile.Write(graph);
            Assert.True(Depth(written) == GraphFile.Depths(graph).Json, $"{Path.GetFileName(file)}: written {Depth(written)}, counted {GraphFile.Depths(graph).Json}");
        }
    }

    [Fact]
    public async Task The_count_is_the_written_files_depth_for_a_hundred_graphs_made_at_random()
    {
        // Made from a seed, so the same each time: boxes, moves, fillets and chamfers by selectors (remembered, so their
        // expectations are written raw), sketches, sums, groups, lists, loops and ifs inside each other, and functions.
        for (var seed = 0; seed < 100; seed++)
        {
            var random = new Random(seed);
            var graph = await Filled(Graph.Of([.. Made(random, 0, random.Next(1, 6))]) with
            {
                Functions = random.Next(3) == 0
                    ? SchematiqList.Create(new Function("fn.f", "F", SchematiqList.Create(new FunctionInput("x", ValueKind.Number, Dimension.Length, Mm(2))),
                        SchematiqList.Create(Node("part.box", ("length", new Input("x")), ("width", Mm(3)), ("height", Mm(4))))))
                    : SchematiqList.Empty<Function>(),
            });
            var written = GraphFile.Write(graph);
            Assert.True(Depth(written) == GraphFile.Depths(graph).Json, $"seed {seed}: written {Depth(written)}, counted {GraphFile.Depths(graph).Json}");
            Assert.Equal(Depth(written), GraphFile.Depths(GraphFile.Read(written)).Json);
        }
    }

    private static List<Node> Made(Random random, int level, int count)
    {
        var nodes = new List<Node> { Box(10 + random.Next(10), 8, 6) };
        for (var i = 1; i < count; i++)
        {
            var before = nodes[^1];
            Argument sum = Mm(1);
            for (var k = random.Next(4); k > 0; k--)
            {
                sum = S.Expression(sum, "+", Mm(1));
            }

            nodes.Add((random.Next(level < 4 ? 9 : 5)) switch
            {
                0 => Node("op.move", ("shape", Ref(before)), ("by", Vector(random.Next(5), 0, 0))),
                1 => Node("op.fillet", ("edges", Select("select.edges", Ref(before), ".ParallelTo(Axis.Z)")), ("radius", Mm(0.5))),
                2 => Node("op.chamfer", ("edges", Select("select.edges", Ref(before), ".GroupBy(Axis.Z).Last()")), ("length", Mm(0.5))),
                3 => Node("value.number", ("value", sum), ("kind", Choice("length"))),
                4 => Rect(4 + random.Next(4), 3),
                5 => Node(Flow.Group).WithBlocks(Block.Of("nodes", [.. Made(random, level + 1, random.Next(1, 4))])),
                6 => Node("value.list").WithBlocks(Block.Of("items", [.. Made(random, level + 1, random.Next(1, 3))])),
                7 => Node("flow.repeat", ("count", Plain(1)), ("from", Ref(before))).WithBlocks(Block.Of("body", [.. Made(random, level + 1, random.Next(1, 3))])),
                _ => Node("flow.if", ("condition", new Literal(new BooleanValue(true))), ("from", Ref(before)))
                    .WithBlocks(Block.Of("then", [.. Made(random, level + 1, random.Next(1, 3))]), Block.Of("else")),
            });
        }

        return nodes;
    }

    // ----- Blocks deeper than the evaluator runs, in a file made elsewhere

    [Fact]
    public async Task Blocks_nested_too_deeply_in_an_opened_file_are_said_once_at_the_node_in_one_sentence()
    {
        // Written past the check (by hand, or an older build), within the file's own limit: it opens, as nothing is lost.
        var graph = Groups(Evaluator.MaxBlocks + 8);
        var results = await new Evaluator().Evaluate(graph, Token);
        var outer = Assert.IsType<ErrorValue>(results[graph.Nodes[0].Id]);
        Assert.Equal(Evaluator.TooDeep, outer.Code);
        Assert.DoesNotContain("failed:", outer.Message, StringComparison.Ordinal); // not wrapped once for each group round it
        Assert.Equal("Take something out of the blocks round it.", outer.Try);
        Assert.Equal(1, outer.Message.Split("Blocks nest").Length - 1);
    }

    [Fact]
    public void A_file_nested_too_deeply_says_so_plainly_on_opening()
    {
        // Made by something else, deeper than the reader opens: a long sum written by hand.
        var sum = "{\"number\": 1}";
        for (var i = 0; i < GraphFile.MaxDepth; i++)
        {
            sum = $"{{\"call\": \"math.add\", \"arguments\": {{\"a\": {sum}, \"b\": {{\"number\": 1}}}}}}";
        }

        var node = $"{{\"id\": \"aaaaaaaaaa\", \"operation\": \"value.number\", \"arguments\": {{\"value\": {sum}}}}}";
        var text = $"{{\"format\": \"swarf\", \"version\": {GraphFile.Version}, \"draft\": {GraphFile.Draft}, {FileSettings.Json} \"nodes\": [{node}]}}";
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(text));
        Assert.True(refused.IsLimit);
        Assert.Equal($"This file is nested more deeply than Swarf opens: expressions, selectors and blocks inside each other may go {GraphFile.MaxDepth} " +
                     "levels into a Swarf file, and this one goes further.", refused.Message);

        // And JSON that is simply broken is still said to be so.
        Assert.StartsWith("Not a Swarf file", Assert.Throws<GraphFileException>(() => GraphFile.Read("{\"format\": ")).Message, StringComparison.Ordinal);
    }
}
