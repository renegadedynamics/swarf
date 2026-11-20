using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// From (D3 of docs/format-4.md): what an if, a switch and the loops work on, said by the node itself, not found by its
/// place. An empty branch gives it; a loop's first pass starts with it; inside the blocks, a reference to the node
/// means it, or in a loop the running result. Groups and lists have none.
/// </summary>
public sealed class FromTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    private static double VolumeOf(Value v) => Assert.IsType<PartValue>(v).Part.Volume;

    private static Literal Bool(bool b) => new(new BooleanValue(b));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_empty_branch_gives_From_whatever_is_before_the_if(bool condition)
    {
        var plate = Box(30, 20, 10);
        var other = Box(1, 1, 1);
        var moved = Node("op.move", ("shape", Ref(other)), ("by", Vector(5, 0, 0)));
        var test = Node("flow.if", ("condition", Bool(condition)), ("from", Ref(plate))).WithBlocks(Block.Of("then"), Block.Of("else", moved));
        var results = await Run(Graph.Of(plate, other, test));
        Assert.Equal(condition ? 6000 : 1, VolumeOf(results[test.Id]), 6); // the plate, though the small box is the node before
    }

    [Fact]
    public async Task In_a_branch_a_reference_to_the_if_means_its_From()
    {
        var plate = Box(30, 20, 10);
        var other = Box(1, 1, 1);
        var test = Node("flow.if", ("condition", Bool(true)), ("from", Ref(plate)));
        var first = Node("op.move", ("shape", Ref(test)), ("by", Vector(5, 0, 0)));
        var second = Node("op.cut", ("target", Ref(first)), ("tool", Ref(test))); // not only the first node: any node in the branch
        var results = await Run(Graph.Of(plate, other, test.WithBlocks(Block.Of("then", first, second), Block.Of("else"))));
        Assert.Equal(6000, VolumeOf(results[first.Id]), 6);
        Assert.Equal(6000 - 25 * 20 * 10, VolumeOf(results[second.Id]), 3);
    }

    [Fact]
    public async Task A_loop_starts_from_From_and_a_reference_to_it_is_the_running_result()
    {
        var plate = Box(30, 20, 10);
        var other = Box(1, 1, 1);
        var loop = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(plate)));
        var moved = Node("op.move", ("shape", Ref(loop)), ("by", Vector(5, 0, 0)));
        var results = await Run(Graph.Of(plate, other, loop.WithBlocks(Block.Of("body", moved))));
        var part = Assert.IsType<PartValue>(results[loop.Id]).Part;
        Assert.Equal(6000, part.Volume, 6);
        Assert.Equal(-15 + 3 * 5, part.Bounds().Min.X, 6); // moved three times, each pass from the last

        var none = Node("flow.repeat", ("count", Plain(0)), ("from", Ref(plate))).WithBlocks(Block.Of("body"));
        Assert.Equal(6000, VolumeOf((await Run(Graph.Of(plate, other, none)))[none.Id]), 6); // no passes: what it started from
    }

    [Theory]
    [InlineData("flow.while", "<")]
    [InlineData("flow.until", "≥")]
    public async Task While_and_until_test_and_work_on_the_running_result_from_From(string operation, string comparison)
    {
        var start = Node("value.number", ("value", Plain(1)));
        var between = Node("value.number", ("value", Plain(1000)));
        var loop = Node(operation, ("limit", Plain(50)), ("from", Ref(start)));
        var test = Compare(Ref(loop), comparison, Plain(100));
        var doubled = Calc(Ref(loop), "×", Plain(2));
        var results = await Run(Graph.Of(start, between, loop.WithBlocks(Block.Of("condition", test), Block.Of("body", doubled))));
        Assert.Equal(128, Assert.IsType<NumberValue>(results[loop.Id]).Number);
    }

    [Fact]
    public async Task A_From_that_failed_stops_only_what_uses_it()
    {
        // As "is error" needs: the if is given the fillet that failed, and its branch, which doesn't use it, still runs.
        var box = Box(30, 20, 10);
        var fillet = Node("op.fillet", ("shape", Ref(box)), ("edges", TopOf("select.edges", Ref(box))), ("radius", Mm(50)));
        var test = Node("flow.if", ("condition", Bool(true)), ("from", Ref(fillet)));
        var smaller = Node("op.fillet", ("shape", Ref(box)), ("edges", TopOf("select.edges", Ref(box))), ("radius", Mm(2)));
        var results = await Run(Graph.Of(box, fillet, test.WithBlocks(Block.Of("then", smaller), Block.Of("else"))));
        Assert.IsType<ErrorValue>(results[fillet.Id]);
        Assert.True(VolumeOf(results[test.Id]) < 6000);

        var uses = Node("flow.if", ("condition", Bool(true)), ("from", Ref(fillet)));
        var moved = Node("op.move", ("shape", Ref(uses)), ("by", Vector(1, 0, 0)));
        var stopped = await Run(Graph.Of(box, fillet, uses.WithBlocks(Block.Of("then", moved), Block.Of("else"))));
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(stopped[moved.Id]).Code);
    }

    [Theory]
    [InlineData("value.group", "nodes")]
    [InlineData("value.list", "items")]
    public void A_group_and_a_list_take_no_From(string operation, string block)
    {
        var box = Box(30, 20, 10);
        var structure = Node(operation, ("from", Ref(box))).WithBlocks(Block.Of(block));
        var refused = Assert.Throws<GraphFileException>(() => GraphFile.Write(Graph.Of(box, structure)));
        Assert.Contains("has no parameter \"from\"", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_exported_loop_starts_from_its_From_and_gives_the_graphs_solid()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var other = Box(1, 1, 1);
        var loop = Node("flow.repeat", ("count", Plain(2)), ("from", Ref(plate))).Named("stepped");
        var tool = Node("part.cylinder", ("radius", Mm(2)), ("height", Mm(30)));
        var x = Calc(new LoopVariable(loop.Id), "×", Mm(8));
        var vector = Node("value.vector", ("x", Ref(x)));
        var placed = Node("op.move", ("shape", Ref(tool)), ("by", Ref(vector)));
        var cut = Node("op.cut", ("target", Ref(loop)), ("tool", Ref(placed)));
        var graph = Graph.Of(plate, other, loop.WithBlocks(Block.Of("body", tool, x, vector, placed, cut)));
        var code = CSharpExport.Export(graph);
        Assert.Contains("Part stepped = plate;", code, StringComparison.Ordinal);
        var expected = VolumeOf((await Run(graph))[loop.Id]);
        Assert.Equal(6000 - 2 * Math.PI * 4 * 10, expected, 3);
        Assert.Equal(expected, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 6);
    }

    [Fact]
    public async Task The_exported_if_gives_its_From_for_an_empty_branch()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var other = Box(1, 1, 1);
        var test = Node("flow.if", ("condition", Bool(false)), ("from", Ref(plate))).Named("kept");
        var inside = Node("op.move", ("shape", Ref(test)), ("by", Vector(1, 0, 0)));
        var graph = Graph.Of(plate, other, test.WithBlocks(Block.Of("then", inside), Block.Of("else")));
        var code = CSharpExport.Export(graph);
        Assert.Contains("kept = plate;", code, StringComparison.Ordinal);
        Assert.Equal(VolumeOf((await Run(graph))[test.Id]), Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 6);
    }

    [Fact]
    public void Every_flow_node_takes_From_as_its_lead_and_no_other_node_does()
    {
        foreach (var operation in Registry.Default.All)
        {
            var from = operation.Parameter(Flow.From);
            Assert.Equal(Flow.TakesFrom(operation.Id), from is not null);
            if (from is not null)
            {
                Assert.True(from.Lead && from.Optional && from.AcceptsErrors, operation.Id);
            }
        }

        Assert.Equal(5, Registry.Default.All.Count(o => Flow.TakesFrom(o.Id)));
    }
}
