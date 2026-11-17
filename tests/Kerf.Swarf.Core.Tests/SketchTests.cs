using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Sketches, construction first (C20, roadmap step 10): each graph's result by number, its C# compiled and run
/// to the same solid (C9), and its file read back (C13).</summary>
public sealed class SketchTests
{
    private static Literal Bool(bool b) => new(new BooleanValue(b));

    public static TheoryData<string> Graphs => new()
    {
        "a plate with a hole", "an outline of lines and arcs", "an open outline closed", "offset and rounded", "on a plane, revolved",
        "on a face", "a polygon, both ways", "sketch Booleans", "one face of a sketch chosen and extruded", "regions of a divided rectangle, one extruded", "a slot, as a link",
    };

    /// <summary>A graph, and the volume its last node's solid should have, worked out by hand.</summary>
    private static (Graph Graph, double Volume) Build(string name)
    {
        switch (name)
        {
            case "a plate with a hole":
            {
                var plate = Node("sketch.rectangle", ("width", Mm(50)), ("height", Mm(20)));
                var hole = Node("sketch.circle", ("radius", Mm(4)));
                var moved = Node("sketch.move", ("sketch", Up), ("offset", Vector(15, 0, 0)));
                var cut = Node("sketch.cut", ("sketch", Ref(plate)), ("tool", Up));
                var solid = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(8)));
                return (Graph.Of(plate, hole, moved, cut, solid), (50 * 20 - Math.PI * 16) * 8);
            }

            case "an outline of lines and arcs":
            {
                // A 30 × 20 rectangle whose top right corner is a quarter circle of radius 10, tangent to both sides.
                var start = Node("outline.line", ("from", Vector(0, 0, 0)), ("to", Vector(30, 0, 0)));
                var up = Node("outline.line-to", ("outline", Up), ("to", Vector(30, 10, 0)));
                var corner = Node("outline.tangent-arc-to", ("outline", Up), ("to", Vector(20, 20, 0)));
                var back = Node("outline.line-to", ("outline", Up), ("to", Vector(0, 20, 0)));
                var down = Node("outline.line-to", ("outline", Up), ("to", Vector(0, 0, 0)));
                var face = Node("outline.close", ("outline", Up));
                var solid = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(5)));
                return (Graph.Of(start, up, corner, back, down, face, solid), (30 * 20 - 100 + Math.PI * 25) * 5);
            }

            case "an open outline closed":
            {
                // A half disc, already closed by its arc; and a radius arc closed by Close's line back to its start, which
                // lies inside the half disc, so their union is the half disc.
                var line = Node("outline.line", ("from", Vector(-10, 0, 0)), ("to", Vector(10, 0, 0)));
                var arc = Node("outline.arc-to", ("outline", Up), ("through", Vector(0, 10, 0)), ("to", Vector(-10, 0, 0)));
                var radius = Node("outline.line", ("from", Vector(0, 0, 0)), ("to", Vector(10, 0, 0)));
                var round = Node("outline.radius-arc-to", ("outline", Up), ("to", Vector(0, 10, 0)), ("radius", Mm(10)));
                var face = Node("outline.close", ("outline", Up)); // adds the line from (0, 10) back to the origin
                var a = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(2)));
                var halfFace = Node("outline.close", ("outline", Ref(arc)));
                var b = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(2)));
                var both = Node("op.union", ("shape", Ref(a)), ("tool", Up));
                return (Graph.Of(line, arc, radius, round, face, a, halfFace, b, both), Math.PI * 100 / 2 * 2);
            }

            case "offset and rounded":
            {
                var square = Node("sketch.rectangle", ("width", Mm(20)), ("height", Mm(20)));
                var grown = Node("sketch.offset", ("sketch", Up), ("distance", Mm(2)));
                var shrunk = Node("sketch.offset", ("sketch", Ref(square)), ("distance", Mm(-2)));
                var rounded = Node("sketch.round-corners", ("sketch", Up), ("radius", Mm(3)));
                var grownSolid = Node("op.extrude-sketch", ("sketch", Ref(grown)), ("distance", Mm(1)));
                var roundedSolid = Node("op.extrude-sketch", ("sketch", Ref(rounded)), ("distance", Mm(1)));
                var both = Node("op.move", ("shape", Up), ("offset", Vector(0, 0, 5)));
                var union = Node("op.union", ("shape", Ref(grownSolid)), ("tool", Up));
                var grownArea = 400 + 4 * 20 * 2 + Math.PI * 4;
                var roundedArea = 256 - 4 * (9 - Math.PI * 9 / 4);
                return (Graph.Of(square, grown, shrunk, rounded, grownSolid, roundedSolid, both, union), grownArea + roundedArea);
            }

            case "on a plane, revolved":
            {
                // A ring: a 4 × 6 rectangle from x = 8 to 12, drawn as an outline, placed on the XZ plane, turned about Z.
                var start = Node("outline.line", ("from", Vector(8, -3, 0)), ("to", Vector(12, -3, 0)));
                var a = Node("outline.line-to", ("outline", Up), ("to", Vector(12, 3, 0)));
                var b = Node("outline.line-to", ("outline", Up), ("to", Vector(8, 3, 0)));
                var face = Node("outline.close", ("outline", Up));
                var onXz = Node("sketch.place", ("sketch", Up), ("plane", Choice("XZ")), ("offset", Mm(0)));
                var turned = Node("op.revolve", ("sketch", Up), ("axis", Choice("Z")), ("angle", Deg(360)));
                return (Graph.Of(start, a, b, face, onXz, turned), Math.PI * (12 * 12 - 8 * 8) * 6);
            }

            case "on a face":
            {
                // A boss on a box's top: a circle placed on the top face, extruded and joined.
                var box = Box(30, 30, 10);
                var top = Node("select.faces", ("shape", Up), ("steps", Steps(".GroupBy(Axis.Z).Last()")), ("fingerprint", Steps("")));
                var circle = Node("sketch.circle", ("radius", Mm(5)));
                var placed = Node("sketch.on-face", ("sketch", Up), ("face", Ref(top)));
                var boss = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(4)));
                var joined = Node("op.union", ("shape", Ref(box)), ("tool", Up));
                return (Graph.Of(box, top, circle, placed, boss, joined), 9000 + Math.PI * 25 * 4);
            }

            case "a polygon, both ways":
            {
                var hexagon = Node("sketch.polygon", ("radius", Mm(10)), ("sides", Plain(6)));
                var solid = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(4)), ("both", Bool(true)));
                return (Graph.Of(hexagon, solid), 3 * Math.Sqrt(3) / 2 * 100 * 4 * 2); // the distance each way, as build123d
            }

            case "sketch Booleans":
            {
                var a = Node("sketch.rectangle", ("width", Mm(20)), ("height", Mm(10)));
                var b = Node("sketch.circle", ("radius", Mm(5)));
                var joined = Node("sketch.union", ("sketch", Ref(a)), ("tool", Ref(b)));
                var common = Node("sketch.intersect", ("sketch", Ref(a)), ("tool", Ref(b)));
                var solid = Node("op.extrude-sketch", ("sketch", Ref(joined)), ("distance", Mm(1)));
                var other = Node("op.extrude-sketch", ("sketch", Ref(common)), ("distance", Mm(1)));
                var moved = Node("op.move", ("shape", Up), ("offset", Vector(0, 0, 3)));
                var both = Node("op.union", ("shape", Ref(solid)), ("tool", Up));
                return (Graph.Of(a, b, joined, common, solid, other, moved, both), 200 + Math.PI * 25);
            }

            case "one face of a sketch chosen and extruded":
            {
                // Two separate rectangles make a sketch of two faces (as Regions will); a face selector chooses the left.
                var left = Node("sketch.rectangle", ("width", Mm(10)), ("height", Mm(10)));
                var right = Node("sketch.rectangle", ("width", Mm(20)), ("height", Mm(10)));
                var moved = Node("sketch.move", ("sketch", Up), ("offset", Vector(30, 0, 0)));
                var both = Node("sketch.union", ("sketch", Ref(left)), ("tool", Up));
                var chosen = Node("select.faces", ("shape", Up), ("steps", Steps(".GroupBy(Axis.X).First()")), ("fingerprint", Steps("")));
                var solid = Node("op.extrude", ("faces", Up), ("distance", Mm(5)));
                return (Graph.Of(left, right, moved, both, chosen, solid), 10 * 10 * 5);
            }

            case "a slot, as a link":
            {
                // The link a trial built from a rectangle and two circles: 50 mm between centres, 16 mm wide, two 6 mm holes, 4 mm thick.
                var slot = Node("sketch.slot", ("centres", Mm(50)), ("width", Mm(16)));
                var hole = Node("sketch.circle", ("radius", Mm(3)));
                var right = Node("sketch.move", ("sketch", Up), ("offset", Vector(25, 0, 0)));
                var left = Node("sketch.move", ("sketch", Ref(hole)), ("offset", Vector(-25, 0, 0)));
                var once = Node("sketch.cut", ("sketch", Ref(slot)), ("tool", Ref(right)));
                var twice = Node("sketch.cut", ("sketch", Up), ("tool", Ref(left)));
                var link = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(4)));
                return (Graph.Of(slot, hole, right, left, once, twice, link), (50 * 16 + Math.PI * 64 - 2 * Math.PI * 9) * 4);
            }

            case "regions of a divided rectangle, one extruded":
            {
                // A 40 × 20 rectangle (x from -20 to 20) divided at x = 5, with a tail off its right side: two regions.
                var curves = Node("value.list").WithBlocks(Block.Of("items",
                    Node("sketch.rectangle", ("width", Mm(40)), ("height", Mm(20))),
                    Node("outline.line", ("from", Vector(5, -10, 0)), ("to", Vector(5, 10, 0))),
                    Node("outline.line", ("from", Vector(20, 0, 0)), ("to", Vector(30, 0, 0)))));
                var regions = Node("sketch.regions", ("curves", Up));
                var left = Node("select.faces", ("shape", Up), ("steps", Steps(".GroupBy(Axis.X).First()")), ("fingerprint", Steps("")));
                var solid = Node("op.extrude", ("faces", Up), ("distance", Mm(5)));
                return (Graph.Of(curves, regions, left, solid), 25 * 20 * 5);
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    [Theory]
    [MemberData(nameof(Graphs))]
    public async Task A_sketch_graph_gives_the_solid_worked_out_by_hand_and_its_CSharp_the_same(string name)
    {
        var (graph, volume) = Build(name);
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        var last = results[graph.Nodes[^1].Id];
        var part = Assert.IsType<PartValue>(last, exactMatch: false).Part;
        // Relative: Kerf's arcs (a slot's ends) round in the tenth decimal place on a part of thousands of mm³.
        Assert.True(Math.Abs(volume - part.Volume) <= 1e-9 * volume, $"{name}: {part.Volume} vs {volume} worked out by hand");

        var code = CSharpExport.Export(graph);
        object actual;
        try
        {
            actual = ExportTests.Run(code);
        }
        catch (Exception e) when (e is not Xunit.Sdk.XunitException)
        {
            throw new Xunit.Sdk.XunitException($"{name}: the exported code threw {e}\n{code}");
        }

        Assert.True(Math.Abs(volume - Assert.IsAssignableFrom<Part>(actual).Volume) < 1e-6 * volume, $"{name}\n{code}");
        var read = GraphFile.Read(GraphFile.Write(graph));
        Assert.Equal(GraphFile.Write(graph), GraphFile.Write(read));
    }

    [Fact]
    public async Task Regions_give_every_enclosed_area_and_warn_of_curves_that_enclose_nothing()
    {
        var token = TestContext.Current.CancellationToken;
        var divided = Build("regions of a divided rectangle, one extruded").Graph;
        var regions = Assert.IsType<SketchValue>((await new Evaluator().Evaluate(divided, token))[divided.Nodes[1].Id]);
        Assert.Equal([500.0, 300.0], regions.Sketch.Faces().Select(f => Math.Round(f.Area, 6))); // largest first, as Kerf orders them
        Assert.Single(regions.Warnings); // the tail encloses nothing

        // Two crossing circles: the lens where they overlap, and two crescents.
        var circles = Graph.Of(Node("value.list").WithBlocks(Block.Of("items",
                Node("sketch.circle", ("radius", Mm(10))),
                Node("sketch.circle", ("radius", Mm(10))), Node("sketch.move", ("sketch", Up), ("offset", Vector(12, 0, 0))))),
            Node("sketch.regions", ("curves", Up)));
        var three = Assert.IsType<SketchValue>((await new Evaluator().Evaluate(circles, token))[circles.Nodes[1].Id]);
        // The unmoved second circle is an item too, lying on the first: Kerf takes it as the same curve.
        Assert.Equal(3, three.Sketch.Faces().Count);

        // An outline drawn over several nodes inside the list: its earlier nodes are items too, lying along the finished
        // outline, and Kerf takes them as the same curves.
        var chain = Graph.Of(Node("value.list").WithBlocks(Block.Of("items",
                Node("outline.line", ("from", Vector(0, 0, 0)), ("to", Vector(20, 0, 0))),
                Node("outline.line-to", ("outline", Up), ("to", Vector(20, 10, 0))),
                Node("outline.line-to", ("outline", Up), ("to", Vector(0, 10, 0))),
                Node("outline.line-to", ("outline", Up), ("to", Vector(0, 0, 0))))),
            Node("sketch.regions", ("curves", Up)));
        var one = Assert.IsType<SketchValue>((await new Evaluator().Evaluate(chain, token))[chain.Nodes[1].Id]);
        Assert.Equal(200, Assert.Single(one.Sketch.Faces()).Area, 6);
    }

    [Fact]
    public async Task What_cant_be_a_sketch_says_so()
    {
        var crossed = Graph.Of(
            Node("outline.line", ("from", Vector(0, 0, 0)), ("to", Vector(10, 10, 0))),
            Node("outline.line-to", ("outline", Up), ("to", Vector(10, 0, 0))),
            Node("outline.line-to", ("outline", Up), ("to", Vector(0, 10, 0))),
            Node("outline.close", ("outline", Up)));
        var halfSides = Graph.Of(Node("sketch.polygon", ("radius", Mm(5)), ("sides", Plain(5.5))));
        var tooSmall = Graph.Of(
            Node("outline.line", ("from", Vector(0, 0, 0)), ("to", Vector(10, 0, 0))),
            Node("outline.radius-arc-to", ("outline", Up), ("to", Vector(30, 0, 0)), ("radius", Mm(5))));
        var token = TestContext.Current.CancellationToken;

        var bowtie = (await new Evaluator().Evaluate(crossed, token))[crossed.Nodes[^1].Id];
        // A crossed outline is one closed loop, but Kerf refuses its face as unorientable: an error, not a wrong sketch.
        Assert.IsType<ErrorValue>(bowtie);

        Assert.Equal("swarf.sides", Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(halfSides, token))[halfSides.Nodes[0].Id]).Code);
        Assert.IsType<ErrorValue>((await new Evaluator().Evaluate(tooSmall, token))[tooSmall.Nodes[^1].Id]);
    }
}
