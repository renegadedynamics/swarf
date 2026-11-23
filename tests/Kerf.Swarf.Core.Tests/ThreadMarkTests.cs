using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// The threads a solid holds travel with it (<see cref="PartValue.Threads"/>, proposed, 22 November 2026), so a Mirror, or
/// a Scale by a negative factor, says it turns their hand however the thread was made: a Kind from a Choice node, a thread
/// cut in a function or a loop, a pattern of threaded parts; and a plain solid mirrored onto a threaded target says nothing.
/// </summary>
public sealed class ThreadMarkTests
{
    private static Graph Tabled(Graph graph) => graph with { Tables = TableLibrary.Swarf.Shipped.ToSchematiqList() };

    private static async Task<Value> Last(Graph graph)
    {
        var results = await new Evaluator().Evaluate(Tabled(graph), TestContext.Current.CancellationToken);
        return results[graph.Nodes[^1].Id];
    }

    private static Node Tapped(Argument target, Argument? kind = null) =>
        Node("op.hole", ("at", Vector(5, 0, 2.5)), ("target", target), ("kind", kind ?? Choice("threaded")), ("thread", Choice("M3"))).Named("tapped");

    private static Node Mirrored(Node shape) => Node("op.mirror", ("shape", Ref(shape)), ("plane", PlaneOf("YZ", 20)));

    private static Notice Said(Value v) => Assert.Single(Assert.IsType<PartValue>(v).Warnings, w => w.Code == BuiltIn.MirrorThread);

    private static void Quiet(Value v) => Assert.DoesNotContain(Assert.IsType<PartValue>(v).Warnings, w => w.Code == BuiltIn.MirrorThread);

    [Fact]
    public async Task A_mirror_of_a_hole_threaded_by_a_choice_node_says_so()
    {
        // The reviewer's case: the Kind comes from a Choice node set to Threaded.
        var finish = Node("value.choice", ("value", new Literal(new ChoiceValue("threaded") { Of = ["plain", "threaded"] }))).Named("finish");
        var plate = Box(20, 20, 5);
        var hole = Tapped(Ref(plate), Ref(finish));
        var said = Said(await Last(Linked(finish, plate, hole, Mirrored(hole))));
        Assert.Contains("the M3 thread of tapped, now left-hand", said.Message);
        Assert.Contains("no ordinary screw", said.Message);
    }

    [Theory]
    [InlineData("op.fillet", "edges", ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()", "radius")]
    [InlineData("op.chamfer", "edges", ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()", "length")]
    [InlineData("op.shell", "openings", ".GroupBy(Axis.Z).Last()", "thickness")]
    public async Task A_fillet_a_chamfer_and_a_shell_of_a_threaded_part_keep_its_threads(string op, string selection, string rule, string size)
    {
        // The review: each took the solid by a selection of its edges or faces, and dropped its threads, so the Mirror after
        // said nothing of a left-hand thread.
        var plate = Box(20, 20, 5);
        var hole = Tapped(Ref(plate));
        var reshaped = Node(op, (selection, Select(op == "op.shell" ? "select.faces" : "select.edges", Ref(hole), rule)), (size, Mm(1)));
        var said = Said(await Last(Linked(plate, hole, reshaped, Mirrored(reshaped))));
        Assert.Contains("the M3 thread of tapped", said.Message);
    }

    [Fact]
    public async Task A_thread_in_a_list_joined_on_is_seen_by_the_mirror()
    {
        var plate = Box(20, 20, 5);
        var hole = Tapped(Ref(plate));
        var block = Node("part.box", ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(30)));
        var list = Node("value.list").WithBlocks(Block.Of("items", Node("op.move", ("shape", Ref(hole)), ("by", Vector(0, 0, 0)))));
        var joined = Node("op.join", ("target", Ref(block)), ("tool", Ref(list)));
        Said(await Last(Linked(plate, hole, block, list, joined, Mirrored(joined))));
    }

    [Fact]
    public async Task A_scaled_thread_is_said_to_be_no_standard_size_and_named_so()
    {
        var plate = Box(20, 20, 5);
        var hole = Tapped(Ref(plate));
        var scaled = Node("op.scale", ("shape", Ref(hole)), ("factor", Plain(2)));
        var result = Assert.IsType<PartValue>(await Last(Linked(plate, hole, scaled)));
        var said = Assert.Single(result.Warnings, w => w.Code == BuiltIn.ScaleThread);
        Assert.Contains("M3 scaled by 2", said.Message);
        Assert.Equal(["M3 scaled by 2"], result.Threads.Select(t => t.Size));
    }

    // The Mirror's word names one thread, once: "the M3 thread of tapped", never "2 M3 threads".
    private static void One(Value v)
    {
        var said = Said(v);
        Assert.Contains("the M3 thread of tapped, now left-hand", said.Message);
        Assert.DoesNotContain("M3 threads", said.Message);
    }

    [Fact]
    public async Task What_gives_back_its_input_unchanged_leaves_its_threads_once()
    {
        // The review: a Scale by 1 hands back its input value, and the threads were added to it again. A Scale by 1, a Move
        // by nothing, a pattern of one, a suppressed step's hand-on and a function returning its argument each leave one.
        var plate = Box(20, 20, 5);
        var hole = Tapped(Ref(plate));
        Node[] steps =
        [
            Node("op.scale", ("shape", Ref(hole)), ("factor", Plain(1))),
            Node("op.move", ("shape", Ref(hole)), ("by", Vector(0, 0, 0))),
            Node("op.pattern-line", ("shape", Ref(hole)), ("count", Plain(1))),
            Node("op.fillet", ("edges", Select("select.edges", Ref(hole), ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()")), ("radius", Mm(1))) with { Suppressed = true },
        ];
        foreach (var step in steps)
        {
            One(await Last(Linked(plate, hole, step, Mirrored(step))));
        }

        var same = new Function("fn.same", "Same", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)),
            SchematiqList.Create(Node("op.move", ("shape", new Input("shape")), ("by", Vector(0, 0, 0)))));
        var call = Graphs.Node.Create("fn.same", 1, ("shape", Ref(hole)));
        One(await Last(Linked(plate, hole, call, Mirrored(call)) with { Functions = SchematiqList.Create(same) }));
    }

    [Fact]
    public async Task A_function_that_fillets_a_tapped_part_keeps_its_thread_once()
    {
        var round = Node("op.fillet", ("edges", Select("select.edges", new Input("shape"), ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last()")), ("radius", Mm(1)));
        var rounded = new Function("fn.rounded", "Rounded", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(round));
        var plate = Box(20, 20, 5);
        var hole = Tapped(Ref(plate));
        var call = Graphs.Node.Create("fn.rounded", 1, ("shape", Ref(hole)));
        One(await Last(Linked(plate, hole, call, Mirrored(call)) with { Functions = SchematiqList.Create(rounded) }));
    }

    [Fact]
    public async Task A_list_of_two_tapped_parts_patterned_and_mirrored_names_each_copy()
    {
        // Two tapped plates side by side in a list, joined, patterned 3 in a line: six threads, all named.
        var plate = Box(20, 20, 5);
        var hole = Tapped(Ref(plate));
        var other = Node("op.move", ("shape", Ref(hole)), ("by", Vector(25, 0, 0)));
        var both = Node("value.list").WithBlocks(Block.Of("items", Node("op.move", ("shape", Ref(hole)), ("by", Vector(0, 0, 0))), Node("op.move", ("shape", Ref(other)), ("by", Vector(0, 0, 0)))));
        var joined = Node("op.join", ("target", Ref(plate)), ("tool", Ref(both)));
        var row = Node("op.pattern-line", ("shape", Ref(joined)), ("count", Plain(3)), ("spacing", Mm(60)));
        var said = Said(await Last(Linked(plate, hole, other, both, joined, row, Node("op.mirror", ("shape", Ref(row)), ("plane", PlaneOf("YZ", 200))))));
        Assert.Contains("6 M3 threads of tapped", said.Message);
    }

    [Fact]
    public async Task A_thread_cut_in_a_function_is_seen_by_the_mirror()
    {
        var hole = Node("op.hole", ("at", Vector(5, 0, 2.5)), ("target", new Input("shape")), ("kind", Choice("threaded")), ("thread", Choice("M3")));
        var tap = new Function("fn.tap", "Tap", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(hole));
        var plate = Box(20, 20, 5);
        var call = Graphs.Node.Create("fn.tap", 1, ("shape", Ref(plate))).Named("tapping");
        var graph = Linked(plate, call, Mirrored(call)) with { Functions = SchematiqList.Create(tap) };
        Said(await Last(graph));
    }

    [Fact]
    public async Task A_thread_cut_in_a_loop_is_seen_by_the_mirror()
    {
        var plate = Box(20, 20, 5);
        var loop = Node("flow.repeat", ("count", Plain(1)), ("from", Ref(plate))).Named("passes");
        loop = loop.WithBlocks(Block.Of("body", Tapped(Ref(loop))));
        Said(await Last(Linked(plate, loop, Mirrored(loop))));
    }

    [Fact]
    public async Task A_mirrored_pattern_of_tapped_bosses_counts_them()
    {
        var boss = Node("part.cylinder", ("diameter", Mm(10)), ("height", Mm(8)));
        var tapped = Node("op.hole", ("at", Vector(0, 0, 8)), ("target", Ref(boss)), ("kind", Choice("threaded")), ("thread", Choice("M4")),
            ("extent", Choice("to-depth")), ("depth", Mm(6))).Named("tapped");
        var moved = Node("op.move", ("shape", Ref(tapped)), ("by", Vector(20, 0, 0)));
        var ring = Node("op.pattern-circle", ("shape", Ref(moved)), ("count", Plain(3)));
        var said = Said(await Last(Linked(boss, tapped, moved, ring, Node("op.mirror", ("shape", Ref(ring)), ("plane", PlaneOf("YZ", 40))))));
        Assert.Contains("3 M4 threads of tapped, now left-hand", said.Message);
    }

    [Fact]
    public async Task A_plain_box_mirrored_onto_a_threaded_target_says_nothing_of_threads()
    {
        var plate = Box(20, 20, 5);
        var hole = Tapped(Ref(plate));
        var block = Node("part.box", ("length", Mm(4)), ("width", Mm(4)), ("height", Mm(4)));
        var mirrored = Node("op.mirror", ("shape", Ref(block)), ("plane", PlaneOf("YZ", 5)), ("result", Choice("join")), ("target", Ref(hole)));
        var result = await Last(Linked(plate, hole, block, mirrored));
        Quiet(result);
        // The target's thread is carried on, still right-hand.
        Assert.Equal([false], ((PartValue)result).Threads.Select(t => t.LeftHanded));
    }

    [Fact]
    public async Task A_mirror_of_a_mirror_says_its_threads_are_right_hand_again()
    {
        var plate = Box(20, 20, 5);
        var hole = Tapped(Ref(plate));
        var once = Mirrored(hole);
        var twice = Node("op.mirror", ("shape", Ref(once)), ("plane", PlaneOf("YZ", 20)));
        var said = Said(await Last(Linked(plate, hole, once, twice)));
        Assert.Contains("now right-hand", said.Message);
        Assert.Contains("right-hand again", said.Message);
    }

    [Fact]
    public async Task A_scale_never_mirrors_a_thread_and_a_move_keeps_it()
    {
        // Scale refuses a negative factor, the other way a thread could be mirrored; a positive one keeps the hand, silent.
        var plate = Box(20, 20, 5);
        var hole = Tapped(Ref(plate));
        Assert.Equal("swarf.scale-factor", Assert.IsType<ErrorValue>(await Last(Linked(plate, hole, Node("op.scale", ("shape", Ref(hole)), ("factor", Plain(-1)))))).Code);
        Quiet(await Last(Linked(plate, hole, Node("op.scale", ("shape", Ref(hole)), ("factor", Plain(2))))));
        // A move keeps the mark, and says nothing.
        var moved = await Last(Linked(plate, hole, Node("op.move", ("shape", Ref(hole)), ("by", Vector(0, 0, 10)))));
        Quiet(moved);
        Assert.Single(((PartValue)moved).Threads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_tapped_part_placed_against_another_turned_or_flipped_carries_its_thread_once_and_where_the_hole_went(bool flip)
    {
        // A 30 × 20 × 10 plate, centred, an M5 through it from the top; put by its bottom on the +X side of a 40 mm block at
        // x = 100, turned 30°. The plate's up becomes +X (flipped, −X), so the hole's axis is the line y = z = 0 from x = 120
        // to 130 (flipped, 110 to 120). A record carries no place of its own (which node, size and hand): where the thread
        // is is the solid's, so the thread's faces are measured there. Place against turns, never mirrors (its Flip is a
        // half turn), so the hand stays right and nothing is said; a Mirror after names the one thread.
        var plate = Box(30, 20, 10);
        var hole = Node("op.hole", ("at", Vector(0, 0, 5)), ("target", Ref(plate)), ("kind", Choice("threaded")), ("thread", Choice("M5"))).Named("tapped");
        var block = Box(40, 40, 40);
        var moved = Node("op.move", ("shape", Ref(block)), ("by", Vector(100, 0, 0)));
        var placed = Node(BuiltIn.PlaceAgainst, ("face", Select("select.faces", Ref(hole), ".GroupBy(Axis.Z).First()")),
            ("against", Select("select.faces", Ref(moved), ".GroupBy(Axis.X).Last()")), ("how", Choice("on")), ("turn", Deg(30)),
            ("flip", new Literal(new BooleanValue(flip))));
        var value = await Last(Linked(plate, hole, block, moved, placed));
        Assert.True(value is PartValue, $"{(value as ErrorValue)?.Code}: {(value as ErrorValue)?.Message}");
        var result = (PartValue)value;
        Quiet(result);
        Assert.DoesNotContain(result.Warnings, w => w.Code == BuiltIn.ScaleThread);
        var mark = Assert.Single(result.Threads);
        Assert.Equal(("M5", false), (mark.Size, mark.LeftHanded));

        var (from, to) = flip ? (110.0, 120.0) : (120.0, 130.0);
        var thread = result.Part.Faces().Where(f => f.GeomType is not (GeomType.Plane or GeomType.Cylinder or GeomType.Cone)).ToList();
        Assert.NotEmpty(thread);
        foreach (var v in thread.SelectMany(f => f.Vertices()))
        {
            Assert.InRange(System.Math.Sqrt(v.Y * v.Y + v.Z * v.Z), 2.1, 2.8);
            Assert.InRange(v.X, from - 0.01, to + 0.01);
        }

        One5(await Last(Linked(plate, hole, block, moved, placed, Mirrored(placed))));
    }

    private static void One5(Value v)
    {
        var said = Said(v);
        Assert.Contains("the M5 thread of tapped, now left-hand", said.Message);
        Assert.DoesNotContain("M5 threads", said.Message);
    }
}
