using Kerf.Measurement;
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
/// One operation per idea (D12 of docs/format-4.md): Move and Rotate of a solid or a sketch; Join, Cut and Intersect of
/// two solids or two sketches, the tool one shape or a list; Extrude of a sketch or of faces, one way or symmetric;
/// Offset of a sketch. The result's kind follows the input the operation names (<see cref="Operation.OutputFollows"/>),
/// stated once and read by the evaluator, the group's shape and the export alike; the ids that went are refused by the
/// file reader, naming the one that stayed.
/// </summary>
public sealed class MergedOperationTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var graph = await Filled(Linked(nodes));
        return (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static Sketch SketchOf(Value v) => v is SketchValue s ? s.Sketch : throw new Xunit.Sdk.XunitException($"Not a sketch: {v}");

    // Gives the graph's last node's result through the export, to compare with the graph's own.
    private static async Task<(object Exported, Value Graph)> Both(params Node[] nodes)
    {
        var graph = await Filled(Linked(nodes));
        var value = (await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[nodes[^1].Id];
        return (ExportTests.Run(CSharpExport.Export(graph)), value);
    }

    [Fact]
    public async Task Move_and_Rotate_give_a_sketch_for_a_sketch_and_a_solid_for_a_solid()
    {
        var moved = SketchOf(await Last(Rect(20, 10), Node("op.move", ("shape", Up), ("by", Vector(30, 0, 0)))));
        Assert.Equal(200, moved.Area, 6);
        Assert.Equal(20, moved.Bounds().Value.Minimum.X, 6);

        var turned = SketchOf(await Last(Rect(20, 10), Node("op.rotate", ("shape", Up), ("axis", AxisOf("Z")), ("angle", Deg(90)))));
        Assert.Equal(10, turned.Bounds().Value.Maximum.X - turned.Bounds().Value.Minimum.X, 6);

        Assert.Equal(6000, PartOf(await Last(Box(30, 20, 10), Node("op.move", ("shape", Up), ("by", Vector(5, 0, 0))))).Volume, 6);
    }

    [Fact]
    public async Task Join_Cut_and_Intersect_take_two_sketches()
    {
        var a = Rect(20, 10);
        var b = Disc(5);
        var moved = Node("op.move", ("shape", Ref(b)), ("by", Vector(10, 0, 0)));
        Assert.Equal(200 + Math.PI * 25 / 2, SketchOf(await Last(a, b, moved, Node("op.join", ("target", Ref(a)), ("tool", Ref(moved))))).Area, 6);
        Assert.Equal(200 - Math.PI * 25 / 2, SketchOf(await Last(a, b, moved, Node("op.cut", ("target", Ref(a)), ("tool", Ref(moved))))).Area, 6);
        Assert.Equal(Math.PI * 25 / 2, SketchOf(await Last(a, b, moved, Node("op.intersect", ("target", Ref(a)), ("tool", Ref(moved))))).Area, 6);
    }

    [Fact]
    public async Task The_tool_may_be_a_list_of_shapes_of_the_targets_kind()
    {
        // Two pins, cut from a plate one at a time: what Cut all did.
        var plate = Box(40, 20, 10);
        var first = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30)), ("align", Choice("centre")));
        var list = Node("value.list").WithBlocks(Block.Of("items", Node("op.move", ("shape", Ref(first)), ("by", Vector(-10, 0, 0))),
            Node("op.move", ("shape", Ref(first)), ("by", Vector(10, 0, 0)))));
        var cut = PartOf(await Last(plate, first, list, Node("op.cut", ("target", Ref(plate)), ("tool", Ref(list)))));
        Assert.Equal(8000 - 2 * Math.PI * 4 * 10, cut.Volume, 6);

        var joined = PartOf(await Last(plate, first, list, Node("op.join", ("target", Ref(plate)), ("tool", Ref(list)))));
        Assert.Equal(8000 + 2 * Math.PI * 4 * 20, joined.Volume, 6);
    }

    [Theory]
    // An intersection with nothing has nothing to keep: the error of an empty intersection (swarf.intersect-nothing is
    // the warning of one that changes nothing, since the soak's review of the family, 21 November 2026).
    [InlineData("op.intersect", "swarf.empty-intersection", true)]
    [InlineData("op.join", "swarf.join-nothing", false)]
    [InlineData("op.cut", "swarf.cut-nothing", false)]
    public async Task An_empty_list_as_the_tool_is_said(string operation, string code, bool error)
    {
        // An empty list is usually a loop that ran no passes, or a list that made nothing (F10's review): the target
        // passed through without a word looked like a result. Intersected with nothing, it is an error.
        var plate = Box(40, 20, 10);
        var none = Node("value.list").WithBlocks(Block.Of("items"));
        var value = await Last(plate, none, Node(operation, ("target", Ref(plate)), ("tool", Ref(none))));
        if (error)
        {
            Assert.Equal(code, Assert.IsType<ErrorValue>(value).Code);
            return;
        }

        Assert.Equal(8000, PartOf(value).Volume, 6);
        var warning = Assert.Single(value.Warnings);
        Assert.Equal(code, warning.Code);
        Assert.StartsWith("The tool is an empty list", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_cut_that_took_nothing_says_it_doesnt_touch_only_where_the_two_are_clear_of_each_other()
    {
        // A level hole whose side runs through a cone's point: Kerf takes nothing away and says nothing (Kerf #233), with
        // the bar along X and its seam level beside its axis. Once Kerf mends that, this needs another cut Kerf misses.
        var cone = Node("part.cone", ("diameter", Mm(20)), ("tip", Mm(0)), ("height", Mm(20)));
        var bar = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20)), ("align", Choice("centre")));
        var turned = Node("op.rotate", ("shape", Ref(bar)), ("axis", AxisOf("Z")), ("angle", Deg(90)));
        var level = Node("op.rotate", ("shape", Ref(turned)), ("axis", AxisOf("Y")), ("angle", Deg(90)));
        Node At(double z) => Node("op.move", ("shape", Ref(level)), ("by", Vector(0, 0, z)));
        var (missed, clear) = (At(18), At(100));
        async Task<Notice> Said(Node tool) => Assert.Single((await Last(cone, bar, turned, level, tool, Node("op.cut", ("target", Ref(cone)), ("tool", Ref(tool))))).Warnings);

        var unseen = await Said(missed);
        Assert.Equal((BuiltIn.CutNothing, "Nothing was cut: Kerf found nothing of the target inside the tool."), (unseen.Code, unseen.Message));
        Assert.Contains("Kerf has missed the cut", unseen.Try, StringComparison.Ordinal);
        Assert.Equal("The tool doesn't touch the target: nothing was cut.", (await Said(clear)).Message);
    }

    [Fact]
    public async Task An_item_of_a_list_that_misses_is_named()
    {
        // Three pins: the first and the last through the plate, the middle one far off. Before, "cut nothing" was said
        // only if every one missed.
        var plate = Box(40, 20, 10);
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30)), ("align", Choice("centre")));
        Node At(double x) => Node("op.move", ("shape", Ref(pin)), ("by", Vector(x, 0, 0)));
        var pins = Node("value.list").WithBlocks(Block.Of("items", At(-10), At(100), At(10)));

        var cut = await Last(plate, pin, pins, Node("op.cut", ("target", Ref(plate)), ("tool", Ref(pins))));
        Assert.Equal(8000 - 2 * Math.PI * 4 * 10, PartOf(cut).Volume, 6);
        var missed = Assert.Single(cut.Warnings);
        Assert.Equal(("swarf.cut-missed", "Item 1 of the tool (numbered from 0) cut nothing: it doesn't touch what is left of the target."), (missed.Code, missed.Message));

        var joined = await Last(plate, pin, pins, Node("op.join", ("target", Ref(plate)), ("tool", Ref(pins))));
        var apart = Assert.Single(joined.Warnings);
        Assert.Equal(("swarf.join-apart", "Item 1 of the tool (numbered from 0) doesn't touch the target: the result is 2 separate solids."), (apart.Code, apart.Message));

        var common = Assert.IsType<ErrorValue>(await Last(plate, pin, pins, Node("op.intersect", ("target", Ref(plate)), ("tool", Ref(pins)))));
        Assert.Equal(BuiltIn.EmptyIntersection, common.Code);
        Assert.Equal("Item 1 of the tool (numbered from 0) doesn't overlap the target, so intersecting them leaves nothing.", common.Message);

        // Of sketches too: the circle far off cut nothing from the outline.
        var outline = Rect(40, 20);
        var hole = Disc(2);
        Node Over(double x) => Node("op.move", ("shape", Ref(hole)), ("by", Vector(x, 0, 0)));
        var holes = Node("value.list").WithBlocks(Block.Of("items", Over(-10), Over(100)));
        var cutOut = await Last(outline, hole, holes, Node("op.cut", ("target", Ref(outline)), ("tool", Ref(holes))));
        Assert.Equal("Item 1 of the tool (numbered from 0) cut nothing: it doesn't touch what is left of the target.", Assert.Single(cutOut.Warnings).Message);
    }

    [Fact]
    public async Task A_join_that_adds_nothing_and_an_intersection_that_changes_nothing_are_said()
    {
        // The soak's collar: a 16 mm ring joined round a 10 mm post adds to it; with the post's diameter doubled, the
        // collar lies wholly inside it, and the join added nothing, said nowhere.
        Node Post(double diameter) => Node("part.cylinder", ("diameter", Mm(diameter)), ("height", Mm(20)));
        var collar = Node("part.cylinder", ("diameter", Mm(16)), ("height", Mm(2)));
        var raised = Node("op.move", ("shape", Up), ("by", Vector(0, 0, 9)));
        var thin = Post(10);
        Assert.Empty((await Last(thin, collar, raised, Node("op.join", ("target", Ref(thin)), ("tool", Ref(raised))))).Warnings);
        var thick = Post(20);
        var joined = await Last(thick, collar, raised, Node("op.join", ("target", Ref(thick)), ("tool", Ref(raised))));
        Assert.Equal(Math.PI * 100 * 20, PartOf(joined).Volume, 6);
        var nothing = Assert.Single(joined.Warnings);
        Assert.Equal(BuiltIn.JoinNothing, nothing.Code);
        Assert.Equal("The tool lies wholly inside the target: joining it adds nothing.", nothing.Message);
        Assert.Equal("Is the tool the right node, in the right place?", nothing.Try);

        // Intersected the other way round, the post holds the whole collar: nothing changes.
        var common = await Last(thick, collar, raised, Node("op.intersect", ("target", Ref(raised)), ("tool", Ref(thick))));
        Assert.Equal((BuiltIn.IntersectNothing, "The tool holds the whole target: intersecting them keeps all of the target, so nothing changes."),
            (Assert.Single(common.Warnings).Code, Assert.Single(common.Warnings).Message));

        // A feature's own join: an Extrude joined to the post, going down into it, adds nothing either.
        var placed = Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(thick))));
        var down = await Last(thick, Disc(3), placed, Node("op.extrude", ("profile", Up), ("distance", Mm(-5)), ("result", Choice("join")), ("target", Ref(thick))));
        Assert.Equal("The extrusion lies wholly inside the target: joining it adds nothing.", Assert.Single(down.Warnings).Message);

        // An item of a list, by the same code.
        var list = Node("value.list").WithBlocks(Block.Of("items", Node("op.move", ("shape", Ref(collar)), ("by", Vector(0, 0, 25))),
            Node("op.move", ("shape", Ref(collar)), ("by", Vector(0, 0, 9)))));
        var listed = await Last(thick, collar, list, Node("op.join", ("target", Ref(thick)), ("tool", Ref(list))));
        Assert.Contains(listed.Warnings, w => w.Code == BuiltIn.JoinNothing &&
                                              w.Message == "Item 1 of the tool (numbered from 0) adds nothing: it lies wholly inside the target and what is joined to it before it.");

        // Of sketches, by area.
        var big = Disc(10);
        var small = Disc(3);
        Assert.Equal(BuiltIn.JoinNothing, Assert.Single((await Last(big, small, Node("op.join", ("target", Ref(big)), ("tool", Ref(small))))).Warnings).Code);
        Assert.Equal(BuiltIn.IntersectNothing, Assert.Single((await Last(big, small, Node("op.intersect", ("target", Ref(small)), ("tool", Ref(big))))).Warnings).Code);
    }

    [Fact]
    public async Task A_tool_of_the_other_kind_is_an_error_that_says_which()
    {
        var box = Box(30, 20, 10);
        var disc = Disc(5);
        var error = Assert.IsType<ErrorValue>(await Last(box, disc, Node("op.cut", ("target", Ref(box)), ("tool", Ref(disc)))));
        Assert.Equal("swarf.wrong-argument", error.Code);
        Assert.StartsWith("Cut takes two solids or two sketches: the target is a solid, and the tool is a sketch", error.Message);
    }

    [Fact]
    public async Task An_intersection_of_sketches_that_dont_overlap_is_an_error()
    {
        var a = Rect(20, 10);
        var far = Node("op.move", ("shape", Ref(a)), ("by", Vector(100, 0, 0)));
        var error = Assert.IsType<ErrorValue>(await Last(a, far, Node("op.intersect", ("target", Ref(a)), ("tool", Ref(far)))));
        Assert.Equal(BuiltIn.EmptyIntersection, error.Code);
        Assert.Equal("The target and the tool don't overlap, so intersecting them leaves nothing.", error.Message);
    }

    [Fact]
    public async Task Extrude_takes_a_sketch_or_faces_and_symmetric_is_the_whole_length()
    {
        var oneWay = PartOf(await Last(Rect(20, 10), Node("op.extrude", ("profile", Up), ("distance", Mm(6)))));
        Assert.Equal(1200, oneWay.Volume, 6);
        Assert.Equal(0, oneWay.Shape.Bounds().Value.Minimum.Z, 6);

        var symmetric = PartOf(await Last(Rect(20, 10), Node("op.extrude", ("profile", Up), ("distance", Mm(6)), ("extent", Choice("symmetric")))));
        Assert.Equal(1200, symmetric.Volume, 6); // the distance in all, not twice it
        Assert.Equal(-3, symmetric.Shape.Bounds().Value.Minimum.Z, 6);
        Assert.Equal(3, symmetric.Shape.Bounds().Value.Maximum.Z, 6);

        var box = Box(30, 20, 10);
        var raised = PartOf(await Last(box, Node("op.extrude", ("profile", TopOf("select.faces", Ref(box))), ("distance", Mm(4)))));
        Assert.Equal(30 * 20 * 4, raised.Volume, 6);
    }

    [Fact]
    public async Task Offset_grows_a_sketch()
    {
        var grown = SketchOf(await Last(Rect(20, 10), Node("op.offset", ("shape", Up), ("distance", Mm(1)))));
        Assert.Equal(22 * 12 - (4 - Math.PI), grown.Area, 6); // its corners rounded
    }

    [Fact]
    public void What_a_merged_operation_makes_follows_its_input_and_is_said_once()
    {
        var registry = Registry.Default;
        foreach (var id in new[] { "op.move", "op.rotate", "op.join", "op.cut", "op.intersect", "op.offset" })
        {
            var op = registry[id];
            Assert.NotNull(op.OutputFollows);
            Assert.Equal(ValueKind.Any, op.Output); // nothing can read a fixed kind that isn't so
            Assert.Equal(ValueKind.Sketch, op.Gives(Graphs.Node.Args((op.OutputFollows!, Up)), _ => ValueKind.Sketch));
        }

        Assert.Equal([ValueKind.Part, ValueKind.Sketch], registry["op.join"].Makes);
        Assert.Equal(ValueKind.Part, registry["op.join"].Gives(Graphs.Node.Args(("target", Up)), _ => ValueKind.Part));
        Assert.Equal(ValueKind.Any, registry["op.join"].Gives(Graphs.Node.Args(("target", Up)), _ => ValueKind.Any)); // never a guess
        Assert.Equal(ValueKind.Part, registry["op.extrude"].Gives(Graphs.Node.Args(("profile", Up)), _ => ValueKind.Sketch)); // fixed

        // The registry refuses an operation whose output follows an input with a fixed Output besides.
        var wrong = new Operation
        {
            Id = "test.wrong", DisplayName = "Wrong", Category = "Test", NameStem = "wrong",
            Parameters = [new Parameter("shape", "Shape", ValueKind.Part)], Output = ValueKind.Part, OutputFollows = "shape",
            Chain = Chain.Leads("shape", carriesOn: "shape"), Evaluate = i => i["shape"], Export = e => e["shape"],
        };
        Assert.Throws<ArgumentException>(() => new Registry([wrong]));
    }

    [Fact]
    public void A_groups_shape_is_its_last_node_that_makes_one_whatever_a_merged_operation_was_given()
    {
        var sketch = Rect(20, 10);
        var group = Node(Flow.Group).WithBlocks(Block.Of("nodes", sketch, Node("op.move", ("shape", Ref(sketch)), ("by", Vector(1, 0, 0))),
            Node("value.number", ("value", Mm(3)))));
        Assert.Equal("op.move", Flow.ShapeOf(group, Registry.Default.Find)!.Operation);
    }

    [Fact]
    public async Task The_export_is_typed_by_what_the_input_is_and_gives_the_graphs_result()
    {
        var a = Rect(20, 10);
        var b = Disc(5);
        var moved = Node("op.move", ("shape", Ref(b)), ("by", Vector(10, 0, 0)));
        var cut = Node("op.cut", ("target", Ref(a)), ("tool", Ref(moved)));
        var graph = await Filled(Linked(a, b, moved, cut, Node("op.extrude", ("profile", Ref(cut)), ("distance", Mm(4)), ("extent", Choice("symmetric")))));
        var code = CSharpExport.Export(graph);
        Assert.Contains("Sketch moved1 = ", code);
        Assert.Contains("Sketch cut1 = ", code);
        Assert.Contains("new ModelExtrudeOptions { BothDirections = true }", code);

        var (exported, value) = await Both(a, b, moved, cut, Node("op.extrude", ("profile", Ref(cut)), ("distance", Mm(4)), ("extent", Choice("symmetric"))));
        Assert.Equal(PartOf(value).Volume, Assert.IsAssignableFrom<Part>(exported).Volume, 9);

        // A list of tools, folded into the target as the graph does.
        var plate = Box(40, 20, 10);
        var pin = Node("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30)), ("align", Choice("centre")));
        var pins = Node("value.list").WithBlocks(Block.Of("items", Node("op.move", ("shape", Ref(pin)), ("by", Vector(-10, 0, 0))),
            Node("op.move", ("shape", Ref(pin)), ("by", Vector(10, 0, 0)))));
        var (listed, cutFromList) = await Both(plate, pin, pins, Node("op.cut", ("target", Ref(plate)), ("tool", Ref(pins))));
        Assert.Equal(PartOf(cutFromList).Volume, Assert.IsAssignableFrom<Part>(listed).Volume, 9);
    }

    [Theory]
    [InlineData("op.extrude-sketch", "Extrude", "op.extrude")]
    [InlineData("sketch.move", "Move", "op.move")]
    [InlineData("sketch.union", "Join", "op.join")]
    [InlineData("sketch.cut", "Cut", "op.cut")]
    [InlineData("sketch.intersect", "Intersect", "op.intersect")]
    [InlineData("op.union-all", "Join", "op.join")]
    [InlineData("op.cut-all", "Cut", "op.cut")]
    [InlineData("sketch.offset", "Offset", "op.offset")]
    public void A_file_holding_an_operation_that_went_is_refused_naming_the_one_that_stayed(string old, string name, string now)
    {
        var json = $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Json}} "nodes": [ { "id": "a", "operation": "{{old}}", "arguments": {} } ] }""";
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Equal($"node 1: the operation \"{old}\" is gone: {name} (\"{now}\") does its work now.", e.Message);
    }

    [Theory]
    [InlineData("part.cone", "bottom", "bottom is now diameter: the diameter at the bottom, twice the radius bottom once was.")]
    [InlineData("part.cone", "top", "top is now tip: the diameter at the top, twice the radius top once was; 0 comes to a point.")]
    [InlineData("part.torus", "ring", "ring is now diameter: the outside diameter, as callipers measure it: the ring diameter through the tube's middle plus the tube's diameter.")]
    [InlineData("part.cylinder", "radius", "radius is now diameter: the diameter, twice the radius.")]
    [InlineData("part.box", "origin", "origin is now align: how it sits against the origin: base, standing on the XY plane centred over the origin, or centre, centred on it.")]
    [InlineData("part.wedge", "origin", "origin is now align: how it sits against the origin")]
    [InlineData("op.hole", "ends", "ends is now extent: how far the hole goes, as an Extrude's Extent says how far it goes: through, or to-depth, as deep as the Depth.")]
    public void A_file_holding_a_parameter_renamed_is_refused_saying_what_it_is_now(string operation, string old, string said)
    {
        // A size that changed its meaning changed its name (F10's review), so a file or text holding the old one is
        // refused, never read as half the size.
        var json = $$"""{ "format": "swarf", "version": 4, "draft": {{GraphFile.Draft}}, {{FileSettings.Json}} "nodes": [ { "id": "a", "operation": "{{operation}}", "arguments": { "{{old}}": { "number": 10, "unit": "mm" } } } ] }""";
        var e = Assert.Throws<GraphFileException>(() => GraphFile.Read(json));
        Assert.Contains($"has no parameter \"{old}\". {said}", e.Message, StringComparison.Ordinal);
    }
}
