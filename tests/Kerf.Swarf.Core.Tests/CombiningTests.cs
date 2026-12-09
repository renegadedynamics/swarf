using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// Extrude, Extrude sketch and Revolve making a new solid, or joining it to a target, cutting it from one or intersecting
/// it with one, in the same node (owner, 16 November 2026), with the Booleans' loud checks.
/// </summary>
public sealed class CombiningTests
{
    // Each selector remembers what it selects, as one made in the app does, so a node here warns only of what the
    // test is about.
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(await Filled(Linked(nodes)), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    // A 30 × 20 × 10 box, and its top face extruded 4 mm, combined as asked.
    private static Node[] TopExtruded(string result, double distance = 4)
    {
        var box = Box(30, 20, 10);
        return [box, Node("op.extrude", ("profile", TopOf("select.faces", Up)), ("distance", Mm(distance)), ("result", Choice(result)), ("target", Ref(box)))];
    }

    [Theory]
    [InlineData("new", 30 * 20 * 4)] // the slab above the box, on its own
    [InlineData("join", 30 * 20 * 14)] // the box, 4 mm taller
    [InlineData("cut", 30 * 20 * 6)] // into the material: the box, 4 mm shorter
    [InlineData("intersect", 30 * 20 * 4)] // into the material: the top 4 mm of the box
    public async Task Extruding_faces_makes_joins_cuts_or_intersects(string result, double volume)
    {
        var value = await Last(TopExtruded(result));
        Assert.Equal(volume, PartOf(value).Volume, 6);
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public async Task A_negative_distance_goes_the_other_way_so_a_cut_out_of_the_material_cuts_nothing_and_says_so()
    {
        var value = await Last(TopExtruded("cut", -4));
        Assert.Equal(6000, PartOf(value).Volume, 6);
        Assert.Contains("The extrusion doesn't touch the target: nothing was cut", Assert.Single(value.Warnings).Message);
    }

    [Fact]
    public async Task A_join_that_doesnt_touch_the_target_says_so()
    {
        var small = Box(5, 5, 5);
        var far = Node("op.move", ("shape", Ref(small)), ("by", Vector(100, 0, 0)));
        var box = Box(30, 20, 10);
        var value = await Last(small, far, box,
            Node("op.extrude", ("profile", TopOf("select.faces", Up)), ("distance", Mm(4)), ("result", Choice("join")), ("target", Ref(far))));
        Assert.Contains("The extrusion doesn't touch the target: the result is 2 separate solids", Assert.Single(value.Warnings).Message);
    }

    [Fact]
    public async Task Joining_without_a_target_is_an_error_and_a_new_solid_ignores_one()
    {
        var box = Box(30, 20, 10);
        var missing = await Last(box, Node("op.extrude", ("profile", TopOf("select.faces", Up)), ("distance", Mm(4)), ("result", Choice("join"))));
        Assert.Equal("Extrude needs Target.", Assert.IsType<ErrorValue>(missing).Message);

        // A target that has failed doesn't matter when it isn't used.
        var broken = Node("op.fillet", ("edges", TopOf("select.edges", Ref(box))), ("radius", Mm(50)));
        var value = await Last(box, broken,
            Node("op.extrude", ("profile", TopOf("select.faces", Ref(box))), ("distance", Mm(4)), ("result", Choice("new")), ("target", Ref(broken))));
        Assert.Equal(2400, PartOf(value).Volume, 6);
    }

    [Fact]
    public async Task A_zero_distance_is_refused()
    {
        var value = await Last(TopExtruded("join", 0));
        Assert.Equal("swarf.zero-distance", Assert.IsType<ErrorValue>(value).Code);
    }

    [Fact]
    public async Task A_node_from_before_has_no_result_and_stays_a_new_solid()
    {
        // Files from before the option have no "result": they mean a new solid, as they always did.
        var value = await Last(Box(30, 20, 10), Node("op.extrude", ("profile", TopOf("select.faces", Up)), ("distance", Mm(4))));
        Assert.Equal(2400, PartOf(value).Volume, 6);
    }

    // A 40 × 40 × 10 box with a circle of radius 5 on its top face, extruded 3 mm as asked.
    private static Node[] CircleOnTop(string result)
    {
        var box = Box(40, 40, 10);
        return
        [
            box, Disc(5), Node("sketch.place", ("sketch", Up), ("plane", TopOf("select.faces", Ref(box)))),
            Node("op.extrude", ("profile", Up), ("distance", Mm(3)), ("result", Choice(result)), ("target", Ref(box))),
        ];
    }

    [Theory]
    [InlineData("join", 16000 + 75 * Math.PI)] // a boss on top
    [InlineData("cut", 16000 - 75 * Math.PI)] // a blind hole, into the face the sketch is on
    [InlineData("intersect", 75 * Math.PI)] // the plug the hole would remove
    public async Task Extruding_a_sketch_on_a_face_joins_cuts_or_intersects(string result, double volume) =>
        Assert.Equal(volume, PartOf(await Last(CircleOnTop(result))).Volume, 6);

    [Fact]
    public async Task Revolving_cuts_a_groove()
    {
        // A 4 × 2 rectangle on XZ, moved out 10 mm and up to the top face, turned about Z: a ring 8 to 12 mm from the
        // axis, of which the top 1 mm is in the box.
        var box = Box(40, 40, 10);
        var value = await Last(box,
            Rect(4, 2), Node("sketch.place", ("sketch", Up), ("plane", PlaneOf("XZ"))),
            Node("op.move", ("shape", Up), ("by", Vector(10, 0, 5))),
            Node("op.revolve", ("sketch", Up), ("axis", AxisOf("Z")), ("result", Choice("cut")), ("target", Ref(box))));
        Assert.Equal(16000 - Math.PI * (144 - 64), PartOf(value).Volume, 6);
    }

    public static TheoryData<string> Exported => new() { "join", "cut", "intersect", "new" };

    [Theory]
    [MemberData(nameof(Exported))]
    public async Task Each_way_exports_as_the_same_Kerf_calls(string result)
    {
        foreach (var nodes in new[] { TopExtruded(result), CircleOnTop(result == "new" ? "join" : result) })
        {
            var graph = Linked(nodes);
            var expected = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
            var code = CSharpExport.Export(graph);
            var actual = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
            Assert.Equal(expected.Volume, actual.Volume);
            Assert.Equal(expected.Faces().Count, actual.Faces().Count);
        }
    }

    [Fact]
    public void The_export_reads_as_a_maker_would_write_it()
    {
        var code = CSharpExport.Export(Linked(TopExtruded("cut")));
        Assert.Contains("Part extrusion1 = Booleans.Cut(box1, Warned.Kept(Extrude(Instance.NothingRemembered(box1.Faces().GroupBy(Axis3D.ZAxis).Last(), \"faces\"), -4.0)).Value, made: \"extrusion\");", code);
    }

    [Fact]
    public async Task The_choice_and_target_survive_the_file()
    {
        var graph = Linked(TopExtruded("cut"));
        var read = GraphFile.Read(GraphFile.Write(graph));
        var results = await new Evaluator().Evaluate(read, TestContext.Current.CancellationToken);
        Assert.Equal(3600, PartOf(results[read.Nodes[^1].Id]).Volume, 6);
    }
}
