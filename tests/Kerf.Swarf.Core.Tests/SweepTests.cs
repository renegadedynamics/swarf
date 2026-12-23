using Kerf.Measurement;
using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Sweep (owner's order, 16 November 2026): a sketch along a path. A circle swept along a smooth path is a
/// pipe of its area times the path's length (Pappus), which checks the volumes by hand; then the profile's placing,
/// edges as a path, the loud cases and the export.</summary>
public sealed class SweepTests
{
    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Part PartOf(Value v) => v is PartValue p ? p.Part : throw new Xunit.Sdk.XunitException($"Not a solid: {v}");

    private static Node Circle(double radius) => Disc(radius);

    // A path: a sketch of one open line from the origin (docs/sketch-nodes.md, decision 2).
    private static Node LineNode(double x, double y) => Sketch($"line path (0, 0) ({x}, {y})\nfix path.start\nfix path.end");

    // Keeping facing Z (Kerf's Up frame, the old "Turn with the path" on a helix about Z) where asked; else not given.
    private static Node SweepNode(Node sketch, string profile = "at-start", bool facingZ = false, string corners = "round") =>
        facingZ
            ? Node("op.sweep", ("path", Up), ("sketch", Ref(sketch)), ("profile", Choice(profile)),
                ("up", new Literal(AxisValue.Named("Z")!)), ("corners", Choice(corners)), ("result", Choice("new")))
            : Node("op.sweep", ("path", Up), ("sketch", Ref(sketch)), ("profile", Choice(profile)), ("corners", Choice(corners)), ("result", Choice("new")));

    [Fact]
    public async Task A_circle_along_a_line_is_a_cylinder_lying_along_it()
    {
        // Drawn on XY, the circle is turned to face along the line: a cylinder along X, not a flat disc.
        var circle = Circle(2);
        var part = PartOf(await Last(circle, LineNode(30, 0), SweepNode(circle)));
        Assert.Equal(Math.PI * 4 * 30, part.Volume, 6);
        var bounds = part.Shape.Bounds().Value;
        Assert.Equal(30, bounds.Maximum.X - bounds.Minimum.X, 6);
        Assert.Equal(4, bounds.Maximum.Z - bounds.Minimum.Z, 6);
    }

    [Fact]
    public async Task Round_a_bend_it_is_its_area_times_the_paths_length()
    {
        // A 20 mm line, then a quarter circle of radius 10 (tangent, so no corner): 20 + 5π long.
        var circle = Circle(1);
        var bend = Sketch("""
            line straight (0, 0) (20, 0)
            arc round (20, 10) (20, 0) (30, 10)
            coincident straight.end round.start
            tangent straight round
            fix straight.start
            fix straight.end
            fix round.end
            """);
        Assert.Equal("sketch, 2 open curves", (await Last(bend)).Summary);
        var part = PartOf(await Last(circle, bend, SweepNode(circle)));
        Assert.Equal(Math.PI * (20 + 5 * Math.PI), part.Volume, 4);
        Assert.True(part.IsValid);
    }

    [Fact]
    public async Task Along_a_helix_it_is_a_spring()
    {
        var circle = Circle(1);
        var helix = Node("curve.helix", ("pitch", Mm(5)), ("height", Mm(20)), ("diameter", Mm(16)));
        foreach (var facingZ in new[] { false, true })
        {
            var part = PartOf(await Last(circle, helix, SweepNode(circle, facingZ: facingZ)));
            // Four turns of a helix of radius 8 and pitch 5, each √((16π)² + 5²) long.
            var length = 4 * Math.Sqrt(Math.Pow(16 * Math.PI, 2) + 25);
            Assert.Equal(Math.PI * length, part.Volume, 2);
            Assert.True(part.IsValid);
        }
    }

    [Fact]
    public async Task A_profile_already_placed_can_stay_where_it_is()
    {
        // On YZ the circle already faces along X; left there it sweeps the same cylinder. Moved again, it would too.
        var circle = Circle(2);
        var placed = Node("sketch.place", ("sketch", Ref(circle)), ("plane", PlaneOf("YZ")));
        var part = PartOf(await Last(circle, placed, LineNode(30, 0), SweepNode(placed, profile: "where-it-is")));
        Assert.Equal(Math.PI * 4 * 30, part.Volume, 6);

        // Left on XY, a circle can't sweep along a line in its own plane into a solid: the node says so, Kerf's words
        // as the detail.
        var flat = await Last(circle, LineNode(30, 0), SweepNode(circle, profile: "where-it-is"));
        Assert.Contains("edge-on", Assert.IsType<ErrorValue>(flat).Detail);
    }

    [Fact]
    public async Task Round_a_boxs_top_edges_it_is_a_frame()
    {
        // The top edges of a 20 mm box, picked: a closed square path 80 mm round, mitred at the corners, so a circle
        // swept round it is its area times 80 exactly.
        var box = Box(20, 20, 10);
        var top = Node("select.edges", ("select", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")));
        var circle = Circle(1);
        var part = PartOf(await Last(box, circle, top, SweepNode(circle, corners: "mitred")));
        Assert.Equal(Math.PI * 80, part.Volume, 4);

        // Its C# too, from the picked edges by name or picked in the Path itself: it cast them to curves, which failed as it ran.
        var code = CSharpExport.Export(Linked(box, circle, top, SweepNode(circle, corners: "mitred")));
        Assert.Equal(part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 9);
        var picked = SweepNode(circle, corners: "mitred").WithArgument("path", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()"));
        Assert.Equal(part.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(CSharpExport.Export(Linked(box, circle, picked)))).Volume, 9);
    }

    [Fact]
    public async Task A_path_in_separate_pieces_is_an_error()
    {
        var box = Box(20, 20, 10);
        var uprights = Node("select.edges", ("select", Select("select.edges", Ref(box), ".ParallelTo(Axis.Z)")));
        var circle = Circle(1);
        var value = await Last(box, circle, uprights, SweepNode(circle));
        Assert.Equal("The path must join end to end into one; it makes 4 separate pieces.", Assert.IsType<ErrorValue>(value).Message);
    }

    [Fact]
    public async Task A_transformed_corner_from_before_Kerf_0_12_is_an_error_not_another_corner()
    {
        // Kerf 0.12 dropped the transformed corner (it lost volume silently: half of it at a right angle). A file that still
        // asks for it isn't quietly given another way round the corner: the node says the choice isn't one it has.
        var box = Box(20, 20, 10);
        var top = Node("select.edges", ("select", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")));
        var circle = Circle(1);
        Assert.IsType<ErrorValue>(await Last(box, circle, top, SweepNode(circle, corners: "transformed")));
    }

    [Fact]
    public async Task Round_a_boxs_top_edges_with_its_corners_rounded_it_is_a_frame_round_at_the_corners()
    {
        // Round, the default: each corner turned about the line through it. The solid is valid, and within a twentieth of
        // the mitred frame's volume (the turned corners add a little outside each bend and overlap a little inside it).
        var box = Box(20, 20, 10);
        var top = Node("select.edges", ("select", Select("select.edges", Ref(box), ".GroupBy(Axis.Z).Last()")));
        var circle = Circle(1);
        var part = PartOf(await Last(box, circle, top, SweepNode(circle)));
        Assert.True(part.IsValid);
        Assert.InRange(part.Volume, Math.PI * 80 * 0.95, Math.PI * 80 * 1.05);
    }

    [Theory]
    [InlineData("at-start", false)]
    [InlineData("where-it-is", true)]
    public async Task It_exports_as_Kerfs_Sweep_and_gives_the_graphs_result(string profile, bool facingZ)
    {
        var circle = Circle(1);
        var placed = Node("sketch.place", ("sketch", Ref(circle)), ("plane", PlaneOf("XZ")));
        // Left where it is, the circle on XZ faces along Y, so its path runs along Y from the origin.
        var path = profile == "where-it-is" ? LineNode(0, 25) : Node("curve.helix", ("pitch", Mm(4)), ("height", Mm(12)), ("diameter", Mm(12)));
        var graph = Linked(circle, placed, path, SweepNode(profile == "where-it-is" ? placed : circle, profile, facingZ));
        var expected = PartOf((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]);
        var code = CSharpExport.Export(graph);
        Assert.Contains("Sweep(", code);
        Assert.Equal(expected.Volume, Assert.IsAssignableFrom<Part>(ExportTests.Run(code)).Volume, 9);
    }

    [Fact]
    public async Task Keep_facing_on_a_path_of_changing_slope_says_how_far_the_profile_tilts()
    {
        // An arc of radius 25 stood up on XZ, level where it starts and climbing at asin(15/25) = 36.9 degrees at its end.
        var circle = Circle(1);
        var climb = Sketch("arc climb (0, 25) (0, 0) (15, 5)\nfix climb.start\nfix climb.end");
        Node[] Nodes(bool facingZ) =>
            [circle, climb, Node("sketch.place", ("sketch", Ref(climb)), ("plane", PlaneOf("XZ"))), SweepNode(circle, facingZ: facingZ)];

        var facing = await Last(Nodes(true));
        PartOf(facing);
        var notice = Assert.Single(facing.Warnings, w => w.Code == "modeling.sweep-tilted");
        Assert.False(notice.Unexplained);
        Assert.Contains("tilted to the path, by as much as 36.9°", notice.Message, StringComparison.Ordinal);
        Assert.Contains("Leave Keep facing not given", notice.Try, StringComparison.Ordinal);

        Assert.DoesNotContain((await Last(Nodes(false))).Warnings, w => w.Code == "modeling.sweep-tilted");
    }
}
