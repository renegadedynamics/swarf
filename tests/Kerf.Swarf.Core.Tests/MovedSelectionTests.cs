using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Topology;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A selection that went to another element of the same size (C14), in whole graphs and in their exported programs: the chamfer of "the
/// last hole" of several, whose cut is then suppressed. <see cref="MovedSelectionSweepTests"/> counts the comparison itself over many edits.
/// </summary>
public sealed class MovedSelectionTests
{
    private const string LastHole = ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()";

    // A 100 × 40 plate with 8 mm holes along its middle, and what is then made of it.
    private static List<Node> Plate(double height, params double[] holes)
    {
        List<Node> nodes = [Box(100, 40, height).Named("plate")];
        foreach (var (x, i) in holes.Select((x, i) => (x, i)))
        {
            var drill = Node("part.cylinder", ("diameter", Mm(8)), ("height", Mm(100)), ("align", Choice("centre"))).Named($"drill{i}");
            var there = Node("op.move", ("shape", Ref(drill)), ("by", Vector(x, 0, 0))).Named($"there{i}");
            nodes.AddRange([drill, there, Node("op.cut", ("target", Ref(nodes[^1])), ("tool", Ref(there))).Named($"hole{i}")]);
        }

        return nodes;
    }

    private static Node Chamfer(Argument of, string rule = LastHole) => Node("op.chamfer", ("edges", Select(BuiltIn.SelectEdges, of, rule)), ("length", Mm(0.5))).Named("chamfer");

    private static Graph Off(Graph graph, string name) => graph.Replace(graph.EveryNode().Single(n => n.Name == name) with { Suppressed = true });

    private static Graph Higher(Graph graph, double height) => graph.Replace(graph.EveryNode().Single(n => n.Name == "plate").WithArgument("height", Mm(height)));

    [Fact]
    public async Task The_last_holes_chamfer_warns_naming_both_once_its_cut_is_suppressed_and_so_does_the_code()
    {
        var nodes = Plate(10, -30, 0, 30);
        var graph = await Filled(Linked([.. nodes, Chamfer(Ref(nodes[^1]))]));
        await ExportCaseCheckTests.Agreeing(graph, 0);
        await ExportCaseCheckTests.Agreeing(Higher(graph, 16), 0);

        // Suppressed, alone and as the plate is made thicker in the same edit: the hole at 0 was there, and wasn't chosen.
        foreach (var (gone, top) in new[] { (Off(graph, "hole2"), 5), (Off(Higher(graph, 16), "hole2"), 8) })
        {
            var (swarf, code, _) = await ExportCaseCheckTests.Said(gone);
            Assert.Equal(swarf, code);
            var said = InWords.Plain(Assert.Single(swarf));
            Assert.StartsWith(BuiltIn.SelectionChanged, said);
            Assert.Contains($"(-4, 0, {top}) mm", said); // the one it went to, by the point it is known by on it
            Assert.Contains("(26, 0, 5) mm", said); // and the one it was
        }

        // Another hole's cut suppressed is no change to it.
        await ExportCaseCheckTests.Agreeing(Off(graph, "hole0"), 0);
    }

    [Fact]
    public async Task Each_pass_of_a_loop_and_each_call_of_a_function_says_it_of_its_own()
    {
        // Pass i chamfers hole i, counted along the plate: with the first hole's cut suppressed, each pass that still finds one has the
        // hole that was the next pass's.
        var nodes = Plate(10, -30, 0, 30);
        var loop = Node(Flow.Repeat, ("count", Plain(2))).Named("again");
        var each = Node("op.chamfer", ("edges", new Selector(Selects.Edges, Ref(nodes[^1]), SelectorSteps.Of([.. SelectorSteps.Parse(".Where(GeomType.Circle).GroupBy(Axis.Z).Last()").Steps,
            GroupStep.AlongAxis(AxisOf("X"), new LoopVariable(loop.Id))]), null)), ("length", Mm(0.5))).Named("each");
        var looped = await Filled(Linked([.. nodes, loop.WithBlocks(Block.Of("body", each))]));
        await ExportCaseCheckTests.Agreeing(looped, 0);
        await ExportCaseCheckTests.Agreeing(Higher(looped, 16), 0);
        await ExportCaseCheckTests.Agreeing(Off(looped, "hole0"), 2);

        // A function called on two plates: only the call whose plate lost its hole.
        var body = Chamfer(new Input("shape"));
        var function = new Function("fn.last", "Last", SchematiqList.Create(new FunctionInput("shape", ValueKind.Part)), SchematiqList.Create(body));
        var (a, b) = (Plate(10, -30, 0, 30), Plate(12, -20, 25).Select(n => n.Named("b" + n.Name)).ToList());
        var calls = new[] { a[^1], b[^1] }.Select((of, i) => Graphs.Node.Create("fn.last", 1, ("shape", Ref(of))).Named($"call{i}")).ToArray();
        var called = await Filled(Graph.Of([.. a, .. b, .. calls]) with { Functions = SchematiqList.Create(function) });
        await ExportCaseCheckTests.Agreeing(called, 0);
        var (swarf, code, _) = await ExportCaseCheckTests.Said(Off(called, "bhole1"));
        Assert.Equal(swarf, code);
        Assert.Contains("As call1 calls it", Assert.Single(swarf), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_shapes_places_are_written_once_in_the_file_and_in_the_code_for_all_its_selectors()
    {
        var nodes = Plate(10, -30, 0, 30);
        var others = new[] { ".ParallelTo(Axis.X).GroupBy(Axis.Z).Last()", ".ParallelTo(Axis.Z)" }.Select((rule, i) => Node(BuiltIn.SelectEdges, ("select", Select(BuiltIn.SelectEdges, Ref(nodes[^1]), rule))).Named($"some{i}"));
        var graph = await Filled(Linked([.. nodes, .. others, Chamfer(Ref(nodes[^1]))]));
        var text = GraphFile.Write(graph);
        Assert.Equal(1, text.Split("\"marks\":").Length - 1);
        Assert.Equal(3, text.Split("\"shape\": 1,").Length - 1);
        var back = GraphFile.Read(text);
        Assert.Equal(text, GraphFile.Write(back));
        static IEnumerable<Expectation?> Held(Graph g) => g.Nodes.SelectMany(n => SelectorPlace.In(n)).Select(p => p.Selector.Expect);
        Assert.Equal(Held(graph), Held(back));
        // Opened again, it still knows which hole was chosen (and that a line fewer runs up).
        await ExportCaseCheckTests.Agreeing(back, 0);
        await ExportCaseCheckTests.Agreeing(Off(back, "hole2"), 2);
        var program = CSharpExport.Export(graph);
        Assert.Equal(1, program.Split("PartPlaces.Whole Shape").Length - 1);
    }

    [Fact]
    public void The_inner_of_two_rims_with_one_middle_gone_the_outer_is_not_it()
    {
        // A tube on a plate, its bore's rim chosen as the smaller of the two at its top, which have one middle; and then no bore.
        static Expectation Rim(Part part) => Expectation.Of(SelectorSteps.Parse(".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(ShapeKey.Radius).First()").Edges(part), part);
        static Part At(Part part) => (Part)(Placement.At(new Point3D(12, 5, 15)) * part);
        static Part Tube(double outer, double? bore) => ((Part)new Box(60, 40, 10)).Add(At(new Cylinder(outer, 20))).Value is var part && bore is { } r ? part.Subtract(At(new Cylinder(r, 20))).Value : part;
        Assert.Null(Rim(Tube(8, 3)).Differences(Rim(Tube(9, 3)), "edges"));
        Assert.Null(Rim(Tube(8, 3)).Differences(Rim(Tube(8, 4)), "edges"));
        Assert.NotNull(Rim(Tube(8, 3)).Differences(Rim(Tube(8, null)), "edges"));
        Assert.NotNull(Rim(Tube(8, 3)).Differences(Rim(Tube(3.2, null)), "edges"));
    }

    [Fact]
    public void Of_more_like_it_than_are_held_one_that_isnt_held_is_still_not_taken_for_it()
    {
        // 24 × 12 holes: the one furthest along, of whose 287 fellows at the top the 256 nearest it are held and the rest counted.
        static Part Plate(int gone = -1, double wider = 0) => ((Part)new Box(250, 130 + wider, 4)).Subtract(Enumerable.Range(0, 288).Where(i => i != gone)
            .Select(i => (Part)(Placement.At(new Point3D(-115 + (10 * (i / 12)) + (0.1 * (i % 12)), -55 + (10 * (i % 12)), 0)) * new Cylinder(2, 20)))).Value;
        static Expectation Picked(Part part, string rule) => Expectation.Of(SelectorSteps.Parse(rule).Edges(part), part);
        const string last = ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).Last()", first = ".Where(GeomType.Circle).GroupBy(Axis.Z).Last().GroupBy(Axis.X).First()";
        var then = Picked(Plate(), last);
        Assert.Equal((256, 287 - 256), (then.Others!.Like.Sum(o => o.At.Count), then.Others.More));
        Assert.Null(then.Differences(Picked(Plate(), last), "edges"));
        Assert.Null(then.Differences(Picked(Plate(wider: 20), last), "edges"));
        // One of those far off gone: this one is just where it was.
        Assert.Null(then.Differences(Picked(Plate(gone: 0), last), "edges"));
        // Itself gone, and another taken: the next, which is held, and the furthest off, which isn't.
        Assert.NotNull(then.Differences(Picked(Plate(gone: 287), last), "edges"));
        Assert.NotNull(then.Differences(Picked(Plate(gone: 287), first), "edges"));
        Assert.NotNull(then.Differences(Picked(Plate(gone: 287, wider: 20), last), "edges"));
    }
}
