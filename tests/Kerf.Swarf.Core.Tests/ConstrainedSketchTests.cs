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
/// The sketch node (C20, docs/constrained-sketches.md part 1): a drawing solved by Kerf.Sketching with its
/// dimension nodes, giving the faces its curves enclose; the classic sketches checked against geometry worked by hand,
/// and every way it can be wrong said loudly.
/// </summary>
public sealed class ConstrainedSketchTests
{
    private static Literal Text(string t) => new(new TextValue(t));

    /// <summary>A sketch node with its drawing and dimension nodes (name, value).</summary>
    private static Node Sketch(string drawing, params (string Name, Argument Value)[] dimensions) =>
        Core.Sketching.SketchNodes.Create(drawing, [.. dimensions.Select(d => Node("value.number", ("value", d.Value)).Named(d.Name))]);

    private static async Task<Value> Last(params Node[] nodes)
    {
        var results = await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);
        return results[nodes[^1].Id];
    }

    private static Kerf.Modeling.Sketch SketchOf(Value v) => v is SketchValue s ? s.Sketch : throw new Xunit.Sdk.XunitException($"Not a sketch: {v}");

    private const string Rectangle = """
        line bottom (0, 0) (38, 1)
        line right (38, 1) (39, 19)
        line top (39, 19) (1, 21)
        line left (1, 21) (0, 0)
        coincident bottom.end right.start
        coincident right.end top.start
        coincident top.end left.start
        coincident left.end bottom.start
        horizontal bottom
        horizontal top
        vertical left
        vertical right
        fix bottom.start
        length bottom = width
        length left = height
        """;

    public const string Slot = """
        line top (0, 8) (50, 8)
        arc right (50, 0) (50, -8) (50, 8)
        line bottom (50, -8) (0, -8)
        arc left (0, 0) (0, 8) (0, -8)
        coincident top.end right.end
        coincident right.start bottom.start
        coincident bottom.end left.end
        coincident left.start top.start
        tangent top right
        tangent bottom right
        tangent bottom left
        tangent top left
        horizontal top
        equal left right
        fix left.center
        distance left.center right.center = centres
        radius left = radius
        """;

    [Fact]
    public async Task A_new_nodes_rectangle_is_40_by_20_and_finished()
    {
        var value = await Last(Core.Sketching.SketchNodes.Create(Core.Sketching.Drawing.Rectangle));
        Assert.Equal(800, SketchOf(value).Area, 9);
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public async Task A_rectangle_drawn_roughly_takes_its_sizes_from_its_dimension_nodes_which_can_refer_to_nodes_above()
    {
        var width = Node("value.number", ("value", Mm(50))).Named("plate width");
        var value = await Last(width, Sketch(Rectangle, ("width", Ref(width)), ("height", Mm(30))));
        Assert.Equal(1500, SketchOf(value).Area, 9);
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public async Task A_slot_two_lines_and_two_tangent_arcs()
    {
        var value = await Last(Sketch(Slot, ("centres", Mm(52)), ("radius", Mm(7))));
        Assert.Equal(52 * 14 + Math.PI * 49, SketchOf(value).Area, 9);
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public async Task An_L_bracket_profile()
    {
        const string drawing = """
            line a (0, 0) (40, 0)
            line b (40, 0) (40, 5)
            line c (40, 5) (5, 5)
            line d (5, 5) (5, 30)
            line e (5, 30) (0, 30)
            line f (0, 30) (0, 0)
            coincident a.end b.start
            coincident b.end c.start
            coincident c.end d.start
            coincident d.end e.start
            coincident e.end f.start
            coincident f.end a.start
            horizontal a
            vertical b
            horizontal c
            vertical d
            horizontal e
            vertical f
            fix a.start
            length a = 40 mm
            length f = 30 mm
            length b = thickness
            length e = thickness
            """;
        var value = await Last(Sketch(drawing, ("thickness", Mm(6))));
        Assert.Equal(40 * 6 + 6 * 24, SketchOf(value).Area, 9);
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public async Task A_hexagon_from_one_radius_round_a_construction_circle()
    {
        const string drawing = """
            circle rim (0, 0) 9 construction
            line s1 (10, 0) (5, 8.7)
            line s2 (5, 8.7) (-5, 8.7)
            line s3 (-5, 8.7) (-10, 0)
            line s4 (-10, 0) (-5, -8.7)
            line s5 (-5, -8.7) (5, -8.7)
            line s6 (5, -8.7) (10, 0)
            coincident s1.end s2.start
            coincident s2.end s3.start
            coincident s3.end s4.start
            coincident s4.end s5.start
            coincident s5.end s6.start
            coincident s6.end s1.start
            on s1.start rim
            on s2.start rim
            on s3.start rim
            on s4.start rim
            on s5.start rim
            on s6.start rim
            equal s1 s2
            equal s1 s3
            equal s1 s4
            equal s1 s5
            equal s1 s6
            horizontal s2
            fix rim.center
            radius rim = 10 mm
            """;
        var value = await Last(Sketch(drawing));
        // The construction circle isn't a face: only the hexagon, 3√3/2 r².
        Assert.Equal(3 * Math.Sqrt(3) / 2 * 100, SketchOf(value).Area, 9);
        Assert.Single(SketchOf(value).Faces());
        Assert.Empty(value.Warnings);
    }

    [Fact]
    public async Task A_sketch_that_isnt_finished_says_what_is_free()
    {
        // The slot without equal radii: the right arc's size is free (my mistake in the first trial, shown now).
        // By line, not by "…\n": checked out on Windows the text's lines end in "\r\n", and the equal stayed (it passed
        // only because the preview over-counted the slot's freedoms, which Kerf 0.8.0 fixed).
        var unfinished = string.Join('\n', Slot.Split('\n').Where(line => line.Trim() != "equal left right"));
        Assert.DoesNotContain("equal", unfinished, StringComparison.Ordinal);
        var value = await Last(Sketch(unfinished, ("centres", Mm(52)), ("radius", Mm(7))));
        var warning = Assert.Single(value.Warnings).Message;
        Assert.StartsWith("Not fully constrained: 1 degree of freedom left. Free: ", warning);
        Assert.Contains("right (", warning);
    }

    [Fact]
    public async Task Conflicting_constraints_are_the_nodes_error_naming_them()
    {
        var value = await Last(Sketch(Rectangle + "\nangle bottom left = 80°", ("width", Mm(40)), ("height", Mm(20))));
        var error = Assert.IsType<ErrorValue>(value);
        Assert.Equal("sketching.conflicting", error.Code);
        // Swarf's words name the constraints in conflict, which are the places; Kerf's are the detail (D17).
        Assert.StartsWith("The sketch's constraints can't all hold", error.Message);
        Assert.Contains("angle1", error.Message);
        Assert.Contains(error.Where, p => p.Description == "angle1");
        Assert.Contains("'angle1'", error.Detail);
    }

    [Fact]
    public async Task A_redundant_constraint_is_a_warning_naming_it()
    {
        var value = await Last(Sketch(Rectangle + "\nhorizontal left.end bottom.end", ("width", Mm(40)), ("height", Mm(20))));
        Assert.Contains(value.Warnings, w => w.Code == "sketching.redundant" && w.Where.Any(p => p.Description == "horizontal3") &&
                                             w.Detail!.Contains("'horizontal3' is redundant", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("hyperbola h (0, 0) (1, 1)", "Line 1: \"hyperbola\" isn't part of a sketch.")]
    [InlineData("line l (0, 0)", "Line 1: line takes 2 values after its id, as in: line bottom (0, 0) (40, 0).")]
    [InlineData("line l (0, 0) (40, x)", "Line 1: \"(40, x)\" isn't a point")]
    [InlineData("line l (0, 0) (40, 0)\nlength l = depth", "Line 2: there's no number called depth that the sketch can see")]
    [InlineData("line l (0, 0) (40, 0)\nangle l l = 40 mm", "Line 2: angle needs an angle, and 40 mm is a length.")]
    [InlineData("line l (0, 0) (40, 0)\nhorizontal m", "Line 2: there's no point, line, circle, arc, ellipse or spline called m above it.")]
    [InlineData("line l (0, 0) (40, 0) construction", "The sketch has no lines, circles, arcs, ellipses or splines that aren't construction")]
    public async Task A_drawing_that_cant_be_built_says_where_and_why(string drawing, string expected)
    {
        // Refused as it's read into nodes, or else when the nodes are worked out, the node at fault named.
        var empty = Node("sketch.drawn").WithBlocks(Block.Of("nodes"));
        var (sketch, problem) = Core.Sketching.SketchNodes.WithText(empty, drawing);
        var message = problem ?? Assert.IsType<ErrorValue>(await Last(sketch!)).Message;
        Assert.Contains(expected, message);
    }

    [Fact]
    public async Task It_exports_as_the_same_calls_on_Kerfs_ConstrainedSketch_and_gives_the_graphs_result()
    {
        var radius = Node("value.number", ("value", Mm(7))).Named("end radius");
        var slot = Sketch(Slot, ("centres", Mm(52)), ("radius", Ref(radius))).Named("slot");
        var graph = Linked(radius, slot, Node("op.extrude", ("profile", Up), ("distance", Mm(4))));
        var expected = (PartValue)(await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id];
        var code = CSharpExport.Export(graph);
        Assert.Contains("using Kerf.Sketching;", code);
        Assert.Contains(".Distance(\"centres\", \"left.center\", \"right.center\", centres)", code);
        var part = Assert.IsAssignableFrom<Part>(ExportTests.Run(code));
        Assert.Equal(expected.Part.Volume, part.Volume);
    }

    [Fact]
    public async Task It_survives_the_file()
    {
        var graph = Linked(Sketch(Slot, ("centres", Mm(52)), ("radius", Mm(7))));
        var read = GraphFile.Read(GraphFile.Write(graph));
        var value = (await new Evaluator().Evaluate(read, TestContext.Current.CancellationToken))[read.Nodes[^1].Id];
        Assert.Equal(52 * 14 + Math.PI * 49, SketchOf(value).Area, 9);
    }
}
