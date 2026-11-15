using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sheets;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Modeling.Operations;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>Selectors from picks (C14): suggestions that select exactly the picks, similar picks, fingerprints, and
/// the steps' text.</summary>
public sealed class SelectionTests
{
    private static readonly Part Box = new Box(30, 20, 10);

    private static int[] Where(Part part, SelectorOf of, string steps) => SelectorSearch.Selected(part, of, SelectorSteps.Parse(steps));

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
    public void Steps_are_Kerfs_own_and_write_the_same_CSharp()
    {
        var steps = SelectorSteps.Parse(".ParallelTo(Axis.Z).GroupBy(Axis.X).First()");
        Assert.Equal([new Selector.ParallelTo(Axis.Z), new Selector.GroupByAxis(Axis.X, 0)], steps.Steps);
        Assert.Equal("box.Edges().ParallelTo(Axis.Z).GroupBy(Axis.X).First()", steps.CSharp("box", SelectorOf.Edges));
        Assert.Equal("box.Faces().Where((_, i) => i is 2 or 5).ToShapeList()", SelectorSteps.Numbered([5, 2]).CSharp("box", SelectorOf.Faces));
    }

    [Fact]
    public void The_top_edges_suggest_grouping_along_Z_first()
    {
        var top = Where(Box, SelectorOf.Edges, ".GroupBy(Axis.Z).Last()");
        Assert.Equal(4, top.Length);
        var suggestions = SelectorSearch.Suggest(Box, SelectorOf.Edges, top);
        Assert.Equal(".GroupBy(Axis.Z).Last()", suggestions[0].ToString());
        Assert.All(suggestions, s => Assert.Equal(top, SelectorSearch.Selected(Box, SelectorOf.Edges, s))); // every one proved
    }

    [Fact]
    public void One_edge_needs_more_steps_and_every_suggestion_selects_it_alone()
    {
        var one = Where(Box, SelectorOf.Edges, ".ParallelTo(Axis.Z).GroupBy(Axis.X).Last().GroupBy(Axis.Y).First()");
        var suggestions = SelectorSearch.Suggest(Box, SelectorOf.Edges, one);
        Assert.NotEmpty(suggestions);
        Assert.All(suggestions, s => Assert.Equal(one, SelectorSearch.Selected(Box, SelectorOf.Edges, s)));
        Assert.True(suggestions[0].Steps.Count <= suggestions[^1].Steps.Count); // fewest steps first
    }

    [Fact]
    public void Several_faces_of_a_real_part_are_found_together()
    {
        // The bore and the boss's outer wall of a plate with a bored boss: the two cylinders.
        Part plate = new Box(80, 50, 8);
        var body = plate.Add(new Location(new Kerf.Geometry.Point3D(0, 0, 7)) * new Cylinder(13, 14)).Value.Subtract(new Cylinder(7, 60)).Value;
        var cylinders = Where(body, SelectorOf.Faces, ".Where(GeomType.Cylinder)");
        Assert.Equal(2, cylinders.Length);
        var suggestions = SelectorSearch.Suggest(body, SelectorOf.Faces, cylinders);
        Assert.Equal(".Where(GeomType.Cylinder)", suggestions[0].ToString());
    }

    [Fact]
    public void Similar_edges_are_those_in_the_same_direction_or_of_the_same_radius()
    {
        var vertical = Where(Box, SelectorOf.Edges, ".ParallelTo(Axis.Z)");
        Assert.Equal(vertical, SelectorSearch.Similar(Box, SelectorOf.Edges, [vertical[0]]));

        Part bored = Box.Subtract(new Cylinder(3, 20)).Value;
        var circles = Where(bored, SelectorOf.Edges, ".Where(GeomType.Circle)");
        Assert.Equal(circles, SelectorSearch.Similar(bored, SelectorOf.Edges, [circles[0]]));
    }

    [Fact]
    public void Similar_faces_face_the_same_way_either_side()
    {
        var top = Where(Box, SelectorOf.Faces, ".GroupBy(Axis.Z).Last()");
        Assert.Equal(Where(Box, SelectorOf.Faces, ".ParallelTo(Axis.Z)"), SelectorSearch.Similar(Box, SelectorOf.Faces, top));
    }

    [Fact]
    public void A_fingerprint_reads_back_and_notices_a_different_selection_but_not_a_moved_one()
    {
        var top = SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");
        var then = Fingerprint.Of(top.Edges(Box));
        Assert.Equal(then, Fingerprint.Parse(then.ToString()));
        Assert.Equal("n=4;t=Line;c=0,0,5;s=30,20,0", then.ToString());

        // The box made taller: the same top edges, higher up. No warning.
        Assert.Null(then.Differences(Fingerprint.Of(top.Edges(new Box(30, 20, 30))), "edges"));

        // Filleted vertical edges: the top group now has arcs as well. A warning, saying what changed.
        Part rounded = Fillet(Box, Box.Edges().ParallelTo(Axis.Z), 3).Value;
        var difference = then.Differences(Fingerprint.Of(top.Edges(rounded)), "edges");
        Assert.Contains("8 edges instead of 4", difference);
        Assert.Contains("circle and line instead of line", difference);
    }

    [Fact]
    public async Task A_selector_whose_selection_changes_a_lot_warns_on_its_row()
    {
        var then = Fingerprint.Of(SelectorSteps.Parse(".GroupBy(Axis.Z).Last()").Edges(Box)).ToString();
        var box = Row("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        var round = Row("op.fillet", ("shape", Up), ("edges", Call("select.edges", ("shape", Up), ("steps", Steps(".ParallelTo(Axis.Z)")))), ("radius", Mm(3)));
        var top = Row("select.edges", ("shape", Up), ("steps", Steps(".GroupBy(Axis.Z).Last()")), ("fingerprint", new Literal(new TextValue(then))));
        var results = await new Evaluator().Evaluate(Sheet.Of(box, round, top), TestContext.Current.CancellationToken);
        var edges = Assert.IsType<EdgesValue>(results[top.Id]);
        Assert.Equal(8, edges.Edges.Count);
        Assert.Contains("unlike when it was made", Assert.Single(edges.Warnings));
        Assert.Empty(Assert.IsType<PartValue>(results[round.Id]).Warnings); // warnings aren't passed on
    }

    [Fact]
    public async Task An_inline_selectors_warnings_show_on_the_row_it_is_written_in()
    {
        var box = Row("part.box", ("length", Mm(30)), ("width", Mm(20)), ("height", Mm(10)));
        var chamfer = Row("op.chamfer", ("shape", Up), ("edges", Call("select.edges", ("shape", Up), ("steps", Steps(".Numbered(0)")))), ("length", Mm(1)));
        var results = await new Evaluator().Evaluate(Sheet.Of(box, chamfer), TestContext.Current.CancellationToken);
        Assert.StartsWith("Edges: Picked by number", Assert.Single(Assert.IsType<PartValue>(results[chamfer.Id]).Warnings));
    }

    [Fact]
    public void A_version_1_selector_is_upgraded_to_the_same_steps()
    {
        var v1 = Sheets.Row.Create("select.faces", 1, ("shape", Up), ("type", Choice("plane")), ("parallel", Choice("Z")), ("group", Choice("Z")), ("pick", Choice("first")));
        var upgraded = Migrations.Upgrade(v1);
        Assert.Equal(2, upgraded.Version);
        Assert.Equal(new Literal(new TextValue(".Where(GeomType.Plane).ParallelTo(Axis.Z).GroupBy(Axis.Z).First()")), upgraded.Arguments["steps"]);
        Assert.Equal(["shape", "steps"], upgraded.Arguments.Keys.Order());

        var fillet = Sheets.Row.Create("op.fillet", 1, ("edges", new Call("select.edges", 1, Sheets.Row.Args(("shape", Up), ("parallel", Choice("X"))))));
        var inline = Assert.IsType<Call>(Migrations.Upgrade(fillet).Arguments["edges"]);
        Assert.Equal((2, new Literal(new TextValue(".ParallelTo(Axis.X)"))), (inline.Version, inline.Arguments["steps"]));
    }
}
