using System.Text.Json;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What the app lets a maker build and save, it can open: the writer, the reader and the per-edit check agree on how
/// deeply a graph may nest (<see cref="GraphFile.MaxDepth"/>). Groups sixteen deep once saved and then wouldn't open.
/// </summary>
public sealed class FileDepthTests
{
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

    // Loops inside loops, each working on the one around it.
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

    // Groups, with the long sum in the innermost.
    private static Graph Together(int n) => Together(n, n);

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
        "groups and an expression" => Together,
        _ => Selectors,
    };

    // How deep the JSON a graph's file holds goes: the most containers open at once.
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

    // The most of a construct a file holds: the largest n whose graph the check lets be made.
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
    [MemberData(nameof(Constructs))]
    public void The_deepest_graph_the_check_allows_saves_and_opens_the_same(string construct)
    {
        var nested = Of(construct);
        var most = Most(nested);
        var deepest = nested(most);
        var text = GraphFile.Write(deepest);
        Assert.True(Depth(text) <= GraphFile.MaxDepth);
        var opened = GraphFile.Read(text);
        Assert.Equal(text, GraphFile.Write(opened));
        var before = 0;
        while (Depth(GraphFile.Write(nested(before + 1))) <= 64)
        {
            before++;
        }

        TestContext.Current.TestOutputHelper?.WriteLine($"{construct}: {most} deep, {Depth(text)} levels of JSON (the reader's limit, {GraphFile.MaxDepth}); {before} deep under JSON's default of 64");
    }

    [Theory]
    [MemberData(nameof(Constructs))]
    public void One_step_deeper_is_refused_plainly_by_the_check_and_by_a_save(string construct)
    {
        var nested = Of(construct);
        var deeper = nested(Most(nested) + 1);
        var problem = Assert.IsType<GraphFileException>(GraphFile.Problem(deeper));
        Assert.True(problem.IsLimit);
        Assert.Contains("nested too deeply for a file to hold", problem.Message, StringComparison.Ordinal);
        Assert.Contains(GraphFile.MaxDepth.ToString(System.Globalization.CultureInfo.InvariantCulture), problem.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("JSON", problem.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("CurrentDepth", problem.Message, StringComparison.Ordinal);

        // A save refuses it too, and leaves the stream as it was: never half a file.
        using var stream = new MemoryStream();
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Write(deeper, stream));
        Assert.True(refused.IsLimit);
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void The_refusal_names_where_from_the_outermost_node_in()
    {
        var deeper = Groups(Most(Groups) + 1);
        var message = GraphFile.Fault(deeper)!;
        Assert.StartsWith("node 1, block \"nodes\", node 1, block \"nodes\"", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Groups_nest_as_deeply_as_the_evaluator_runs_blocks_and_more()
    {
        // Sixteen groups deep once saved, and wouldn't open (the reader's limit was JSON's default, 64). The evaluator runs
        // blocks 32 inside each other; a file holds them, with room for an expression inside.
        Assert.Null(GraphFile.Fault(Groups(16)));
        Assert.Null(GraphFile.Fault(Together(32, 20)));
        var sixteen = Groups(16);
        Assert.Equal(GraphFile.Write(sixteen), GraphFile.Write(GraphFile.Read(GraphFile.Write(sixteen))));
    }

    [Fact]
    public void A_file_nested_too_deeply_says_so_plainly_on_opening()
    {
        // Made by something else: a group the writer would refuse, written past it by hand, deeper than the reader opens.
        var inner = "{\"id\": \"aaaaaaaaaa\", \"operation\": \"part.box\", \"arguments\": {}}";
        for (var i = 0; i < GraphFile.MaxDepth; i++)
        {
            inner = $"{{\"id\": \"g{i:D9}\", \"operation\": \"value.group\", \"arguments\": {{}}, \"blocks\": [{{\"name\": \"nodes\", \"nodes\": [{inner}]}}]}}";
        }

        var text = $"{{\"format\": \"swarf\", \"version\": {GraphFile.Version}, \"draft\": {GraphFile.Draft}, {FileSettings.Json} \"nodes\": [{inner}]}}";
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Read(text));
        Assert.True(refused.IsLimit);
        Assert.StartsWith("This file is nested more deeply than Swarf opens", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("JSON", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("depth", refused.Message, StringComparison.Ordinal);

        // And JSON that is simply broken is still said to be so.
        Assert.StartsWith("Not a Swarf file", Assert.Throws<GraphFileException>(() => GraphFile.Read("{\"format\": ")).Message, StringComparison.Ordinal);
    }
}
