using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>The graph as a program (C8): if/else and switch, loops on a running result, lists and objects, "is error",
/// functions, and C7's scope for nodes in blocks.</summary>
public sealed class ProgramTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Run(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    private static async Task<Value> Last(Graph graph) => (await Run(graph))[graph.Nodes[^1].Id];

    private static Literal Bool(bool b) => new(new BooleanValue(b));
    private static Literal Text(string t) => new(new TextValue(t));
    private static Node Number(double x) => Node("value.number", ("value", Plain(x)));
    private static Node Calc(Argument a, string op, Argument b) => Node("math.calculate", ("a", a), ("operator", Choice(op)), ("b", b));
    private static double NumberOf(Value v) => Assert.IsType<NumberValue>(v).Number;
    private static double VolumeOf(Value v) => Assert.IsType<PartValue>(v).Part.Volume;

    [Theory]
    [InlineData(true, 6000.0 - 0)]  // then: the box as it is
    [InlineData(false, 3000.0)]     // else: half of it cut away
    public async Task An_if_runs_one_branch_and_its_result_is_that_branchs_last_node(bool condition, double volume)
    {
        var box = Box(30, 20, 10);
        var half = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        var moved = Node("op.move", ("shape", Up), ("offset", Vector(0, 0, 5)));
        var cut = Node("op.cut", ("shape", Ref(box)), ("tool", Up));
        var test = Node("flow.if", ("condition", Bool(condition))).WithBlocks(Block.Of("then"), Block.Of("else", half, moved, cut));
        var results = await Run(Graph.Of(box, test));
        Assert.Equal(volume, VolumeOf(results[test.Id]), 6);
        if (condition)
        {
            Assert.Equal("swarf.not-taken", Assert.IsType<ErrorValue>(results[cut.Id]).Code); // the branch not taken says so
        }
    }

    [Fact]
    public async Task A_comparison_decides_an_if()
    {
        var width = Number(40).Named("width");
        var wide = Node("math.compare", ("a", Ref(width)), ("comparison", Choice(">")), ("b", Plain(30)));
        var box = Box(30, 20, 10);
        var fillet = Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
        var test = Node("flow.if", ("condition", Ref(wide))).WithBlocks(Block.Of("then", fillet), Block.Of("else"));
        var results = await Run(Graph.Of(width, wide, box, test));
        Assert.True(VolumeOf(results[test.Id]) < 6000);
    }

    [Fact]
    public async Task A_switch_runs_the_matching_case_or_default()
    {
        async Task<double> With(string choice)
        {
            var box = Box(30, 20, 10);
            var round = Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(2)));
            var bevel = Node("op.chamfer", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("length", Mm(2)));
            var pick = Node("flow.switch", ("value", Text(choice)))
                .WithBlocks(Block.Of(Flow.CasePrefix + "round", round), Block.Of(Flow.Default, bevel));
            return VolumeOf(await Last(Graph.Of(box, pick)));
        }

        var rounded = await With("round");
        var bevelled = await With("square");
        Assert.True(rounded < 6000 && bevelled < 6000);
        Assert.NotEqual(rounded, bevelled, 6);
    }

    [Fact]
    public async Task A_loop_works_on_the_running_result_placing_holes_by_its_variable()
    {
        // A plate with four holes along X, 15 mm apart: each pass cuts a hole from the last pass's result.
        var plate = Node("part.box", ("length", Mm(80)), ("width", Mm(20)), ("height", Mm(5)));
        var loop = Node("flow.for", ("count", Plain(4)));
        var x = Calc(new LoopVariable(loop.Id), "×", Mm(15));
        var minus = Calc(Up, "−", Mm(22.5));
        var offset = Node("value.vector", ("x", Up));
        var hole = Node("part.cylinder", ("radius", Mm(2)), ("height", Mm(20)));
        var placed = Node("op.move", ("shape", Up), ("offset", Ref(offset)));
        var cut = Node("op.cut", ("shape", Ref(loop)), ("tool", Up)); // the loop itself: its running result
        loop = loop.WithBlocks(Block.Of("body", x, minus, offset, hole, placed, cut));
        var results = await Run(Graph.Of(plate, loop));

        var expected = 80 * 20 * 5 - 4 * Math.PI * 4 * 5;
        Assert.Equal(expected, VolumeOf(results[loop.Id]), 3);
        Assert.Equal(22.5, NumberOf(results[minus.Id]), 9); // the last pass's: 3 × 15 − 22.5
    }

    [Fact]
    public async Task A_loop_builds_a_list_by_pushing_onto_its_running_list()
    {
        var empty = Node("value.list"); // a list node with no items: an empty list
        var loop = Node("flow.for", ("count", Plain(3)));
        var square = Calc(new LoopVariable(loop.Id), "×", new LoopVariable(loop.Id));
        var push = Node("list.push", ("list", Ref(loop)), ("item", Up));
        loop = loop.WithBlocks(Block.Of("body", square, push));
        var count = Node("list.count", ("list", Up));
        var results = await Run(Graph.Of(empty, loop, count));

        var list = Assert.IsType<ListValue>(results[loop.Id]);
        Assert.Equal([0.0, 1, 4], list.Items.Select(NumberOf));
        Assert.Equal(3, NumberOf(results[count.Id]));
    }

    [Fact]
    public async Task A_list_of_solids_can_be_cut_all_at_once()
    {
        var empty = Node("value.list"); // a list node with no items: an empty list
        var loop = Node("flow.for", ("count", Plain(3)));
        var x = Calc(new LoopVariable(loop.Id), "×", Mm(10));
        var offset = Node("value.vector", ("x", Up));
        var hole = Node("part.cylinder", ("radius", Mm(1)), ("height", Mm(20)));
        var placed = Node("op.move", ("shape", Up), ("offset", Ref(offset)));
        var push = Node("list.push", ("list", Ref(loop)), ("item", Up));
        loop = loop.WithBlocks(Block.Of("body", x, offset, hole, placed, push));
        var plate = Node("part.box", ("length", Mm(60)), ("width", Mm(20)), ("height", Mm(5)));
        var cut = Node("op.cut-all", ("shape", Up), ("tools", Ref(loop)));
        Assert.Equal(60 * 20 * 5 - 3 * Math.PI * 5, VolumeOf(await Last(Graph.Of(empty, loop, plate, cut))), 3);
    }

    private static PathReference Path(Argument root, params object[] steps) =>
        new(root, steps.Select(st => st is string name ? (PathStep)new PropertyStep(name) : new IndexStep((int)st)).ToSchematiqList());

    [Fact]
    public async Task An_objects_named_nodes_are_its_properties_reached_with_a_dot()
    {
        // bracket = { width: 30 mm, height: 10 mm, (an unnamed working node), area: width × height }
        var width = Node("value.number", ("value", Mm(30))).Named("width");
        var height = Node("value.number", ("value", Mm(10))).Named("height");
        var area = Calc(Ref(width), "×", Plain(10)).Named("scaled");
        var bracket = Node("value.object").Named("bracket").WithBlocks(Block.Of("properties", width, height, area));
        var useWidth = Calc(Path(Ref(bracket), "width"), "+", Mm(1));
        var missing = Calc(Path(Ref(bracket), "depth"), "+", Mm(1));
        var results = await Run(Graph.Of(bracket, useWidth, missing));

        Assert.Equal("a group: height, scaled, width", results[bracket.Id].Summary);
        Assert.Equal(new NumberValue(31, Dimension.Length), results[useWidth.Id]);
        Assert.Contains("no property \"depth\"; it has height, scaled, width", Assert.IsType<ErrorValue>(results[missing.Id]).Message);
    }

    [Fact]
    public async Task A_lists_nodes_are_its_items_reached_by_index()
    {
        var holes = Node("value.list").Named("holes").WithBlocks(Block.Of("items",
            Node("part.cylinder", ("radius", Mm(1)), ("height", Mm(10))),
            Node("part.cylinder", ("radius", Mm(2)), ("height", Mm(10))),
            Node("part.cylinder", ("radius", Mm(3)), ("height", Mm(10)))));
        var third = Node("op.move", ("shape", Path(Ref(holes), 2)), ("offset", Vector(0, 0, 0)));
        var past = Node("op.move", ("shape", Path(Ref(holes), 3)), ("offset", Vector(0, 0, 0)));
        var results = await Run(Graph.Of(holes, third, past));
        Assert.Equal(Math.PI * 9 * 10, VolumeOf(results[third.Id]), 6);
        Assert.Contains("no item 3: the list has 3", Assert.IsType<ErrorValue>(results[past.Id]).Message);
    }

    [Fact]
    public async Task Objects_and_lists_nest_as_deep_as_you_like()
    {
        // design = { plate: { size: 40 mm }, holes: [ { radius: 2 mm }, { radius: 3 mm } ] }
        var plate = Node("value.object").Named("plate").WithBlocks(Block.Of("properties", Node("value.number", ("value", Mm(40))).Named("size")));
        var first = Node("value.object").WithBlocks(Block.Of("properties", Node("value.number", ("value", Mm(2))).Named("radius")));
        var second = Node("value.object").WithBlocks(Block.Of("properties", Node("value.number", ("value", Mm(3))).Named("radius")));
        var holes = Node("value.list").Named("holes").WithBlocks(Block.Of("items", first, second));
        var design = Node("value.object").Named("design").WithBlocks(Block.Of("properties", plate, holes));
        var radius = Calc(Path(Ref(design), "holes", 1, "radius"), "×", Plain(2));
        var size = Calc(Path(Ref(design), "plate", "size"), "+", Mm(0));
        var wrong = Calc(Path(Ref(design), "plate", 0), "+", Mm(0));
        var results = await Run(Graph.Of(design, radius, size, wrong));
        Assert.Equal(new NumberValue(6, Dimension.Length), results[radius.Id]);
        Assert.Equal(new NumberValue(40, Dimension.Length), results[size.Id]);
        Assert.Equal("swarf.bad-path", Assert.IsType<ErrorValue>(results[wrong.Id]).Code);
    }

    [Fact]
    public async Task A_failed_property_fails_its_object_saying_which()
    {
        var bad = Calc(Mm(1), "+", Deg(1)).Named("mixed");
        var thing = Node("value.object").WithBlocks(Block.Of("properties", bad));
        Assert.Contains("The property \"mixed\" failed", Assert.IsType<ErrorValue>(await Last(Graph.Of(thing))).Message);
    }

    [Fact]
    public async Task Is_error_lets_an_if_try_something_else()
    {
        var box = Box(30, 20, 10).Named("block");
        var fillet = Node("op.fillet", ("shape", Up), ("edges", TopOf("select.edges", Up)), ("radius", Mm(50))); // too big: fails
        var failed = Node("value.is-error", ("value", Up));
        var smaller = Node("op.fillet", ("shape", Ref(box)), ("edges", TopOf("select.edges", Ref(box))), ("radius", Mm(2)));
        var keep = Node("op.move", ("shape", Ref(fillet)), ("offset", Vector(0, 0, 0)));
        var choose = Node("flow.if", ("condition", Up)).WithBlocks(Block.Of("then", smaller), Block.Of("else", keep));
        var results = await Run(Graph.Of(box, fillet, failed, choose));
        Assert.Equal(new BooleanValue(true), results[failed.Id]);
        Assert.True(VolumeOf(results[choose.Id]) < 6000);
    }

    [Fact]
    public async Task While_doubles_until_its_condition_fails_and_until_tests_after()
    {
        Node While(string op, string comparison, double limit = 1000)
        {
            var loop = Node(op, ("limit", Plain(limit)));
            var test = Node("math.compare", ("a", Up), ("comparison", Choice(comparison)), ("b", Plain(100)));
            var doubled = Calc(Up, "×", Plain(2));
            return loop.WithBlocks(Block.Of("condition", test), Block.Of("body", doubled));
        }

        Assert.Equal(128, NumberOf(await Last(Graph.Of(Number(1), While("flow.while", "<")))));
        Assert.Equal(128, NumberOf(await Last(Graph.Of(Number(1), While("flow.until", "≥")))));
        Assert.Equal(1, NumberOf(await Last(Graph.Of(Number(1), While("flow.while", ">"))))); // false at once: no passes

        var forever = await Last(Graph.Of(Number(1), While("flow.while", "≠", limit: 5)));
        Assert.Equal("swarf.loop-limit", Assert.IsType<ErrorValue>(forever).Code);
        Assert.Contains("limit of 5 passes", ((ErrorValue)forever).Message);
    }

    [Fact]
    public async Task A_failed_pass_stops_the_loop_saying_which()
    {
        var box = Box(30, 20, 10);
        var loop = Node("flow.for", ("count", Plain(5)));
        var r = Calc(new LoopVariable(loop.Id), "×", Mm(2));
        var fillet = Node("op.fillet", ("shape", Ref(loop)), ("edges", TopOf("select.edges", Ref(loop))), ("radius", Up));
        loop = loop.WithBlocks(Block.Of("body", r, fillet));
        var error = Assert.IsType<ErrorValue>(await Last(Graph.Of(box, loop)));
        Assert.StartsWith("Pass 1:", error.Message); // a radius of 0 on the first pass
    }

    [Fact]
    public async Task No_passes_pass_the_node_above_through()
    {
        var box = Box(30, 20, 10);
        var moved = Node("op.move", ("shape", Up), ("offset", Vector(1, 0, 0)));
        var loop = Node("flow.for", ("count", Plain(0))).WithBlocks(Block.Of("body", moved));
        var results = await Run(Graph.Of(box, loop));
        Assert.Equal(6000, VolumeOf(results[loop.Id]), 6);
        Assert.Equal("swarf.no-passes", Assert.IsType<ErrorValue>(results[moved.Id]).Code);
        Assert.Equal("swarf.bad-count", Assert.IsType<ErrorValue>(await Last(Graph.Of(box, Node("flow.for", ("count", Plain(1.5))).WithBlocks(Block.Of("body")))) ).Code);
    }

    [Fact]
    public async Task A_function_runs_its_body_with_its_inputs()
    {
        var hole = Node("part.cylinder", ("radius", new Input("radius")), ("height", Mm(30)));
        var cut = Node("op.cut", ("shape", new Input("shape")), ("tool", Up));
        var function = new Function("fn.hole", "Hole",
            SchematiqList.Create(new FunctionInput("shape", ValueKind.Part), new FunctionInput("radius", ValueKind.Number, Dimension.Length, new NumberValue(3, Dimension.Length))),
            SchematiqList.Create(hole, cut));
        var box = Box(30, 20, 10);
        var call = Graphs.Node.Create("fn.hole", 1, ("shape", Up), ("radius", Mm(2)));
        var standard = Graphs.Node.Create("fn.hole", 1, ("shape", Ref(box)));
        var graph = Graph.Of(box, call, standard) with { Functions = SchematiqList.Create(function) };
        var results = await Run(graph);
        Assert.Equal(6000 - Math.PI * 4 * 10, VolumeOf(results[call.Id]), 3);
        Assert.Equal(6000 - Math.PI * 9 * 10, VolumeOf(results[standard.Id]), 3); // the radius's default
    }

    [Fact]
    public async Task A_functions_body_sees_only_its_inputs()
    {
        var box = Box(30, 20, 10);
        var peek = Node("op.move", ("shape", Ref(box)), ("offset", Vector(0, 0, 0)));
        var function = new Function("fn.peek", "Peek", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(peek));
        var call = Graphs.Node.Create("fn.peek", 1);
        var error = Assert.IsType<ErrorValue>(await Last(Graph.Of(box, call) with { Functions = SchematiqList.Create(function) }));
        Assert.StartsWith("In Peek:", error.Message);
        Assert.Equal("swarf.not-visible", error.Code);
    }

    [Fact]
    public async Task Scope_follows_CSharp_nodes_in_a_block_see_out_but_not_in()
    {
        var box = Box(30, 20, 10).Named("block");
        var inner = Node("op.move", ("shape", Ref(box)), ("offset", Vector(1, 0, 0))).Named("inner");
        var test = Node("flow.if", ("condition", Bool(true))).WithBlocks(Block.Of("then", inner), Block.Of("else"));
        var after = Node("op.move", ("shape", Ref(inner)), ("offset", Vector(0, 0, 0)));
        var results = await Run(Graph.Of(box, test, after));
        Assert.IsType<PartValue>(results[inner.Id]); // inside sees the node above its block
        Assert.Equal("swarf.not-visible", Assert.IsType<ErrorValue>(results[after.Id]).Code); // outside can't see in
    }

    [Theory]
    [InlineData("+", 1, 1, "swarf.units")]
    [InlineData("×", 1, 0, null)]
    [InlineData("÷", 1, 1, null)]
    public async Task Calculating_keeps_units_and_refuses_ones_it_cant(string op, int aLength, int bLength, string? error)
    {
        Literal A(double x, int length) => length == 1 ? Mm(x) : Deg(x);
        var v = await Last(Graph.Of(Calc(A(10, aLength), op, op == "+" ? Deg(5) : bLength == 1 ? Mm(4) : Plain(4))));
        if (error is not null)
        {
            Assert.Equal(error, Assert.IsType<ErrorValue>(v).Code);
        }
        else
        {
            Assert.Equal(op == "×" ? new NumberValue(40, Dimension.Length) : new NumberValue(2.5, Dimension.None), v);
        }
    }
}
