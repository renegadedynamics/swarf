using Kerf.Sketching;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A sketch's own axes named by its constraints and dimensions (draft 37; C20): <c>x-axis</c> and <c>y-axis</c>, lines
/// through its origin that the solve never moves, named wherever a line can be, as <c>origin</c> is a point. In the file
/// they are F9b's <c>{"sketch": "x"}</c> and <c>{"sketch": "y"}</c>. Kerf takes them as they are: lines made reference
/// geometry, as a model edge's are.
/// </summary>
public sealed class SketchAxesTests
{
    private static Node Sketch(string drawing) => SketchNodes.Create(drawing);

    private static async Task<SketchValue> Solved(Node sketch)
    {
        var results = await new Evaluator().Evaluate(Graph.Of(sketch), TestContext.Current.CancellationToken);
        return Assert.IsType<SketchValue>(results[sketch.Id]);
    }

    private static VectorValue PointOf(SketchValue value, string entity, string part) =>
        Assert.IsType<VectorValue>(Assert.IsType<GroupValue>(value.Parts[entity]).Named[part]);

    [Fact]
    public async Task An_angle_from_the_x_axis_holds_a_line_and_the_y_axis_a_perpendicular()
    {
        var sketch = Sketch("line l (0, 0) (10, 5)\ncoincident l.start origin\nlength l = 10 mm\nangle x-axis l = 90°\n" +
                            "line m (3, 1) (9, 2)\nperpendicular y-axis m\nfix m.start\nlength m = 6 mm");
        var value = await Solved(sketch);
        Assert.Empty(value.Warnings);
        Assert.Equal(0, PointOf(value, "l", "end").X, 9);
        Assert.Equal(10, PointOf(value, "l", "end").Y, 9);
        Assert.Equal(PointOf(value, "m", "start").Y, PointOf(value, "m", "end").Y, 9); // square to Y: level

        // The text form names them so, and the file as F9b's frame, no node's id.
        Assert.Contains("angle x-axis l = 90°", SketchNodes.Text(sketch).Text, StringComparison.Ordinal);
        Assert.Contains("perpendicular y-axis m", SketchNodes.Text(sketch).Text, StringComparison.Ordinal);
        var angle = SketchNodes.NodesOf(sketch).Single(n => n.Operation == "dimension.angle");
        Assert.Same(SketchFrame.Horizontal, angle.Arguments["a"]);
        var written = GraphFile.Write(Graph.Of(sketch));
        Assert.Contains("\"sketch\": \"x\"", written, StringComparison.Ordinal);
        Assert.Contains("\"sketch\": \"y\"", written, StringComparison.Ordinal);
        Assert.Contains($"\"draft\": {GraphFile.Draft}", written, StringComparison.Ordinal);
        Assert.True(GraphFile.Draft >= 37);
        Assert.Equal(written, GraphFile.Write(GraphFile.Read(written)));
    }

    [Fact]
    public void Only_a_sketch_that_names_an_axis_is_given_it_and_never_as_a_line_of_its_own()
    {
        var (plain, _, _) = SketchInput.Of(Sketch("line l (0, 0) (10, 5)\nlength l = 10 mm"));
        Assert.DoesNotContain(plain!.Build(new Dictionary<string, Value>()).Sketch!.Entities, e => SketchNodes.IsAxis(e.Id));

        var (input, _, _) = SketchInput.Of(Sketch("line l (0, 0) (10, 5)\nangle x-axis l = 30°"));
        var built = input!.Build(new Dictionary<string, Value>()).Sketch!;
        var axis = Assert.IsType<SketchLine>(built.Entities.Single(e => e.Id == SketchNodes.XAxis));
        Assert.True(axis.IsReference);
        Assert.DoesNotContain(built.Entities, e => e.Id == SketchNodes.YAxis);
        Assert.DoesNotContain(SketchNodes.XAxis, input.Profile); // no part of the sketch's faces

        var solution = built.Solve().Value;
        Assert.DoesNotContain(SketchGeometry.Drawn(solution), e => SketchNodes.IsAxis(e.Id));
        Assert.Contains(solution.Entities, e => e.Id == SketchNodes.XAxis);
    }

    [Fact]
    public void The_exported_code_gives_the_solver_the_same_axis()
    {
        var (drawing, problem) = Core.Sketching.Drawing.Read("line l (0, 0) (10, 5)\nangle x-axis l = 30°");
        Assert.Null(problem);
        Assert.True(drawing!.UsesAxis(SketchNodes.XAxis));
        Assert.False(drawing.UsesAxis(SketchNodes.YAxis));
        Assert.Contains(".Line(\"x-axis\", new Point2D(0.0, 0.0), new Point2D(1.0, 0.0)).Reference(\"x-axis\")",
            drawing.CSharp(n => n, ""), StringComparison.Ordinal);
    }

    [Fact]
    public void An_axis_is_named_alone_and_nothing_of_the_makers_takes_its_name()
    {
        var empty = Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes));
        Assert.Contains("it has no start", SketchNodes.WithText(empty, "line l (0, 0) (10, 5)\ncoincident l.start x-axis.start").Problem, StringComparison.Ordinal);
        Assert.Contains("x-axis is the sketch's own axis", SketchNodes.WithText(empty, "line x-axis (0, 0) (10, 5)").Problem, StringComparison.Ordinal);

        // Made some other way than the text, a file's node named so is refused as it's read.
        var sketch = Sketch("point p (1, 1)\nfix p");
        var renamed = SketchNodes.With(sketch, SketchNodes.NodesOf(sketch)[0].Id, n => n.WithName("y-axis"));
        Assert.Contains("\"y-axis\" is the sketch's own Y axis", Assert.Throws<GraphFileException>(() => GraphFile.Write(Graph.Of(renamed))).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("point hole (5, 5)\nfix hole\npattern-line row of hole count 3 spacing 10 mm along x-axis", "can't be a pattern's direction yet")]
    [InlineData("point hole (5, 5)\nfix hole\npattern-circle ring of hole count 6 about y-axis", "can't be a pattern's centre yet")]
    public void A_pattern_says_the_sketchs_axes_cant_be_its_direction_yet(string text, string said)
    {
        var problem = SketchNodes.WithText(Node(Flow.Sketch).WithBlocks(Block.Of(SketchNodes.Nodes)), text).Problem;
        Assert.Contains(said, problem, StringComparison.Ordinal);
        Assert.Contains("the sketch's own", problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_warning_names_an_axis_in_words()
    {
        // Held symmetric about the Y axis, the line drawn wholly to one side flips across it: said so, in words.
        var value = await Solved(Sketch("line l (1, 1) (5, 3)\nsymmetric l.start l.end about y-axis"));
        Assert.Contains(value.Warnings, w => w.ToString()!.Contains("the sketch's Y axis", StringComparison.Ordinal));
        Assert.DoesNotContain(value.Warnings, w => w.ToString()!.Contains("y-axis", StringComparison.Ordinal));
    }

    [Fact]
    public void Outside_a_sketch_the_axis_is_still_only_an_operations()
    {
        // A node that takes no sketch can't name one (D10), as before.
        var box = Node("part.box", ("length", SketchFrame.Horizontal));
        Assert.Contains("only an axis of an operation that takes a sketch", Assert.Throws<GraphFileException>(() => GraphFile.Write(Graph.Of(box))).Message,
            StringComparison.Ordinal);
    }
}
