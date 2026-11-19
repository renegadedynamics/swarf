using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Sketches (C20; 0.1's construction nodes replaced by sketches, docs/sketch-nodes.md part 3): each graph's result by number, its C# compiled and run
/// to the same solid (C9), and its file read back (C13).</summary>
public sealed class SketchTests
{
    private static Literal Bool(bool b) => new(new BooleanValue(b));

    public static TheoryData<string> Graphs => new()
    {
        "a plate with a hole", "an outline of lines and arcs", "offset and rounded", "on a plane, revolved",
        "on a face", "a polygon, both ways", "sketch Booleans", "one face of a sketch chosen and extruded", "regions of a divided rectangle, one extruded", "a slot, as a link",
    };

    /// <summary>A graph, and the volume its last node's solid should have, worked out by hand.</summary>
    private static (Graph Graph, double Volume) Build(string name)
    {
        switch (name)
        {
            case "a plate with a hole":
            {
                var plate = Rect(50, 20);
                var hole = Disc(4);
                var moved = Node("sketch.move", ("sketch", Up), ("offset", Vector(15, 0, 0)));
                var cut = Node("sketch.cut", ("sketch", Ref(plate)), ("tool", Up));
                var solid = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(8)));
                return (Graph.Of(plate, hole, moved, cut, solid), (50 * 20 - Math.PI * 16) * 8);
            }

            case "an outline of lines and arcs":
            {
                // A 30 × 20 rectangle whose top right corner is a quarter circle of radius 10, tangent to both sides.
                var face = Sketch("""
                    line bottom (0, 0) (30, 0)
                    line right (30, 0) (30, 10)
                    arc corner (20, 10) (30, 10) (20, 20)
                    line top (20, 20) (0, 20)
                    line left (0, 20) (0, 0)
                    coincident bottom.end right.start
                    coincident right.end corner.start
                    coincident corner.end top.start
                    coincident top.end left.start
                    coincident left.end bottom.start
                    """);
                var solid = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(5)));
                return (Graph.Of(face, solid), (30 * 20 - 100 + Math.PI * 25) * 5);
            }

            case "offset and rounded":
            {
                var square = Rect(20, 20);
                var grown = Node("sketch.offset", ("sketch", Up), ("distance", Mm(2)));
                var shrunk = Node("sketch.offset", ("sketch", Ref(square)), ("distance", Mm(-2)));
                var rounded = Node("sketch.round-corners", ("sketch", Up), ("radius", Mm(3)));
                var grownSolid = Node("op.extrude-sketch", ("sketch", Ref(grown)), ("distance", Mm(1)));
                var roundedSolid = Node("op.extrude-sketch", ("sketch", Ref(rounded)), ("distance", Mm(1)));
                var both = Node("op.move", ("shape", Up), ("offset", Vector(0, 0, 5)));
                var union = Node("op.join", ("target", Ref(grownSolid)), ("tool", Up));
                var grownArea = 400 + 4 * 20 * 2 + Math.PI * 4;
                var roundedArea = 256 - 4 * (9 - Math.PI * 9 / 4);
                return (Graph.Of(square, grown, shrunk, rounded, grownSolid, roundedSolid, both, union), grownArea + roundedArea);
            }

            case "on a plane, revolved":
            {
                // A ring: a 4 × 6 rectangle from x = 8 to 12, placed on the XZ plane, turned about Z.
                var drawn = Rect(4, 6);
                var face = Node("sketch.move", ("sketch", Up), ("offset", Vector(10, 0, 0)));
                var onXz = Node("sketch.place", ("sketch", Up), ("plane", Choice("xz")), ("offset", Mm(0)));
                var turned = Node("op.revolve", ("sketch", Up), ("axis", Choice("z")), ("angle", Deg(360)));
                return (Graph.Of(drawn, face, onXz, turned), Math.PI * (12 * 12 - 8 * 8) * 6);
            }

            case "on a face":
            {
                // A boss on a box's top: a circle placed on the top face, extruded and joined.
                var box = Box(30, 30, 10);
                var top = Node("select.faces", ("shape", Up), ("steps", Steps(".GroupBy(Axis.Z).Last()")), ("fingerprint", Steps("")));
                var circle = Disc(5);
                var placed = Node("sketch.on-face", ("sketch", Up), ("face", Ref(top)));
                var boss = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(4)));
                var joined = Node("op.join", ("target", Ref(box)), ("tool", Up));
                return (Graph.Of(box, top, circle, placed, boss, joined), 9000 + Math.PI * 25 * 4);
            }

            case "a polygon, both ways":
            {
                var hexagon = Sketch(Sketching.Starters.Polygon(6, 10));
                var solid = Node("op.extrude-sketch", ("sketch", Up), ("distance", Mm(4)), ("both", Bool(true)));
                return (Graph.Of(hexagon, solid), 3 * Math.Sqrt(3) / 2 * 100 * 4 * 2); // the distance each way, as build123d
            }

            case "sketch Booleans":
            {
                var a = Rect(20, 10);
                var b = Disc(5);
                var joined = Node("sketch.union", ("sketch", Ref(a)), ("tool", Ref(b)));
                var common = Node("sketch.intersect", ("sketch", Ref(a)), ("tool", Ref(b)));
                var solid = Node("op.extrude-sketch", ("sketch", Ref(joined)), ("distance", Mm(1)));
                var other = Node("op.extrude-sketch", ("sketch", Ref(common)), ("distance", Mm(1)));
                var moved = Node("op.move", ("shape", Up), ("offset", Vector(0, 0, 3)));
                var both = Node("op.join", ("target", Ref(solid)), ("tool", Up));
                return (Graph.Of(a, b, joined, common, solid, other, moved, both), 200 + Math.PI * 25);
            }

            case "one face of a sketch chosen and extruded":
            {
                // Two separate rectangles make a sketch of two faces (as Regions will); a face selector chooses the left.
                var left = Rect(10, 10);
                var right = Rect(20, 10);
                var moved = Node("sketch.move", ("sketch", Up), ("offset", Vector(30, 0, 0)));
                var both = Node("sketch.union", ("sketch", Ref(left)), ("tool", Up));
                var chosen = Node("select.faces", ("shape", Up), ("steps", Steps(".GroupBy(Axis.X).First()")), ("fingerprint", Steps("")));
                var solid = Node("op.extrude", ("faces", Up), ("distance", Mm(5)));
                return (Graph.Of(left, right, moved, both, chosen, solid), 10 * 10 * 5);
            }

            case "a slot, as a link":
            {
                // The link a trial built from a rectangle and two circles: 50 mm between centres, 16 mm wide, two 6 mm holes, 4 mm thick.
                var slot = Sketch(Sketching.Starters.Slot(50, 8));
                var hole = Disc(3);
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
                    Rect(40, 20),
                    Sketch("line divide (5, -10) (5, 10)\nfix divide.start\nfix divide.end"),
                    Sketch("line tail (20, 0) (30, 0)\nfix tail.start\nfix tail.end")));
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
                Disc(10),
                Disc(10), Node("sketch.move", ("sketch", Up), ("offset", Vector(12, 0, 0))))),
            Node("sketch.regions", ("curves", Up)));
        var three = Assert.IsType<SketchValue>((await new Evaluator().Evaluate(circles, token))[circles.Nodes[1].Id]);
        // The unmoved second circle is an item too, lying on the first: Kerf takes it as the same curve.
        Assert.Equal(3, three.Sketch.Faces().Count);
    }
}
