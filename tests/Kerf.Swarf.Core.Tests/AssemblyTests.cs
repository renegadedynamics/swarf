using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.Asm;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>An assembly and its parts (step 16 of docs/kerf-features.md): what they work out to, which is grounded, what they refuse,
/// what refuses them, and their files.</summary>
public sealed class AssemblyTests
{
    [Fact]
    public async Task Parts_are_shapes_in_their_places_turned_first_and_then_offset()
    {
        var pin = Pin().Named("pin");
        var box = Assembly("box", Part("still", Ref(pin)), Part("moved", Ref(pin), At(20, 0, 5)), Part("turned", Ref(pin), About("X"), Turn(90)),
                           Part("both", Ref(pin), At(1, 2, 3), About("X"), Turn(90)));
        var assembly = Assert.IsType<AssemblyValue>((await Run(pin, box))[box.Id]);

        Assert.Equal(["still", "moved", "turned", "both"], assembly.Parts.Select(p => p.Name));
        Assert.Equal([(0, 0, 5), (20, 0, 10), (0, -5, 0), (1, -3, 3)], assembly.Parts.Select(p => Middle(p.Placed.Shown)));
        Assert.All(assembly.Parts, p => Assert.Equal(("pin", pin.Id, 0), (p.ShapeName, p.ShapeNode, p.Kind))); // one shape, so one colour
        Assert.True(assembly.Parts[0].Placed.AsDrawn);
        Assert.Equal("assembly, 4 parts", assembly.Summary);
        Assert.Equal(box.Block("nodes")!.Nodes[0].Id, assembly.Grounded);
        Assert.All(assembly.Warnings, w => Assert.Equal(Clashes.Clash, w.Code)); // turned about the origin, they pass through each other
    }

    // Kerf's Located would put a moved shape back where it was drawn, and place it from there.
    [Fact]
    public async Task A_shapes_own_move_is_kept_in_placing()
    {
        var pin = Pin();
        var moved = Node("op.move", ("shape", Ref(pin)), ("by", Vector(100, 0, 0))).Named("moved");
        var box = Assembly("box", Part("a", Ref(moved), At(0, 5, 0)), Part("b", Ref(moved), Turn(90)));
        var assembly = Assert.IsType<AssemblyValue>((await Run(pin, moved, box))[box.Id]);
        Assert.Equal([(100, 5, 5), (0, 100, 5)], assembly.Parts.Select(p => Middle(p.Placed.Shown)));
    }

    [Fact]
    public async Task Moving_one_part_leaves_the_others_the_very_same_shapes()
    {
        var pin = Pin().Named("pin");
        var (a, b) = (Part("a", Ref(pin), At(5, 0, 0)), Part("b", Ref(pin), At(10, 0, 0)));
        var box = Assembly("box", a, b);
        var evaluator = new Evaluator();
        var graph = Linked(pin, box);
        var before = Assert.IsType<AssemblyValue>((await evaluator.Evaluate(graph, TestContext.Current.CancellationToken))[box.Id]);
        var after = Assert.IsType<AssemblyValue>((await evaluator.Evaluate(graph.Replace(b.WithArgument("offset", Vector(20, 0, 0))), TestContext.Current.CancellationToken))[box.Id]);
        Assert.Same(before.Parts[0].Placed.Shown, after.Parts[0].Placed.Shown);
        Assert.Equal(before.Parts[0], after.Parts[0]);
        Assert.NotEqual(before.Parts[1], after.Parts[1]);
        Assert.NotEqual(before, after);

        // And the same graph again is the same value, so nothing below it is worked out or drawn again.
        Assert.Equal(after, (await evaluator.Evaluate(graph.Replace(b.WithArgument("offset", Vector(20, 0, 0))), TestContext.Current.CancellationToken))[box.Id]);
    }

    [Fact]
    public async Task Alike_shapes_share_a_colour_and_a_part_may_have_its_own()
    {
        var (lid, pin) = (Box(20, 20, 2).Named("lid"), Pin().Named("pin"));
        var box = Assembly("box", Part("one", Ref(pin)), Part("top", Ref(lid)), Part("two", Ref(pin), At(5, 0, 0)), Part("three", Ref(pin), [At(9, 0, 0), .. Coloured(" #D94A4A ")]));
        var parts = Assert.IsType<AssemblyValue>((await Run(lid, pin, box))[box.Id]).Parts;
        Assert.Equal([0, 1, 0, 0], parts.Select(p => p.Kind));
        Assert.Equal([PartColours.Of(0), PartColours.Of(1), PartColours.Of(0), "#d94a4a"], parts.Select(p => p.Colour));
    }

    [Theory]
    [InlineData("")]
    [InlineData("red")]
    [InlineData("#fff")]
    [InlineData("#12345g")]
    [InlineData("#+12345")]
    [InlineData("#1234567")]
    public async Task What_isnt_a_colour_is_refused(string colour)
    {
        var pin = Pin();
        var part = Part("a", Ref(pin), Coloured(colour));
        var box = Assembly("box", part);
        var results = await Run(pin, box);
        Assert.Equal(BuiltIn.BadColour, Assert.IsType<ErrorValue>(results[part.Id]).Code);
        var failed = Assert.IsType<ErrorValue>(results[box.Id]);
        Assert.Contains("part \"a\" failed", failed.Message, StringComparison.Ordinal);
    }

    // Two copies placed once each stay one Kerf shape placed twice, with the threads where each stands.
    [Fact]
    public async Task A_mesh_and_a_group_and_a_functions_result_can_be_placed()
    {
        var inner = Box(4, 4, 4).Named("inner");
        var group = Node("value.group").Named("design").WithBlocks(Block.Of("nodes", inner, Box(6, 6, 6).Named("outer")));
        var function = new Function("fn.f", "F", SchematiqList.Empty<FunctionInput>(), SchematiqList.Create(Box(3, 3, 3)));
        var call = Node("fn.f").Named("made");
        var box = Assembly("box", Part("a", Ref(group)), Part("b", Path(group, "inner"), At(20, 0, 0)), Part("c", Ref(call), At(40, 0, 0)));
        var assembly = Assert.IsType<AssemblyValue>((await Run(Graph.Of(group, call, box) with { Functions = SchematiqList.Create(function) }))[box.Id]);
        Assert.Equal([216, 64, 27], assembly.Parts.Select(p => Math.Round(((PartValue)p.Placed.Placed).Part.Volume, 6)));
        Assert.Equal(["design", "design.inner", "made"], assembly.Parts.Select(p => p.ShapeName));
        Assert.Equal(inner.Id, assembly.Parts[1].ShapeNode);
    }

    // ----- Which is grounded

    [Fact]
    public async Task The_first_part_is_grounded_unless_another_says_so()
    {
        var pin = Pin();
        var (a, b, c) = (Part("a", Ref(pin)), Part("b", Ref(pin), At(5, 0, 0), Grounded()), Part("c", Ref(pin), At(9, 0, 0)));
        var box = Assembly("box", a, b, c);
        Assert.Equal(b.Id, Assert.IsType<AssemblyValue>((await Run(pin, box))[box.Id]).Grounded);

        // Suppressed, nothing takes its place, and why is said.
        var off = Assert.IsType<AssemblyValue>((await Run(pin, Assembly("box", a, b with { Suppressed = true }, c) is var x ? x with { Id = box.Id } : x))[box.Id]);
        Assert.Null(off.Grounded);
        Assert.Equal("b is suppressed", off.WhyNotGrounded);
        Assert.Equal(["b"], off.LeftOut);
        Assert.Equal(["a", "c"], off.Parts.Select(p => p.Name));

        // Deleted, the first left is grounded, as the rule says.
        var gone = Assembly("box", a, c);
        Assert.Equal(a.Id, Assert.IsType<AssemblyValue>((await Run(pin, gone))[gone.Id]).Grounded);

        // The first off, with none saying so.
        var first = Assembly("box", a with { Suppressed = true }, c);
        Assert.Equal((null, "a is suppressed"), Assert.IsType<AssemblyValue>((await Run(pin, first))[first.Id]) is var v ? (v.Grounded, v.WhyNotGrounded) : default);
    }

    [Fact]
    public async Task Two_grounded_parts_are_an_error_naming_both()
    {
        var pin = Pin();
        var box = Assembly("box", Part("a", Ref(pin), Grounded()), Part("b", Ref(pin), At(5, 0, 0)), Part("c", Ref(pin), At(9, 0, 0), Grounded()));
        var error = Assert.IsType<ErrorValue>((await Run(pin, box))[box.Id]);
        Assert.Equal(BuiltIn.TwoGrounded, error.Code);
        Assert.Contains("\"a\" and \"c\"", error.Message, StringComparison.Ordinal);
    }

    // ----- Suppressed, failed and empty

    [Fact]
    public async Task A_part_whose_shape_is_off_places_what_that_hands_on_or_is_left_out()
    {
        var pin = Pin().Named("pin");
        var longer = Node("op.move", ("shape", Ref(pin)), ("by", Vector(50, 0, 0))).Named("moved") with { Suppressed = true };
        var lone = Box(3, 3, 3).Named("lone") with { Suppressed = true };
        var box = Assembly("box", Part("a", Ref(longer)), Part("b", Ref(lone)));
        var assembly = Assert.IsType<AssemblyValue>((await Run(pin, longer, lone, box))[box.Id]);
        Assert.Equal((0, 0, 5), Middle(Assert.Single(assembly.Parts).Placed.Shown));
        Assert.Equal(["b"], assembly.LeftOut);
    }

    [Fact]
    public async Task An_empty_assembly_warns_and_is_never_the_models_end()
    {
        var pin = Pin();
        foreach (var box in new[] { Assembly("box"), Assembly("box", Part("a", Ref(pin)) with { Suppressed = true }), Assembly("box", Node("value.number").Named("gap")) })
        {
            var graph = Linked(pin, box);
            var results = await Run(graph);
            Assert.Equal(BuiltIn.EmptyAssembly, Assert.Single(Assert.IsType<AssemblyValue>(results[box.Id]).Warnings).Code);
            Assert.Equal(pin.Id, ModelEnd.Of(graph, Registry.Default, graph.Nodes, id => results[id])!.Id);
            Assert.Equal(pin.Id, ModelEnd.Of(graph, Registry.Default, graph.Nodes, _ => null)!.Id);
        }

        var full = Assembly("box", Part("a", Ref(pin)));
        var whole = Linked(pin, full);
        Assert.Equal(full.Id, ModelEnd.Of(whole, Registry.Default, whole.Nodes, _ => null)!.Id);
        var made = await Run(whole);
        Assert.Equal(full.Id, ModelEnd.Of(whole, Registry.Default, whole.Nodes, id => made[id])!.Id);
    }

    [Fact]
    public async Task A_part_that_failed_fails_the_assembly_naming_it()
    {
        var bad = Box(-1, 2, 3).Named("bad");
        var good = Box(1, 2, 3).Named("good");
        var box = Assembly("box", Part("a", Ref(good)), Part("lid", Ref(bad)));
        var results = await Run(good, bad, box);
        var error = Assert.IsType<ErrorValue>(results[box.Id]);
        Assert.Contains("Its part \"lid\" failed", error.Message, StringComparison.Ordinal);
        Assert.Equal(bad.Id, error.Cause);

        var none = Assembly("box", Node("asm.part"));
        var missing = Assert.IsType<ErrorValue>((await Run(none))[none.Id]);
        Assert.Contains("\"part 1\"", missing.Message, StringComparison.Ordinal);
        Assert.Contains("Shape", missing.Message, StringComparison.Ordinal);
    }

    // ----- What a part refuses

    [Fact]
    public async Task What_isnt_one_solid_is_refused_saying_what_to_do()
    {
        var solid = Box(2, 2, 2).Named("solid");
        var list = Node("value.list").Named("bolts").WithBlocks(Block.Of("items", Box(1, 1, 1), Box(2, 1, 1)));
        var inputs = Node("value.group").Named("inputs").WithBlocks(Block.Of("nodes", Node("value.number").Named("width")));
        var sketch = Rect(5, 5).Named("outline");
        var helix = Node("curve.helix").Named("coil");
        var other = Assembly("other", Part("inner", Ref(solid)));
        foreach (var (given, code, says) in new (Argument, string, string)[]
        {
            (Ref(list), "swarf.wrong-argument", "each item"), (Ref(inputs), "swarf.wrong-argument", ""), (Ref(sketch), "swarf.wrong-argument", "Extrude"),
            (Ref(helix), "swarf.wrong-argument", "Sweep"), (Ref(other), Parameter.AssemblyNotTaken, "each of its shapes"), (Path(other, "inner"), Parameter.PlacedNotTaken, "solid"),
        })
        {
            var part = Part("a", given);
            var error = Assert.IsType<ErrorValue>((await Run(Graph.Of(solid, list, inputs, sketch, helix, other, Assembly("box", part))))[part.Id]);
            Assert.Equal(code, error.Code);
            Assert.Contains(says, error.Try ?? "", StringComparison.Ordinal);
            Assert.DoesNotContain("Placed", error.Message, StringComparison.Ordinal);
        }
    }

    // A part asked for as another part's shape would wait on itself if parts waited on their assembly.
    [Fact]
    public async Task A_part_of_the_part_beside_it_is_refused_and_never_waits()
    {
        var solid = Box(2, 2, 2).Named("solid");
        var a = Part("a", Ref(solid));
        var b = Part("b", Ref(a));
        var error = Assert.IsType<ErrorValue>((await Run(Graph.Of(solid, Assembly("box", a, b))).WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken))[b.Id]);
        Assert.Equal(Parameter.PlacedNotTaken, error.Code);
        Assert.Contains("solid", error.Try!, StringComparison.Ordinal);
    }

    // ----- What would be quietly wrong

    [Theory]
    [InlineData(0, "Z", 0, "Z", true)]
    [InlineData(0, "Z", 360, "X", true)] // a full turn is no turn
    [InlineData(90, "Z", -270, "Z", true)]
    [InlineData(0, "Z", 90, "Z", false)]
    public async Task One_shape_twice_in_one_place_is_warned_of_by_both_names(double first, string about, double second, string then, bool same)
    {
        var pin = Pin().Named("pin");
        var results = await Run(pin, Assembly("box", Part("a", Ref(pin), At(1, 2, 3), Turn(first), About(about)), Part("b", Ref(pin), At(1, 2, 3), Turn(second), About(then)),
                                              Part("c", Ref(pin), At(1, 2, 3.001))));
        var warnings = results.Values.OfType<AssemblyValue>().Single().Warnings.Where(w => w.Code == BuiltIn.SamePlace).ToList();
        if (!same)
        {
            Assert.Empty(warnings);
            return;
        }

        var said = Assert.Single(warnings);
        Assert.Equal((BuiltIn.SamePlace, "a and b are both pin in the same place, so they look like one part."), (said.Code, said.Message));
    }

    /// <summary>A part of a shape that a later step changed shows it as it was: said on the part, offering the step; never where the later one is
    /// placed too, nor for what uses the shape and doesn't change it.</summary>
    [Fact]
    public async Task A_part_of_a_shape_a_later_step_changed_is_warned_of()
    {
        var (lid, pin) = (Node("part.box").Named("lid"), Pin().Named("pin"));
        var drilled = Node("op.cut", ("target", Ref(lid)), ("tool", Ref(pin))).Named("drilled lid");
        var rounded = Node("op.fillet", ("edges", new Selector(Selects.Edges, Ref(drilled), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null)), ("radius", Mm(1))).Named("rounded lid");
        var moved = Node("op.move", ("shape", Ref(lid)), ("by", Vector(50, 0, 0))).Named("moved lid");

        async Task<string?> Said(Node[] nodes, NodeId part)
        {
            var results = await Run(Linked(nodes));
            var warnings = Assert.IsType<PlacedValue>(results[part]).Warnings.Where(w => w.Code == BuiltIn.LaterShape).ToList();
            return warnings.Count == 0 ? null : Assert.Single(warnings).Message;
        }

        var (a, b) = (Part("a", Ref(lid)), Part("b", Ref(pin)));
        // The last of the run, and the pin, which is the cut's tool, says nothing.
        Assert.Equal("It places lid as it was before a later step, rounded lid, changed it.", await Said([lid, pin, drilled, rounded, Assembly("box", a, b)], a.Id));
        Assert.Null(await Said([lid, pin, drilled, rounded, Assembly("box", a, b)], b.Id));
        // The later one a part too, alone or by a group it is the shape of: a choice.
        Assert.Null(await Said([lid, pin, drilled, rounded, Assembly("box", a, Part("c", Ref(rounded), At(0, 0, 50)))], a.Id));
        Assert.Null(await Said([lid, pin, drilled, rounded, Assembly("box", a, Part("c", Ref(drilled), At(0, 0, 50)))], a.Id));
        var group = Node(Flow.Group).Named("made").WithBlocks(Block.Of("nodes", drilled));
        Assert.Null(await Said([lid, pin, group, Assembly("box", a, Part("c", Ref(group), At(0, 0, 50)))], a.Id));
        Assert.Contains("drilled lid", await Said([lid, pin, group, Assembly("box", a, b)], a.Id));
        // Off, it changes nothing.
        Assert.Null(await Said([lid, pin, drilled with { Suppressed = true }, Assembly("box", a, b)], a.Id));
        // A Move above may have been meant to place it; one below, or a copy, is another use of it. A change below is said.
        Assert.Contains("moved lid", await Said([lid, pin, moved, Assembly("box", a, b)], a.Id));
        Assert.Null(await Said([lid, pin, Assembly("box", a, b), moved], a.Id));
        Assert.Contains("drilled lid", await Said([lid, pin, Assembly("box", a, b), drilled], a.Id));
        Assert.Null(await Said([lid, pin, Node("op.mirror", ("shape", Ref(lid)), ("plane", PlaneOf("YZ", 40))).Named("mirrored"), Assembly("box", a, b)], a.Id));
    }

    /// <summary>An If, a Switch or a loop that works on the shape gives it as its blocks changed it, so it is a later step too; what is in the
    /// block works on what the block does, and never warns of the block it is in.</summary>
    [Theory]
    [InlineData(Flow.If)]
    [InlineData(Flow.Switch)]
    [InlineData(Flow.Repeat)]
    [InlineData(Flow.While)]
    [InlineData(Flow.Until)]
    public async Task A_part_of_a_shape_an_if_or_a_loop_works_on_after_it_is_warned_of(string flow)
    {
        var lid = Node("part.box").Named("lid");
        Node Working(params Node[] inside)
        {
            var node = Node(flow, flow switch
            {
                Flow.Repeat => [("from", Ref(lid)), ("count", Plain(1))],
                Flow.Switch => [("from", Ref(lid)), ("value", Plain(1))],
                Flow.If => [("from", Ref(lid)), ("condition", new Literal(new BooleanValue(true)))],
                _ => [("from", Ref(lid)), ("limit", Plain(5))],
            }).Named("worked");
            // A While none of whose passes run, and an Until that ends after one.
            return node.WithBlocks([.. Flow.BlocksOf(flow).Select(b => b == "condition" ? Block.Of(b, Node("value.boolean", ("value", new Literal(new BooleanValue(flow == Flow.Until)))))
                : b == "else" ? Block.Of(b) : Block.Of(b, [.. inside.Select(n => n.Operation == "op.move" ? n.WithArgument("shape", Ref(node)) : n)]))]);
        }

        var worked = Working(Node("op.move", ("shape", Ref(lid)), ("by", Vector(0, 0, 1))).Named("raised"));
        var (a, again) = (Part("a", Ref(lid)), Part("b", Ref(worked)));
        var results = await Run(Graph.Of(lid, worked, Assembly("box", a)));
        var said = Assert.Single(Assert.IsType<PlacedValue>(results[a.Id]).Warnings, w => w.Code == BuiltIn.LaterShape);
        Assert.Equal("It places lid as it was before a later step, worked, which may change it.", said.Message);

        // What it gives, placed: the step in its block is how it is made, not a later one.
        results = await Run(Graph.Of(lid, worked, Assembly("box", again)));
        Assert.DoesNotContain(Assert.IsType<PlacedValue>(results[again.Id]).Warnings, w => w.Code == BuiltIn.LaterShape);

        // In a function's body, as in the graph.
        var function = new Function("fn.whole", "Whole", [], [lid, worked, Assembly("box", a)]);
        var graph = Graph.Of(Node("fn.whole")) with { Functions = [function] };
        var shown = await new Evaluation.Evaluator().Preview(graph, function, TestContext.Current.CancellationToken);
        Assert.Contains(Assert.IsType<PlacedValue>(shown[a.Id]).Warnings, w => w.Code == BuiltIn.LaterShape);

        // The assembly made in the block, of the shape the block works on.
        var inside = Part("c", Ref(lid));
        Assert.Null(AssemblyShapes.Later(Graph.Of(lid, Working(Assembly("box", inside))), Kerf.Swarf.Core.Operations.Registry.Default, inside.Id));
    }

    // ----- Its numbers

    [Fact]
    public async Task Its_numbers_place_its_parts_and_are_reached_from_outside()
    {
        var pin = Pin().Named("pin");
        var gap = Node("value.number", ("value", Mm(7))).Named("gap");
        var box = Assembly("box", gap, Part("a", Ref(pin), ("offset", Operations.Literals.Vector(Ref(gap), Mm(0), Mm(0)))));
        var outside = Node("value.number", ("value", Path(box, "gap")));
        var results = await Run(Graph.Of(pin, box, outside));
        Assert.Equal((7, 0, 5), Middle(Assert.IsType<AssemblyValue>(results[box.Id]).Parts[0].Placed.Shown));
        Assert.Equal(new NumberValue(7, Dimension.Length), results[outside.Id]);
    }

    // ----- What travels

    [Fact]
    public async Task A_loop_a_list_and_an_if_hold_one()
    {
        var pin = Pin().Named("pin");
        var again = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(pin))) is var loop
            ? loop.WithBlocks(Block.Of("body", Assembly("box", Part("a", Ref(pin), ("offset", Operations.Literals.Vector(Mm(0), Mm(0), new Call("math.multiply", 1, Graphs.Node.Args(("a", new LoopVariable(loop.Id)), ("b", Mm(5)))))))))) : loop;
        var results = await Run(Graph.Of(pin, again));
        Assert.Equal((0, 0, 15), Middle(Assert.IsType<AssemblyValue>(results[again.Id]).Parts[0].Placed.Shown));

        var list = Node("value.list").WithBlocks(Block.Of("items", Assembly("one", Part("a", Ref(pin))), Assembly("two", Part("a", Ref(pin)))));
        var count = Node("list.count", ("list", Ref(list)));
        var held = await Run(Graph.Of(pin, list, count));
        Assert.Equal(2, Assert.IsType<NumberValue>(held[count.Id]).Number);
        Assert.True(AssemblyValue.Holds(held[list.Id]));
    }

    // ----- Files

    [Fact]
    public async Task It_is_saved_and_opened_the_same()
    {
        var pin = Pin().Named("pin");
        var graph = Graph.Of(pin, Assembly("box", Part("a", Ref(pin)), Part("b", Ref(pin), [At(1, 2, 3), Turn(30), About("X"), Grounded(), .. Coloured("#102030")]) with { Suppressed = false },
                                              Part("c", Ref(pin)) with { Suppressed = true }));
        var text = GraphFile.Write(graph);
        var read = GraphFile.Read(text);
        Assert.Equal(text, GraphFile.Write(read));
        var (one, two) = ((AssemblyValue)(await Run(graph))[graph.Nodes[1].Id], (AssemblyValue)(await Run(read))[graph.Nodes[1].Id]);
        Assert.Equal(one.Parts.Select(p => (p.Node, p.Name, p.Colour, Middle(p.Placed.Shown))), two.Parts.Select(p => (p.Node, p.Name, p.Colour, Middle(p.Placed.Shown))));
        Assert.Equal(one.Grounded, two.Grounded);
        Assert.Equal(one.LeftOut, two.LeftOut);
    }

    [Fact]
    public void A_file_with_a_part_outside_an_assembly_or_anything_else_in_one_is_refused()
    {
        var pin = Pin().Named("pin");
        void Refused(string says, params Node[] nodes) =>
            Assert.Contains(says, Assert.Throws<GraphFileException>(() => GraphFile.Read(GraphFile.Write(Graph.Of(nodes)))).Message, StringComparison.Ordinal);
        Refused("goes only in an assembly", pin, Part("a", Ref(pin)));
        Refused("goes only in an assembly", pin, Node("value.group").WithBlocks(Block.Of("nodes", Part("a", Ref(pin)))));
        Refused("holds only parts and numbers", Assembly("box", Box(1, 1, 1)));
        Refused("holds only parts and numbers", pin, Assembly("box", Node("value.group").WithBlocks(Block.Of("nodes"))));
        Refused("can't go in another yet", pin, Assembly("box", Assembly("inner", Part("a", Ref(pin)))));
    }
}
