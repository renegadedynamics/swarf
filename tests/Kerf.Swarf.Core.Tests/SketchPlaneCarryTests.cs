using Kerf.Geometry;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A sketch's own plane travels with it wherever that is exact (the review of F9b, 21 November 2026; D10): kept by
/// Regions, Offset, Round corners and a Boolean of sketches on one plane; carried by Place, Move and Rotate, mapped as the
/// sketch's points are; through a function's result, a loop's pass and a list's item as any value is. So a Revolve with no
/// axis after any of them turns about the sketch's own vertical where it now is. Only sketches on different planes
/// combined have none, and that is said truly, with advice that works. A fixed axis off the sketch's plane warns.
/// </summary>
public sealed class SketchPlaneCarryTests
{
    private static async Task<IReadOnlyDictionary<NodeId, Value>> Results(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    // A square in the sketch's own coordinates, x from 10 to 20, y from 5 to 15: beside its Y, above its X.
    private static string Square(double x0 = 10, double x1 = 20, double y0 = 5, double y1 = 15) => $"""
        line bottom ({x0}, {y0}) ({x1}, {y0})
        line right ({x1}, {y0}) ({x1}, {y1})
        line top ({x1}, {y1}) ({x0}, {y1})
        line left ({x0}, {y1}) ({x0}, {y0})
        coincident bottom.end right.start
        coincident right.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        """;

    private static readonly double Ring = Math.PI * (20 * 20 - 10 * 10) * 10;

    private static Node Revolve(Argument sketch, Argument? axis = null) =>
        axis is null ? Node("op.revolve", ("sketch", sketch), ("result", Choice("new"))) : Node("op.revolve", ("sketch", sketch), ("axis", axis), ("result", Choice("new")));

    // The solids planes and faces are taken from: a wedge, whose ramp is a plane at a slant, and a box, for its top.
    private static readonly Node Wedge = Node("part.wedge", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(30)));
    private static readonly Node Block = Node("part.box", ("length", Mm(30)), ("width", Mm(30)), ("height", Mm(10)));

    private static Argument PlaneArgument(string plane) => plane switch
    {
        "XY" or "XZ" or "YZ" => PlaneOf(plane),
        "XY + 5" => PlaneOf("XY", 5),
        "XZ + 5" => PlaneOf("XZ", 5),
        "ramp" => Select(BuiltIn.SelectFaces, Ref(Wedge), ".Where(GeomType.Plane).GroupBy(ShapeKey.Area).Last()"),
        _ => Select(BuiltIn.SelectFaces, Ref(Block), ".GroupBy(Axis.Z).Last()"), // top
    };

    // Where each of a sketch's corners is in its own frame: what was drawn, if the frame is the one the geometry lies in.
    private static void LiesOnItsFrame(SketchValue sketch, string what, double x0 = 10, double x1 = 20, double y0 = 5, double y1 = 15)
    {
        var f = sketch.Frame ?? throw new Xunit.Sdk.XunitException($"{what}: no plane");
        foreach (var v in sketch.Sketch.Vertices().Select(v => v.Point))
        {
            var (dx, dy, dz) = (v.X - f.Origin.X, v.Y - f.Origin.Y, v.Z - f.Origin.Z);
            var (x, y, z) = (dx * f.XDirection.X + dy * f.XDirection.Y + dz * f.XDirection.Z, dx * f.YDirection.X + dy * f.YDirection.Y + dz * f.YDirection.Z, dx * f.ZDirection.X + dy * f.ZDirection.Y + dz * f.ZDirection.Z);
            Assert.True(Math.Abs(z) < 1e-6, $"{what}: a corner {z} off the frame's plane");
            Assert.True((Math.Abs(x - x0) < 1e-6 || Math.Abs(x - x1) < 1e-6) && (Math.Abs(y - y0) < 1e-6 || Math.Abs(y - y1) < 1e-6),
                $"{what}: a corner at ({x}, {y}) in the frame, not one drawn");
        }
    }

    public static TheoryData<string, string> Placings()
    {
        var data = new TheoryData<string, string>();
        foreach (var from in new[] { "XY", "XZ", "YZ", "XY + 5", "ramp" })
        {
            foreach (var to in new[] { "XY", "XZ", "YZ", "XZ + 5", "ramp", "top" })
            {
                data.Add(from, to);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Placings))]
    public async Task Placed_a_sketch_keeps_the_frame_its_geometry_lies_in_and_turns_about_its_own_vertical(string from, string to)
    {
        var sketch = Sketch(Square()).WithArgument("plane", PlaneArgument(from));
        var placed = Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneArgument(to)));
        var revolve = Revolve(Ref(placed));
        var graph = Linked(Wedge, Block, sketch, placed, revolve);
        var results = await Results(graph);
        LiesOnItsFrame(Assert.IsType<SketchValue>(results[placed.Id]), $"{from} placed on {to}");
        var part = Assert.IsType<PartValue>(results[revolve.Id]);
        Assert.Equal(Ring, part.Part.Volume, 6);
        Assert.Empty(part.Warnings);
    }

    [Theory]
    [InlineData("XZ", "YZ")]
    [InlineData("ramp", "top")]
    public async Task Placed_the_export_carries_the_plane_the_same_way(string from, string to)
    {
        var sketch = Sketch(Square()).WithArgument("plane", PlaneArgument(from));
        var placed = Node("sketch.place", ("sketch", Ref(sketch)), ("plane", PlaneArgument(to)));
        var graph = await Filled(Linked(Wedge, Block, sketch, placed, Revolve(Ref(placed))));
        var app = Assert.IsType<PartValue>((await Results(graph))[graph.Nodes[^1].Id]);
        var exported = Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(graph)));
        Assert.Equal(app.Part.Volume, exported.Volume, 9);
        var (a, b) = (app.Part.Bounds().Value, exported.Bounds().Value);
        Assert.True(Math.Abs(a.Minimum.X - b.Minimum.X) < 1e-6 && Math.Abs(a.Maximum.Y - b.Maximum.Y) < 1e-6 && Math.Abs(a.Maximum.Z - b.Maximum.Z) < 1e-6, $"{a.Minimum}–{a.Maximum} against {b.Minimum}–{b.Maximum}");
    }

    public static TheoryData<string, string> Carryings()
    {
        var data = new TheoryData<string, string>();
        foreach (var plane in new[] { "XY", "XZ" })
        {
            foreach (var step in new[] { "regions", "offset", "round corners", "join", "cut", "intersect", "move", "rotate", "move then place", "a list's item",
                                         "a group's node", "a function's result", "a loop's pass" })
            {
                data.Add(plane, step);
            }
        }

        return data;
    }

    // The step, and the ring a Revolve with no axis makes after it, worked by hand.
    private static (Node[] Nodes, Argument Sketch, double Volume) After(string plane, string step, Node sketch, out Function? function)
    {
        function = null;
        var on = PlaneArgument(plane);
        Node Other(string drawing) => Sketch(drawing).WithArgument("plane", on);
        switch (step)
        {
            case "regions":
            {
                var regions = Node("sketch.regions", ("curves", Ref(sketch)));
                return ([regions], Ref(regions), Ring);
            }

            case "offset":
            {
                var offset = Node("op.offset", ("shape", Ref(sketch)), ("distance", Mm(-1)));
                return ([offset], Ref(offset), Math.PI * (19 * 19 - 11 * 11) * 8);
            }

            case "round corners":
            {
                // Each corner rounded by 1 mm: the square less four corners of (1 - π/4) mm² each, turned about its own Y. By
                // Pappus, the area times the path of its centroid; the centroid stays at x 15, as the rounding is symmetrical.
                var rounded = Node("sketch.round-corners", ("sketch", Ref(sketch)), ("radius", Mm(1)));
                return ([rounded], Ref(rounded), (100 - 4 * (1 - Math.PI / 4)) * 2 * Math.PI * 15);
            }

            case "join":
            {
                var beside = Other(Square(20, 30));
                var joined = Node("op.join", ("target", Ref(sketch)), ("tool", Ref(beside)));
                return ([beside, joined], Ref(joined), Math.PI * (30 * 30 - 10 * 10) * 10);
            }

            case "cut":
            {
                var half = Other(Square(15, 25));
                var cut = Node("op.cut", ("target", Ref(sketch)), ("tool", Ref(half)));
                return ([half, cut], Ref(cut), Math.PI * (15 * 15 - 10 * 10) * 10);
            }

            case "intersect":
            {
                var half = Other(Square(15, 25));
                var common = Node("op.intersect", ("target", Ref(sketch)), ("tool", Ref(half)));
                return ([half, common], Ref(common), Math.PI * (20 * 20 - 15 * 15) * 10);
            }

            case "move":
            {
                // Moved along the sketch's own X and off its plane: the vertical moves with it, so the ring is the same.
                var moved = Node("op.move", ("shape", Ref(sketch)), ("by", Vector(7, 3, 2)));
                return ([moved], Ref(moved), Ring);
            }

            case "rotate":
            {
                var turned = Node("op.rotate", ("shape", Ref(sketch)), ("axis", AxisOf("X")), ("angle", Deg(37)));
                return ([turned], Ref(turned), Ring);
            }

            case "move then place":
            {
                // The guide's picture: a sketch moved, then placed on XZ, with no axis written in.
                var moved = Node("op.move", ("shape", Ref(sketch)), ("by", Vector(15, 0, 0)));
                var placed = Node("sketch.place", ("sketch", Ref(moved)), ("plane", PlaneOf("XZ")));
                return ([moved, placed], Ref(placed), Ring);
            }

            case "a list's item":
            {
                var list = Node("value.list").WithBlocks(Graphs.Block.Of("items", Node("op.move", ("shape", Ref(sketch)), ("by", Vector(0, 0, 0)))));
                return ([list], new PathReference(Ref(list), SchematiqList.Create<PathStep>(new IndexStep(0))), Ring);
            }

            case "a group's node":
            {
                var group = Node("value.group").WithBlocks(Graphs.Block.Of("nodes", Node("op.move", ("shape", Ref(sketch)), ("by", Vector(0, 2, 0))).Named("shifted")));
                return ([group], new PathReference(Ref(group), SchematiqList.Create<PathStep>(new NameStep("shifted"))), Ring);
            }

            case "a function's result":
            {
                function = new Function("fn.lift", "Lift", SchematiqList.Create(new FunctionInput("profile", ValueKind.Sketch)),
                    Body(Node("op.move", ("shape", new Input("profile")), ("by", Vector(0, 0, 4)))));
                var called = Graphs.Node.Create("fn.lift", 1, ("profile", Ref(sketch)));
                return ([called], Ref(called), Ring);
            }

            default:
            {
                var loop = Node("flow.repeat", ("count", Plain(3)), ("from", Ref(sketch)));
                loop = loop.WithBlocks(Graphs.Block.Of("body", Node("op.move", ("shape", Ref(loop)), ("by", Vector(1, 1, 1)))));
                return ([loop], Ref(loop), Ring);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Carryings))]
    public async Task A_revolve_with_no_axis_after_each_turns_about_the_sketchs_own_vertical(string plane, string step)
    {
        var sketch = Sketch(Square()).WithArgument("plane", PlaneArgument(plane));
        var (nodes, given, volume) = After(plane, step, sketch, out var function);
        var revolve = Revolve(given);
        var graph = new Graph(SchematiqList.Create<Node>([sketch, .. nodes, revolve]));
        graph = function is null ? graph : graph with { Functions = SchematiqList.Create(function) };
        var part = Assert.IsType<PartValue>((await Results(graph))[revolve.Id]);
        Assert.Equal(volume, part.Part.Volume, 3);
        Assert.DoesNotContain(part.Warnings, w => w.Code != Sketching.ConstrainedSketches.NotFullyConstrained);

        // The export gives the same, where it follows the plane; where it can't, it says so.
        string code;
        try
        {
            code = CSharpExport.Export(graph);
        }
        catch (ExportException refused) when (step is "a function's result" or "a loop's pass")
        {
            Assert.Contains("can't follow its Sketch's plane here", refused.Message, StringComparison.Ordinal);
            return;
        }

        Assert.Equal(part.Part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 6);
    }

    [Fact]
    public async Task A_centred_sketch_moved_aside_then_placed_still_straddles_its_own_vertical_and_is_told_the_fixed_axis_that_works()
    {
        // The guide's old picture: a 6 × 20 rectangle centred on its origin, moved 15 along X, placed on XZ. Its plane moves
        // with it, so its own vertical is Z through (15, 0, 0), through its middle: said, with Z, which it was moved beside.
        var rectangle = Rect(6, 20);
        var moved = Node("op.move", ("shape", Ref(rectangle)), ("by", Vector(15, 0, 0)));
        var placed = Node("sketch.place", ("sketch", Ref(moved)), ("plane", PlaneOf("XZ")));
        var revolve = Revolve(Ref(placed));
        var fixedZ = Revolve(Ref(placed), AxisOf("Z"));
        var results = await Results(Linked(rectangle, moved, placed, revolve, fixedZ));
        var error = Assert.IsType<ErrorValue>(results[revolve.Id]);
        Assert.Equal(BuiltIn.AxisCrosses, error.Code);
        Assert.EndsWith("choose another Axis in the inspector: Z, which lies in the sketch's plane with the sketch to one side.", error.Try, StringComparison.Ordinal);
        Assert.Equal(Math.PI * (18 * 18 - 12 * 12) * 20, Assert.IsType<PartValue>(results[fixedZ.Id]).Part.Volume, 6); // followed
    }

    [Fact]
    public async Task Sketches_on_two_planes_combined_have_no_plane_and_say_so_truly()
    {
        // A square on XY joined with one on XY + 5: two planes, so no vertical. Said in words true for it, with advice that
        // can be followed: revolve each on its own, or combine sketches on one plane.
        var low = Sketch(Square());
        var high = Sketch(Square(12, 18)).WithArgument("plane", PlaneOf("XY", 5));
        var joined = Node("op.join", ("target", Ref(low)), ("tool", Ref(high)));
        var revolve = Revolve(Ref(joined));
        var results = await Results(Linked(low, high, joined, revolve));
        Assert.IsType<SketchValue>(results[joined.Id]); // Kerf joins them: a sketch on two planes
        var error = Assert.IsType<ErrorValue>(results[revolve.Id]);
        Assert.Equal(BuiltIn.NoSketchPlane, error.Code);
        Assert.Contains("has no plane of its own to take it from: it is made of sketches on different planes, so it lies on no one plane.", error.Message, StringComparison.Ordinal);
        Assert.Equal("A revolution turns a sketch that lies on one plane: combine only sketches drawn on the same plane, or revolve each sketch on its own.", error.Try);

        // Followed: each revolved on its own turns about its own vertical.
        var (first, second) = (Revolve(Ref(low)), Revolve(Ref(high)));
        var each = await Results(Linked(low, high, first, second));
        Assert.Equal(Ring, Assert.IsType<PartValue>(each[first.Id]).Part.Volume, 6);
        Assert.IsType<PartValue>(each[second.Id]);
    }

    [Fact]
    public async Task Where_the_faces_lie_on_one_plane_after_all_the_advice_names_fixed_axes_that_work()
    {
        // Advice followed: given the axis the message names, the Revolve makes its ring.
        var sketch = Sketch(Square());
        var drawn = Assert.IsType<SketchValue>((await Results(Linked(sketch)))[sketch.Id]);
        var error = BuiltIn.NoPlaneOfItsOwn("Axis", "the sketch's vertical", "regions1", drawn with { Frame = null });
        Assert.Equal(BuiltIn.NoSketchPlane, error.Code);
        Assert.Equal("The Axis is the sketch's vertical, and regions1 has no plane of its own to take it from: it is made of curves or sketches whose own " +
                     "planes aren't kept, so which way is up in it isn't known.", error.Message);
        Assert.Equal("Choose a fixed Axis in the inspector: Y or X, which lie in the sketch's plane with the sketch to one side.", error.Try);
        var graph = Linked(sketch, Revolve(Ref(sketch), AxisOf("Y")));
        Assert.Equal(Ring, Assert.IsType<PartValue>((await Results(graph))[graph.Nodes[^1].Id]).Part.Volume, 6);
    }

    [Fact]
    public async Task A_fixed_axis_off_the_sketchs_plane_warns_and_the_sketchs_own_dont()
    {
        // On the wedge's ramp, Y is at a slant to the plane: the sketch is swept round a line outside it.
        var sketch = Sketch(Square()).WithArgument("plane", PlaneArgument("ramp"));
        var slanted = Revolve(Ref(sketch), AxisOf("Y"));
        var own = Revolve(Ref(sketch));
        var flat = Sketch(Square());
        var inPlane = Revolve(Ref(flat), AxisOf("Y"));
        var beside = Revolve(Ref(flat), Call("axis.through", ("axis", AxisOf("Y")), ("point", Vector(0, 0, 3))));
        var results = await Results(await Filled(Linked(Wedge, sketch, slanted, own, flat, inPlane, beside)));
        var warned = Assert.IsType<PartValue>(results[slanted.Id]);
        var notice = Assert.Single(warned.Warnings, w => w.Code == BuiltIn.AxisOffThePlane);
        Assert.Equal("The Axis, Y, doesn't lie in the sketch's plane, so the sketch is swept round a line outside it.", notice.Message);
        Assert.StartsWith("If that isn't meant, choose the sketch's vertical or the sketch's horizontal", notice.Try, StringComparison.Ordinal);
        Assert.DoesNotContain(Assert.IsType<PartValue>(results[own.Id]).Warnings, w => w.Code == BuiltIn.AxisOffThePlane);
        Assert.DoesNotContain(Assert.IsType<PartValue>(results[inPlane.Id]).Warnings, w => w.Code == BuiltIn.AxisOffThePlane);
        Assert.Contains(Assert.IsType<PartValue>(results[beside.Id]).Warnings, w => w.Code == BuiltIn.AxisOffThePlane); // parallel, but off it
    }
}
