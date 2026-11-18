using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A sketch's drawing as nodes (docs/sketch-nodes.md, part 1): geometry and constraint nodes in its blocks, written as
/// the drawing's text and read back from it, solved as one, each node given its own part of the solution.
/// </summary>
public sealed class SketchNodeTests
{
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
        length left
        """;

    private static Node Width(double mm) => Node("value.number", ("value", Mm(mm))).Named("width");

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Results(params Node[] nodes) =>
        await new Evaluator().Evaluate(Graph.Of(nodes), TestContext.Current.CancellationToken);

    private static Node Geometry(Node sketch, string name) => sketch.Block(SketchNodes.Geometry)!.Nodes.Single(n => n.Name == name);

    [Fact]
    public void The_drawing_becomes_a_node_for_each_entity_and_constraint_and_is_written_back_the_same()
    {
        var sketch = SketchNodes.Create(Rectangle, Width(40));
        Assert.Equal(4, sketch.Block(SketchNodes.Geometry)!.Nodes.Count);
        Assert.Equal(11, sketch.Block(SketchNodes.Constraints)!.Nodes.Count);
        Assert.Equal("geometry.line", Geometry(sketch, "bottom").Operation);

        // A point of an entity is a path from its node; a dimension's value names the dimension node.
        var coincident = sketch.Block(SketchNodes.Constraints)!.Nodes[0];
        Assert.Equal(new PathReference(new NodeReference(Geometry(sketch, "bottom").Id), Schematiq.Collections.SchematiqList.Create<PathStep>(new PropertyStep("end"))),
            coincident.Arguments["a"]);
        var length = sketch.Block(SketchNodes.Constraints)!.Nodes[^2];
        Assert.Equal(new NodeReference(sketch.Block(SketchNodes.Dimensions)!.Nodes[0].Id), length.Arguments["value"]);

        var lines = Rectangle.Split('\n').Select(l => l.Trim()).ToArray();
        Assert.Equal(lines, SketchNodes.Text(sketch).Text.Split('\n'));
    }

    [Fact]
    public void Edited_through_the_text_the_nodes_it_still_has_keep_their_ids()
    {
        var sketch = SketchNodes.Create(Rectangle, Width(40));
        var text = SketchNodes.Text(sketch).Text.Replace("line top (39, 19) (1, 21)", "line top (40, 20) (0, 20)", StringComparison.Ordinal)
            .Replace("horizontal top\n", "", StringComparison.Ordinal);
        var (edited, problem) = SketchNodes.WithText(sketch, text);
        Assert.Null(problem);
        Assert.Equal(Geometry(sketch, "top").Id, Geometry(edited!, "top").Id); // moved, the same node
        Assert.Equal(sketch.Block(SketchNodes.Constraints)!.Nodes.Select(n => n.Id).Where((_, i) => i != 5),
            edited!.Block(SketchNodes.Constraints)!.Nodes.Select(n => n.Id)); // one gone, the rest kept
    }

    [Fact]
    public async Task Each_node_gets_its_part_of_the_one_solve()
    {
        var sketch = SketchNodes.Create(Rectangle, Width(40));
        var results = await Results(sketch);
        Assert.Equal(800, Assert.IsType<SketchValue>(results[sketch.Id]).Sketch.Area, 6);

        var bottom = Assert.IsType<ObjectValue>(results[Geometry(sketch, "bottom").Id]);
        Assert.Equal(new NumberValue(40, Dimension.Length), bottom.Properties["length"]);
        var end = Assert.IsType<VectorValue>(bottom.Properties["end"]);
        Assert.Equal(40, end.X, 9);
        Assert.Equal(0, end.Y, 9);
        var constraints = sketch.Block(SketchNodes.Constraints)!.Nodes;
        Assert.Equal(new BooleanValue(true), results[constraints[0].Id]); // coincident: holds
        Assert.Equal(20, Assert.IsType<NumberValue>(results[constraints[^1].Id]).Number, 9); // the driven length measures
    }

    [Fact]
    public async Task Constraints_that_conflict_are_each_their_own_nodes_error_and_the_rest_dont_run()
    {
        // A 40 mm bottom and a 50 mm top, both horizontal between verticals: they can't both hold.
        var sketch = SketchNodes.Create(Rectangle + "\nlength top = 50 mm", Width(40));
        var results = await Results(sketch);
        Assert.IsType<ErrorValue>(results[sketch.Id]);
        var constraints = sketch.Block(SketchNodes.Constraints)!.Nodes;
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(results[Geometry(sketch, "bottom").Id]).Code);
        Assert.Contains(constraints, c => results[c.Id] is ErrorValue { Code: not "swarf.not-run" });
    }

    [Fact]
    public async Task A_node_that_cant_be_written_is_named_as_the_sketchs_error_and_is_red_itself()
    {
        var sketch = SketchNodes.Create(Rectangle, Width(40));
        var line = Geometry(sketch, "top");
        var geometry = sketch.Block(SketchNodes.Geometry)!.Nodes;
        var broken = sketch.WithBlock(SketchNodes.Geometry, geometry.SetItem(geometry.ToList().IndexOf(line), line.WithArgument("end", new Literal(new NumberValue(3, Dimension.Length)))));
        var results = await Results(broken);
        Assert.StartsWith("top: End must be a point", Assert.IsType<ErrorValue>(results[sketch.Id]).Message);
        Assert.Equal("swarf.drawing", Assert.IsType<ErrorValue>(results[line.Id]).Code);
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(results[Geometry(sketch, "bottom").Id]).Code);
    }
}
