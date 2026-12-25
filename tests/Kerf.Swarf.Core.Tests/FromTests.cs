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
    public async Task With_no_From_an_empty_branch_and_a_reference_to_the_if_are_errors_saying_so()
    {
        var plate = Box(30, 20, 10);
        var test = Node("flow.if", ("condition", Bool(true)));
        var inside = Node("op.move", ("shape", Ref(test)), ("by", Vector(5, 0, 0)));
        var empty = await Run(Graph.Of(plate, test.WithBlocks(Block.Of("then"), Block.Of("else"))));
        var error = Assert.IsType<ErrorValue>(empty[test.Id]);
        Assert.Equal("swarf.empty-block", error.Code); // the plate before it is not passed through: nothing is found by place
        Assert.Contains("From", error.Message, StringComparison.Ordinal);

        var used = await Run(Graph.Of(plate, test.WithBlocks(Block.Of("then", inside), Block.Of("else"))));
        var missing = Assert.IsType<ErrorValue>(used[inside.Id]);
        Assert.Equal("swarf.no-from", missing.Code);
        Assert.Contains("From", missing.Message, StringComparison.Ordinal);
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
        Assert.Equal(-15 + 3 * 5, part.Bounds().Value.Minimum.X, 6); // moved three times, each pass from the last

        var none = Node("flow.repeat", ("count", Plain(0)), ("from", Ref(plate))).WithBlocks(Block.Of("body"));
        Assert.Equal(6000, VolumeOf((await Run(Graph.Of(plate, other, none)))[none.Id]), 6); // no passes: what it started from
    }

    [Fact]
    public async Task A_loop_with_no_From_can_still_build_from_nothing_but_has_no_running_result_on_its_first_pass()
    {
        var plate = Box(30, 20, 10);
        var own = Node("flow.repeat", ("count", Plain(2)));
        var size = Calc(new LoopVariable(own.Id), "+", Plain(1));
        var cube = Node("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
        var results = await Run(Graph.Of(plate, own.WithBlocks(Block.Of("body", size, cube))));
        Assert.Equal(1000, VolumeOf(results[own.Id]), 6);

        var needing = Node("flow.repeat", ("count", Plain(2)));
        var moved = Node("op.move", ("shape", Ref(needing)), ("by", Vector(5, 0, 0)));
        var failed = Assert.IsType<ErrorValue>((await Run(Graph.Of(plate, needing.WithBlocks(Block.Of("body", moved)))))[needing.Id]);
        Assert.Equal("swarf.no-from", failed.Code);
        Assert.StartsWith("Pass 1:", failed.Message, StringComparison.Ordinal);

        var empty = Node("flow.repeat", ("count", Plain(0))).WithBlocks(Block.Of("body"));
        Assert.Equal("swarf.empty-block", Assert.IsType<ErrorValue>((await Run(Graph.Of(plate, empty)))[empty.Id]).Code);
    }

    [Theory]
    [InlineData("flow.while", "<")]
    [InlineData("flow.until", "≥")]
    public async Task While_and_until_test_and_work_on_the_running_result_from_From(string operation, string comparison)
    {
        var start = Node("value.number", ("kind", Choice("number")), ("value", Plain(1)));
        var between = Node("value.number", ("kind", Choice("number")), ("value", Plain(1000)));
        var loop = Node(operation, ("limit", Plain(50)), ("from", Ref(start)));
        var test = Compare(Ref(loop), comparison, Plain(100));
        var doubled = Calc(Ref(loop), "×", Plain(2), "number");
        var results = await Run(Graph.Of(start, between, loop.WithBlocks(Block.Of("condition", test), Block.Of("body", doubled))));
        Assert.Equal(128, Assert.IsType<NumberValue>(results[loop.Id]).Number);
    }

    [Fact]
    public async Task A_From_that_failed_stops_only_what_uses_it()
    {
        // As "is error" needs: the if is given the fillet that failed, and its branch, which doesn't use it, still runs.
        var box = Box(30, 20, 10);
        var fillet = Node("op.fillet", ("edges", TopOf("select.edges", Ref(box))), ("radius", Mm(50)));
        var test = Node("flow.if", ("condition", Bool(true)), ("from", Ref(fillet)));
        var smaller = Node("op.fillet", ("edges", TopOf("select.edges", Ref(box))), ("radius", Mm(2)));
        var results = await Run(Graph.Of(box, fillet, test.WithBlocks(Block.Of("then", smaller), Block.Of("else"))));
        Assert.IsType<ErrorValue>(results[fillet.Id]);
        Assert.True(VolumeOf(results[test.Id]) < 6000);

        var uses = Node("flow.if", ("condition", Bool(true)), ("from", Ref(fillet)));
        var moved = Node("op.move", ("shape", Ref(uses)), ("by", Vector(1, 0, 0)));
        var stopped = await Run(Graph.Of(box, fillet, uses.WithBlocks(Block.Of("then", moved), Block.Of("else"))));
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(stopped[moved.Id]).Code);
        Assert.Equal(fillet.Id, Assert.IsType<ErrorValue>(stopped[moved.Id]).Cause); // the From's failure, named (D17)
    }

    [Fact]
    public async Task What_waits_on_a_failed_From_names_its_cause_through_a_loops_running_result_and_a_function()
    {
        var box = Box(30, 20, 10);
        var fillet = Node("op.fillet", ("edges", TopOf("select.edges", Ref(box))), ("radius", Mm(50)));

        // A loop's first pass works on its From, which failed: the body's node, and what uses the loop, name the fillet.
        var loop = Node("flow.repeat", ("count", Plain(2)), ("from", Ref(fillet)));
        var moved = Node("op.move", ("shape", Ref(loop)), ("by", Vector(1, 0, 0)));
        var after = Node("op.move", ("shape", Ref(loop)), ("by", Vector(1, 0, 0)));
        var results = await Run(Graph.Of(box, fillet, loop.WithBlocks(Block.Of("body", moved)), after));
        Assert.Equal(fillet.Id, Assert.IsType<ErrorValue>(results[loop.Id]).Cause);
        Assert.Equal(fillet.Id, Assert.IsType<ErrorValue>(results[after.Id]).Cause);
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(results[after.Id]).Code);

        // In a function's body, an if whose From is the function's input: given the failed fillet, the call says not run,
        // naming it.
        var test = Node("flow.if", ("condition", Bool(true)), ("from", new Input("shape")));
        var inner = Node("op.move", ("shape", Ref(test)), ("by", Vector(1, 0, 0)));
        var function = new Function("fn.nudge", "Nudge", Schematiq.Collections.SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)),
                                    Schematiq.Collections.SchematiqList.Create(test.WithBlocks(Block.Of("then", inner), Block.Of("else"))));
        var call = Node("fn.nudge", ("shape", Ref(fillet)));
        var called = await Run(Graph.Of(box, fillet, call) with { Functions = Schematiq.Collections.SchematiqList.Create(function) });
        var error = Assert.IsType<ErrorValue>(called[call.Id]);
        Assert.Equal("swarf.not-run", error.Code);
        Assert.Equal(fillet.Id, error.Cause);
    }

    [Fact]
    public async Task A_reference_to_the_group_or_list_a_node_is_in_is_an_error_as_they_have_no_From()
    {
        var box = Box(30, 20, 10);
        var group = Node("value.group").Named("lid");
        var inside = Node("op.move", ("shape", Ref(group)), ("by", Vector(1, 0, 0)));
        var results = await Run(Graph.Of(box, group.WithBlocks(Block.Of("nodes", inside))));
        var error = Assert.IsType<ErrorValue>(results[inside.Id]);
        Assert.Equal("swarf.own-block", error.Code);
        Assert.Contains("\"lid\"", error.Message, StringComparison.Ordinal);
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
        var tool = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30)), ("align", Choice("centre")));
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
    public async Task The_exported_if_gives_its_From_for_an_empty_branch_and_refuses_one_without()
    {
        var plate = Box(30, 20, 10).Named("plate");
        var other = Box(1, 1, 1);
        var test = Node("flow.if", ("condition", Bool(false)), ("from", Ref(plate))).Named("kept");
        var inside = Node("op.move", ("shape", Ref(test)), ("by", Vector(1, 0, 0)));
        var graph = Graph.Of(plate, other, test.WithBlocks(Block.Of("then", inside), Block.Of("else")));
        var code = CSharpExport.Export(graph);
        Assert.Contains("kept = plate;", code, StringComparison.Ordinal);
        Assert.Equal(VolumeOf((await Run(graph))[test.Id]), Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 6);

        var without = Node("flow.if", ("condition", Bool(false))).WithBlocks(Block.Of("then", Box(1, 1, 1)), Block.Of("else"));
        var refused = Assert.Throws<ExportException>(() => CSharpExport.Export(Graph.Of(plate, without)));
        Assert.Contains("From", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_flow_node_takes_From_as_its_lead_and_no_other_node_does()
    {
        foreach (var operation in Registry.Default.All)
        {
            var from = operation.Parameter(Flow.From);
            // A Bridge runs from one curve to another: an ordinary input of that name, which stops an error as any does.
            if (operation.Id == "curve.bridge")
            {
                Assert.True(from is { AcceptsErrors: false, Kind: not ValueKind.Any }, operation.Id);
                continue;
            }

            Assert.Equal(Flow.TakesFrom(operation.Id), from is not null);
            if (from is not null)
            {
                Assert.True(from.Lead && from.Optional && from.AcceptsErrors, operation.Id);
            }
        }

        Assert.Equal(5, Registry.Default.All.Count(o => Flow.TakesFrom(o.Id)));
    }
}
