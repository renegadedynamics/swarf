using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Export;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>What the view shows, and exporting writes, for a list or a group (C8, 0.2.0): a list all its items together,
/// a group its shape, its last node that makes one.</summary>
public sealed class GroupViewTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node Box(string name, double size) =>
        Node.Create("part.box", 1, ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);

    private static Node Cylinder(string name) => Node.Create("part.cylinder", 1, ("diameter", Mm(10)), ("height", Mm(10))).WithName(name);

    private static Node Number(string name) => Node.Create("value.number", 1, ("value", Mm(3))).WithName(name);

    private static Node Group(string name, params Node[] nodes) => Node.Create(Flow.Group, 1).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    private static Node List(string name, params Node[] nodes) => Node.Create(Flow.List, 1).WithName(name).WithBlocks(Block.Of("items", nodes));

    private static async Task<AppState> Evaluated(Graph graph, NodeId select)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return Commands.WithResults(AppState.Empty with { Graph = graph, Selected = select }, graph, results, evaluating: false);
    }

    [Fact]
    public async Task A_group_shows_its_last_shape_as_that_nodes_own()
    {
        var cylinder = Cylinder("pin");
        var group = Group("part", Box("body", 20), cylinder, Number("size")); // a number last: not a shape
        var s = await Evaluated(Graph.Of(group), group.Id);

        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.False(shown.IsWhole);
        Assert.Equal(cylinder.Id, shown.Node); // its own node, so picking on it works
        Assert.Contains("shows its last shape", shown.Note?.ToString());
    }

    [Fact]
    public async Task A_list_shows_all_its_items_and_a_group_in_it_by_its_shape()
    {
        var a = Box("a", 10);
        var lastOnly = Group("g1", Box("b", 12), Cylinder("c"));
        var other = Group("g2", Cylinder("e"), Box("d", 14));
        var list = List("parts", a, lastOnly, other);
        var s = await Evaluated(Graph.Of(list), list.Id);

        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.True(shown.IsWhole);
        var names = shown.Items.Select(i => s.Graph[i.Node!.Value].Name);
        Assert.Equal(["a", "c", "d"], names);
    }

    [Fact]
    public async Task A_group_with_no_shapes_shows_the_nearest_above_saying_why()
    {
        var plate = Box("plate", 30);
        var group = Group("sizes", Number("width"), Number("height"));
        var s = await Evaluated(Graph.Of(plate, group), group.Id);

        var shown = Assert.IsType<Shown>(Shown.For(s));
        Assert.Equal(plate.Id, shown.Node);
        Assert.Contains("not a shape", shown.Note?.ToString());
        Assert.Null(Shown.WholeOf(s, group.Id));
    }

    [Fact]
    public async Task Exporting_a_list_writes_its_shapes_together()
    {
        var list = List("parts", Box("a", 10), Box("b", 12));
        var s = await Evaluated(Graph.Of(list), list.Id);

        var whole = Assert.IsType<Shown>(Shown.WholeOf(s, list.Id));
        var file = ShapeExport.Write(whole.Shape, whole.Node, "the list", ShapeFormat.Stl, Kerf.Swarf.Core.Values.ExportSettings.Default, TestContext.Current.CancellationToken);
        Assert.Equal(list.Id, file.Node);
        Assert.True(file.Data.Length > 84); // a binary STL's header and count, and triangles after them

        // Two boxes' worth of triangles: 12 each.
        Assert.Equal(24u, BitConverter.ToUInt32(file.Data, 80));
    }

    [Fact]
    public async Task Sketches_shown_together_export_as_STEP_and_not_as_a_mesh()
    {
        var circle = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(10)).WithName("round");
        var square = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(8, 8)).WithName("square");
        var list = List("outlines", circle, square);
        var s = await Evaluated(Graph.Of(list), list.Id);

        var whole = Assert.IsType<Shown>(Shown.WholeOf(s, list.Id));
        Assert.IsType<Sketch>(whole.Shape);
        var problem = Assert.Throws<ShapeExportException>(() => ShapeExport.Write(whole.Shape, whole.Node, "The list", ShapeFormat.Stl, Kerf.Swarf.Core.Values.ExportSettings.Default, TestContext.Current.CancellationToken));
        Assert.Contains("STL mesh needs solids", problem.Message);
        Assert.NotEmpty(ShapeExport.Write(whole.Shape, whole.Node, "The list", ShapeFormat.Step, Kerf.Swarf.Core.Values.ExportSettings.Default, TestContext.Current.CancellationToken).Data);
    }
}
