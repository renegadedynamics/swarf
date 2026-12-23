using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Modeling.Operations;
using static Kerf.Swarf.Core.Tests.S;
using Kerf.Geometry;
using Kerf.Topology;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Selectors from picks (C14): suggestions that select exactly the picks, similar picks, what a selector remembers, and
/// the steps' text.</summary>
public sealed class SelectionTests
{
    private static readonly Part Box = new Box(30, 20, 10);

    private static int[] Where(Part part, Selects of, string steps) => SelectorSearch.Selected(part, of, SelectorSteps.Parse(steps));

    [Theory]
    [InlineData("")]
    [InlineData(".Where(GeomType.Line).ParallelTo(Axis.Z)")]
    [InlineData(".GroupBy(Axis.Z).Last().GroupBy(Axis.X)[1]")]
    [InlineData(".GroupBy(ShapeKey.Length)[^2]")]
    [InlineData(".Numbered(1, 4, 9)")]
    public void Steps_read_back_as_they_are_written(string text)
    {
        Assert.Equal(text, SelectorSteps.Parse(text).ToString());
    }

    [Fact]
    public void Steps_are_written_as_Kerf_writes_them()
    {
        Assert.Equal(".GroupBy(Axis.X).First().GroupBy(Axis.Y).Last()", SelectorSteps.Parse(" .GroupBy( Axis.X )[0] .GroupBy(Axis.Y)[^1]").ToString());
    }

    [Fact]
    public void Steps_are_Swarfs_own_data_and_write_Kerfs_CSharp()
    {
        // Stored as data (D5 of docs/format-4.md), each axis an argument; written for the export as Kerf's own text.
        var steps = SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).First()");
        Assert.Equal([new ParallelStep(SelectorStep.Axis("Z")), GroupStep.AlongAxis(SelectorStep.Axis("X"), 0)], steps.Steps);
        Assert.Equal("box.Edges().ParallelTo(Axis3D.ZAxis).GroupBy(Axis3D.XAxis).First()", steps.CSharp("box", Selects.Edges, _ => "?"));
        Assert.Equal("box.Faces().Where((_, i) => i is 2 or 5).ToShapeList()", SelectorSteps.Numbered([5, 2]).CSharp("box", Selects.Faces, _ => "?"));
    }

    [Fact]
    public void The_top_edges_suggest_grouping_along_Z_first()
    {
        var top = Where(Box, Selects.Edges, ".GroupBy(Axis.Z).Last()");
        Assert.Equal(4, top.Length);
        var suggestions = SelectorSearch.Suggest(Box, Selects.Edges, top);
        // Swarf's own rules first (D5): the top face's outer edges; then Kerf's, the top group along Z first.
        Assert.IsType<OfStep>(Assert.Single(suggestions[0].Steps));
        Assert.Equal(".GroupBy(Axis.Z).Last()", suggestions.First(s => s.Steps.All(step => step.IsKerfs)).ToString());
        Assert.All(suggestions, s => Assert.Equal(top, SelectorSearch.Selected(Box, Selects.Edges, s))); // every one proved
    }

    [Fact]
    public void One_edge_needs_more_steps_and_every_suggestion_selects_it_alone()
    {
        var one = Where(Box, Selects.Edges, ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).First()");
        var suggestions = SelectorSearch.Suggest(Box, Selects.Edges, one);
        Assert.NotEmpty(suggestions);
        Assert.All(suggestions, s => Assert.Equal(one, SelectorSearch.Selected(Box, Selects.Edges, s)));
        var kerfs = suggestions.Where(s => s.Steps.All(step => step.IsKerfs)).ToList();
        Assert.True(kerfs[0].Steps.Count <= kerfs[^1].Steps.Count); // Kerf's, fewest steps first
        Assert.IsType<NearStep>(Assert.Single(suggestions[^1].Steps)); // and the nearest its centre after them
    }

    [Fact]
    public void Several_faces_of_a_real_part_are_found_together()
    {
        // The bore and the boss's outer wall of a plate with a bored boss: the two cylinders.
        Part plate = new Box(80, 50, 8);
        var body = plate.Add(Placement.At(new Kerf.Geometry.Point3D(0, 0, 7)) * new Cylinder(13, 14)).Value.Subtract(new Cylinder(7, 60)).Value;
        var cylinders = Where(body, Selects.Faces, ".Where(GeomType.Cylinder)");
        Assert.Equal(2, cylinders.Length);
        var suggestions = SelectorSearch.Suggest(body, Selects.Faces, cylinders);
        Assert.Equal(".Where(GeomType.Cylinder)", suggestions[0].ToString());
    }

    [Fact]
    public void Similar_edges_are_those_in_the_same_direction_or_of_the_same_radius()
    {
        var vertical = Where(Box, Selects.Edges, ".ParallelTo(Axis.Z)");
        Assert.Equal(vertical, SelectorSearch.Similar(Box, Selects.Edges, [vertical[0]]));

        Part bored = Box.Subtract(new Cylinder(3, 20)).Value;
        var circles = Where(bored, Selects.Edges, ".Where(GeomType.Circle)");
        Assert.Equal(circles, SelectorSearch.Similar(bored, Selects.Edges, [circles[0]]));
    }

    [Fact]
    public void Similar_faces_face_the_same_way_either_side()
    {
        var top = Where(Box, Selects.Faces, ".GroupBy(Axis.Z).Last()");
        Assert.Equal(Where(Box, Selects.Faces, ".ParallelTo(Axis.Z)"), SelectorSearch.Similar(Box, Selects.Faces, top));
    }

    [Fact]
    public void What_a_selector_selected_reads_back_from_the_file_and_notices_a_different_selection_but_not_a_moved_one()
    {
        var top = SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        var then = Expectation.Of(top.Edges(Box), Box);
        Assert.Equal(4, then.Count);
        Assert.Equal(["line"], then.Types);
        Assert.Equal([0, 0, 5], then.Around.Centre);
        Assert.Equal([30, 20, 0], then.Around.Size);
        Assert.Null(then.FrameX); // only one flat face has a frame to remember

        // It is the selector's "expect" in the file, each part by name, and reads back the same.
        var json = GraphFile.Write(Linked(S.Box(30, 20, 10), Selecting("select.edges", Up, top.ToString(), then)));
        Assert.Contains("\"count\": 4", json);
        Assert.Contains("\"elements\"", json);
        Assert.Equal(then, Assert.IsType<Selector>(GraphFile.Read(json).Nodes[1].Arguments["select"]).Expect);

        // The box made taller: the same top edges, higher up. No warning. (Selected of the shape they are compared in, as a
        // selection always is: an edge of another shape lies on none of this one's faces.)
        Part taller = new Box(30, 20, 30);
        Assert.Null(then.Differences(Expectation.Of(top.Edges(taller), taller), "edges"));

        // Filleted vertical edges: the top group now has arcs as well. A warning, saying what changed.
        Part rounded = Fillet(Box, Box.Edges().ParallelTo(Axis3D.ZAxis), 3).Value;
        var difference = then.Differences(Expectation.Of(top.Edges(rounded), rounded), "edges");
        Assert.Contains("8 edges instead of 4", difference);
        Assert.Contains("circle and line instead of line", difference);
    }

    [Fact]
    public async Task A_selector_whose_selection_changes_a_lot_warns_on_its_node()
    {
        var then = Expectation.Of(SelectorSteps.Parse(".GroupBy(Axis.Z).Last()").Edges(Box), Box);
        var box = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        var round = Node("op.fillet", ("edges", Select("select.edges", Up, ".ParallelTo(Axis.Z)", Expected(Box, "select.edges", ".ParallelTo(Axis.Z)"))), ("radius", Mm(3)));
        var top = Selecting("select.edges", Up, ".GroupBy(Axis.Z).Last()", then);
        var results = await new Evaluator().Evaluate(Linked(box, round, top), TestContext.Current.CancellationToken);
        var edges = Assert.IsType<EdgesValue>(results[top.Id]);
        Assert.Equal(8, edges.Edges.Count);
        Assert.Contains("unlike when it was made", Assert.Single(edges.Warnings).Message);
        Assert.Empty(Assert.IsType<PartValue>(results[round.Id]).Warnings); // warnings aren't passed on
    }

    [Fact]
    public async Task An_inline_selectors_warnings_show_on_the_node_it_is_written_in()
    {
        var box = Node("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        var chamfer = Node("op.chamfer", ("edges", Select("select.edges", Up, ".Numbered(0)", Expected(Box, "select.edges", ".Numbered(0)"))), ("length", Mm(1)));
        var results = await new Evaluator().Evaluate(Linked(box, chamfer), TestContext.Current.CancellationToken);
        Assert.StartsWith("Edges: Picked by number", Assert.Single(Assert.IsType<PartValue>(results[chamfer.Id]).Warnings).Message);
    }
}
