using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// What the nodes of a block work on (C8), where blocks nest: a loop in an if, both in a function; the first node of a
/// group, of a list and of a branch; an empty branch; a selector in a loop's body. Each result is the one these graphs
/// gave when "the node above" was in the model (they were written with it, and pinned, before it left): inputs being
/// references by id (docs/format-4.md, D1 and D3) alters how an input is written, never what a graph makes. Every
/// input here is written out, as a file holds it: a reference to a node, to the block's owner for what the block works
/// on, and From on the if or the loop.
/// </summary>
public sealed class BlockInputTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    private static double VolumeOf(Value v) => Assert.IsType<PartValue>(v).Part.Volume;

    private static Literal Bool(bool b) => new(new BooleanValue(b));

    // A loop that cuts a hole of radius 2 through its running result, a pitch along X further each pass, starting from
    // what it is given.
    private static Node Drilling(Argument count, double pitch, Argument from)
    {
        var loop = Node("flow.repeat", ("count", count), ("from", from));
        var x = Calc(new LoopVariable(loop.Id), "×", Mm(pitch));
        var vector = Node("value.vector", ("x", Ref(x)));
        var hole = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20)), ("align", Choice("centre")));
        var placed = Node("op.move", ("shape", Ref(hole)), ("by", Ref(vector)));
        var cut = Node("op.cut", ("target", Ref(loop)), ("tool", Ref(placed)));
        return loop.WithBlocks(Block.Of("body", x, vector, hole, placed, cut));
    }

    private static Graph LoopInAnIf(bool condition)
    {
        var plate = Box(60, 20, 5);
        var test = Node("flow.if", ("condition", Bool(condition)), ("from", Ref(plate)));
        // The loop is the branch's first node: it starts from what the if works on, by a reference to the if.
        return Graph.Of(plate, test.WithBlocks(Block.Of("then", Drilling(Plain(2), 20, Ref(test))), Block.Of("else")));
    }

    [Theory]
    [InlineData(true, 6000 - 2 * Math.PI * 4 * 5)] // the loop starts from the plate the if was given
    [InlineData(false, 6000.0)]                    // the empty branch gives the plate
    public async Task A_loop_in_an_if_works_on_what_the_if_was_given(bool condition, double volume)
    {
        var graph = LoopInAnIf(condition);
        Assert.Equal(volume, VolumeOf((await Run(graph))[graph.Nodes[^1].Id]), 3);
    }

    // Drill(shape, count): the shape with count holes, 10 mm apart, if count is more than 0; else the shape as it is.
    private static Graph LoopInAnIfInAFunction(bool fromTheInput = false)
    {
        var any = Compare(new Input("count"), ">", Plain(0));
        var start = Node("op.move", ("shape", new Input("shape")), ("by", Vector(0, 0, 0)));
        // The if works on the node before it, as it did by its place; or, as it now can, on the function's input itself.
        var test = Node("flow.if", ("condition", Ref(any)), ("from", fromTheInput ? new Input("shape") : Ref(start)));
        test = test.WithBlocks(Block.Of("then", Drilling(new Input("count"), 10, Ref(test))), Block.Of("else"));
        var drill = new Function("fn.drill", "Drill",
            SchematiqList.Create(new FunctionInput("shape", ValueKind.Part), new FunctionInput("count", ValueKind.Number, Dimension.None, new Literal(new NumberValue(2, Dimension.None)))),
            fromTheInput ? SchematiqList.Create(any, test) : SchematiqList.Create(any, start, test));
        var plate = Box(60, 20, 5);
        var three = Graphs.Node.Create("fn.drill", 1, ("shape", Ref(plate)), ("count", Plain(3)));
        var none = Graphs.Node.Create("fn.drill", 1, ("shape", Ref(plate)), ("count", Plain(0)));
        var usual = Graphs.Node.Create("fn.drill", 1, ("shape", Ref(plate)));
        return Graph.Of(plate, three, none, usual) with { Functions = SchematiqList.Create(drill) };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_loop_in_an_if_in_a_function_works_on_the_functions_input(bool fromTheInput)
    {
        var graph = LoopInAnIfInAFunction(fromTheInput);
        var results = await Run(graph);
        Assert.Equal(6000 - 3 * Math.PI * 4 * 5, VolumeOf(results[graph.Nodes[1].Id]), 3);
        Assert.Equal(6000, VolumeOf(results[graph.Nodes[2].Id]), 6); // no holes: the else branch, empty, gives the shape
        Assert.Equal(6000 - 2 * Math.PI * 4 * 5, VolumeOf(results[graph.Nodes[3].Id]), 3); // the count's default
    }

    [Fact]
    public async Task The_first_node_of_a_group_or_a_list_refers_to_a_node_outside_directly()
    {
        var small = Box(10, 10, 10);
        var large = Box(20, 20, 20);
        var inGroup = Node("op.move", ("shape", Ref(large)), ("by", Vector(5, 0, 0))).Named("moved");
        var group = Node("value.group").WithBlocks(Block.Of("nodes", inGroup));
        var inList = Node("op.move", ("shape", Ref(group)), ("by", Vector(0, 5, 0)));
        var list = Node("value.list").WithBlocks(Block.Of("items", inList));
        var results = await Run(Graph.Of(small, large, group, list));
        Assert.Equal(8000, VolumeOf(results[inGroup.Id]), 6); // the large box, the node before the group
        Assert.Equal(8000, VolumeOf(results[inList.Id]), 6);  // the group before the list, as its shape
        Assert.Equal(5, Assert.IsType<PartValue>(results[inList.Id]).Part.Bounds().Value.Minimum.Y + 10, 6);
        Assert.Equal(5, Assert.IsType<PartValue>(results[inList.Id]).Part.Bounds().Value.Minimum.X + 10, 6); // moved by the group's node too
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_first_node_of_a_group_in_a_branch_works_on_what_the_if_was_given(bool inElse)
    {
        // A group has no From, so its node refers past it, to the if the group is in: what that works on.
        var box = Box(10, 10, 10);
        var test = Node("flow.if", ("condition", Bool(!inElse)), ("from", Ref(box)));
        var moved = Node("op.move", ("shape", Ref(test)), ("by", Vector(5, 0, 0))).Named("moved");
        var group = Node("value.group").WithBlocks(Block.Of("nodes", moved));
        test = test.WithBlocks(Block.Of("then", inElse ? [] : [group]), Block.Of("else", inElse ? [group] : []));
        var results = await Run(Graph.Of(box, test));
        Assert.Equal(1000, VolumeOf(results[moved.Id]), 6);
        Assert.Equal(0, Assert.IsType<PartValue>(results[moved.Id]).Part.Bounds().Value.Minimum.X, 6);
    }

    [Fact]
    public async Task A_switch_with_an_empty_default_gives_what_it_was_given()
    {
        var box = Box(30, 20, 10);
        var pick = Node("flow.switch", ("value", new Literal(new TextValue("square"))), ("from", Ref(box)));
        var round = Node("op.fillet", ("edges", TopOf("select.edges", Ref(pick))), ("radius", Mm(2)));
        pick = pick.WithBlocks(Block.Of(Operations.Flow.CasePrefix + "round", round), Block.Of(Operations.Flow.Default));
        var results = await Run(Graph.Of(box, pick));
        Assert.Equal(6000, VolumeOf(results[pick.Id]), 6);
        Assert.Equal("swarf.not-taken", Assert.IsType<ErrorValue>(results[round.Id]).Code);
    }

    [Fact]
    public async Task An_if_with_an_empty_branch_and_nothing_given_is_an_error()
    {
        var test = Node("flow.if", ("condition", Bool(true))).WithBlocks(Block.Of("then"), Block.Of("else"));
        Assert.Equal("swarf.empty-block", Assert.IsType<ErrorValue>((await Run(Graph.Of(test)))[test.Id]).Code);
    }

    // Two passes, each bevelling the top edges of the running result: by a selector written into the chamfer, or by
    // a selector node before it.
    private static Graph SelectorInALoop(bool asNode)
    {
        var box = Box(30, 20, 10);
        var loop = Node("flow.repeat", ("count", Plain(2)), ("from", Ref(box)));
        var edges = Node("select.edges", ("select", Select("select.edges", Ref(loop), ".GroupBy(Axis.Z).Last()")));
        Node[] body = asNode
            ? [edges, Node("op.chamfer", ("edges", Ref(edges)), ("length", Mm(1)))]
            : [Node("op.chamfer", ("edges", TopOf("select.edges", Ref(loop))), ("length", Mm(1)))];
        return Graph.Of(box, loop.WithBlocks(Block.Of("body", body)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_selector_in_a_loops_body_selects_from_the_running_result(bool asNode)
    {
        var graph = SelectorInALoop(asNode);
        var results = await Run(graph);
        Assert.Equal(TwiceBevelled, VolumeOf(results[graph.Nodes[^1].Id]), 6);
    }

    /// <summary>A 30 × 20 × 10 box with its top edges bevelled by 1 mm, and the new top's edges bevelled by 1 mm again.</summary>
    private const double TwiceBevelled = 5919.0825637736671;

    public static TheoryData<string> Exported => new()
    {
        "a loop in an if", "a loop in an if in a function", "a loop in an if in a function, from its input", "a selector in a loop", "a selector node in a loop",
    };

    [Theory]
    [MemberData(nameof(Exported))]
    public async Task The_exported_CSharp_gives_the_same_solid(string name)
    {
        var inFunction = name.StartsWith("a loop in an if in a function", StringComparison.Ordinal);
        var graph = name switch
        {
            "a loop in an if" => LoopInAnIf(true),
            "a loop in an if in a function" => LoopInAnIfInAFunction(),
            "a loop in an if in a function, from its input" => LoopInAnIfInAFunction(fromTheInput: true),
            "a selector in a loop" => SelectorInALoop(asNode: false),
            _ => SelectorInALoop(asNode: true),
        };
        // The function's graph ends in calls; the first has the holes.
        var last = inFunction ? graph.Nodes[1] : graph.Nodes[^1];
        graph = graph with { Nodes = graph.Nodes.Take(graph.IndexOf(last.Id) + 1).ToSchematiqList() };
        var expected = Assert.IsType<PartValue>((await Run(graph))[last.Id]);
        var code = CSharpExport.Export(graph);
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.True(Math.Abs(expected.Part.Volume - part.Volume) < 1e-6 * Math.Max(1, expected.Part.Volume), $"{name}: {expected.Part.Volume} vs {part.Volume}\n{code}");
    }
}
