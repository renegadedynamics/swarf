using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Schematiq.Collections;
using Xunit;
using static Kerf.Swarf.Core.Tests.S;

namespace Kerf.Swarf.Core.Tests;

/// <summary>
/// A sketch's drawing as nodes (docs/sketch-nodes.md): its geometry, constraints and dimensions in one block with any
/// numbers, written as the drawing's text and read back from it, solved as one, each node given its own part of the
/// solution; its named dimensions its sizes, used by name inside it and with a dot from outside.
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
        await new Evaluator().Evaluate(Linked(nodes), TestContext.Current.CancellationToken);

    private static Node Named(Node sketch, string name) => SketchNodes.NodesOf(sketch).Single(n => n.Name == name);

    private static List<Node> Constraints(Node sketch) => [.. SketchNodes.NodesOf(sketch).Where(SketchNodes.IsConstraint)];

    [Fact]
    public void The_drawing_becomes_a_node_for_each_entity_and_constraint_and_is_written_back_the_same()
    {
        var sketch = SketchNodes.Create(Rectangle, Width(40));
        var nodes = SketchNodes.NodesOf(sketch);
        Assert.Equal("width", nodes[0].Name); // the number first, then the drawing in its order
        Assert.Equal(4, nodes.Count(SketchNodes.IsGeometry));
        Assert.Equal(11, Constraints(sketch).Count);
        Assert.Equal("geometry.line", Named(sketch, "bottom").Operation);

        // A point of an entity is a path from its node; a dimension's value names the number.
        Assert.Equal(new PathReference(new NodeReference(Named(sketch, "bottom").Id), SchematiqList.Create<PathStep>(new NameStep("end"))),
            Constraints(sketch)[0].Arguments["a"]);
        Assert.Equal(new NodeReference(nodes[0].Id), Constraints(sketch)[^2].Arguments["value"]);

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
        Assert.Equal(Named(sketch, "top").Id, Named(edited!, "top").Id); // moved, the same node
        Assert.Equal(Constraints(sketch).Select(n => n.Id).Where((_, i) => i != 5), Constraints(edited!).Select(n => n.Id)); // one gone
    }

    [Fact]
    public async Task Each_node_gets_its_part_of_the_one_solve()
    {
        var sketch = SketchNodes.Create(Rectangle, Width(40));
        var results = await Results(sketch);
        Assert.Equal(800, Assert.IsType<SketchValue>(results[sketch.Id]).Sketch.Area, 6);

        var bottom = Assert.IsType<GroupValue>(results[Named(sketch, "bottom").Id]);
        Assert.Equal(new NumberValue(40, Dimension.Length), bottom.Named["length"]);
        var end = Assert.IsType<VectorValue>(bottom.Named["end"]);
        Assert.Equal(40, end.X, 9);
        Assert.Equal(0, end.Y, 9);
        Assert.False(bottom.Named.ContainsKey("free"));
        Assert.Equal(new BooleanValue(true), results[Constraints(sketch)[0].Id]); // coincident: holds
        Assert.Equal(20, Assert.IsType<NumberValue>(results[Constraints(sketch)[^1].Id]).Number, 9); // the driven length measures
    }

    [Fact]
    public async Task An_arcs_arc_angle_is_a_dimension_and_its_angle_a_named_value()
    {
        // Arc angle, not Sweep, which is the feature (D14 of docs/format-4.md): in the drawing, the node and the result.
        var sketch = SketchNodes.Create("""
            arc bend (0, 0) (10, 0) (0, 10)
            fix bend.center
            fix bend.start
            radius bend = 10 mm
            arc-angle bend = 120°
            """);
        Assert.Equal("dimension.arc-angle", SketchNodes.NodesOf(sketch)[^1].Operation);
        var results = await Results(sketch);
        Assert.Equal(120, Assert.IsType<NumberValue>(Assert.IsType<GroupValue>(results[Named(sketch, "bend").Id]).Named["angle"]).Number, 6);
    }

    [Fact]
    public async Task What_is_free_is_said_on_the_geometry_itself()
    {
        // Without its fix (a blank line left; Windows checks this file out with \r\n, so no newline is matched).
        var sketch = SketchNodes.Create(Rectangle.Replace("fix bottom.start", "", StringComparison.Ordinal), Width(40));
        var results = await Results(sketch);
        Assert.Contains("x", Assert.IsType<TextValue>(Assert.IsType<GroupValue>(results[Named(sketch, "bottom").Id]).Named["free"]).Text);
    }

    [Fact]
    public async Task A_named_dimension_is_a_size_used_by_name_inside_and_reached_with_a_dot_from_outside()
    {
        // width names the bottom's length; the top uses it; nodes after the sketch reach it, and the bottom's length.
        var sketch = SketchNodes.Create(Rectangle.Replace("length bottom = width", "width: length bottom = 40 mm", StringComparison.Ordinal) +
                                        "\nlength top = width").Named("base");
        Assert.Equal(new NodeReference(Named(sketch, "width").Id), Constraints(sketch)[^1].Arguments["value"]);
        var fromOutside = Node("value.number", ("value", new PathReference(new NodeReference(sketch.Id), SchematiqList.Create<PathStep>(new NameStep("width")))));
        var length = Node("value.number", ("value", new PathReference(new NodeReference(sketch.Id),
            SchematiqList.Create<PathStep>(new NameStep("bottom"), new NameStep("length")))));
        var results = await Results(sketch, fromOutside, length);
        Assert.Equal(800, Assert.IsType<SketchValue>(results[sketch.Id]).Sketch.Area, 6);
        Assert.Equal(40, Assert.IsType<NumberValue>(results[fromOutside.Id]).Number, 9);
        Assert.Equal(40, Assert.IsType<NumberValue>(results[length.Id]).Number, 9);
    }

    [Fact]
    public async Task A_dimension_can_take_its_value_from_a_node_above_the_sketch()
    {
        var inputs = Node(Operations.Flow.Group).Named("inputs").WithBlocks(Block.Of("nodes", Width(50)));
        var sketch = SketchNodes.Create(Rectangle.Replace("length bottom = width", "length bottom = 10 mm", StringComparison.Ordinal));
        var dimension = Constraints(sketch)[^2];
        sketch = SketchNodes.With(sketch, dimension.Id, n => n.WithArgument("value",
            new PathReference(new NodeReference(inputs.Id), SchematiqList.Create<PathStep>(new NameStep("width")))));
        var results = await Results(inputs, sketch);
        Assert.Equal(1000, Assert.IsType<SketchValue>(results[sketch.Id]).Sketch.Area, 6);
        Assert.Equal(50, Assert.IsType<NumberValue>(results[dimension.Id]).Number, 9);
    }

    [Fact]
    public async Task A_value_worked_out_from_the_sketchs_own_solve_cant_size_it()
    {
        // half is the bottom's solved length halved, and the right's length would be half: the solve would need itself.
        var sketch = SketchNodes.Create(Rectangle.Replace("length bottom = width", "length bottom = 40 mm", StringComparison.Ordinal));
        var half = Calc(new PathReference(new NodeReference(Named(sketch, "bottom").Id), SchematiqList.Create<PathStep>(new NameStep("length"))),
            "÷", new Literal(new NumberValue(2, Dimension.None))).Named("half");
        sketch = sketch.WithBlocks(Block.Of(SketchNodes.Nodes, [.. SketchNodes.NodesOf(sketch), half]));
        var (looped, problem) = SketchNodes.Add(sketch, ["length right = half"]);
        Assert.Null(problem);
        var results = await Results(looped!);
        var right = Constraints(looped!)[^1];
        Assert.Contains("depend on itself", Assert.IsType<ErrorValue>(results[right.Id]).Message);
        Assert.IsType<ErrorValue>(results[looped!.Id]);
    }

    [Fact]
    public async Task A_driven_dimension_cant_size_another_saying_so()
    {
        var sketch = SketchNodes.Create(Rectangle.Replace("length left", "measured: length left", StringComparison.Ordinal) + "\nlength top = measured", Width(40));
        var results = await Results(sketch);
        Assert.Contains("driven", Assert.IsType<ErrorValue>(results[Constraints(sketch)[^1].Id]).Message);
    }

    [Fact]
    public async Task Constraints_that_conflict_are_each_their_own_nodes_error_and_the_rest_dont_run()
    {
        // A 40 mm bottom and a 50 mm top, both horizontal between verticals: they can't both hold.
        var sketch = SketchNodes.Create(Rectangle + "\nlength top = 50 mm", Width(40));
        var results = await Results(sketch);
        Assert.IsType<ErrorValue>(results[sketch.Id]);
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(results[Named(sketch, "bottom").Id]).Code);
        Assert.Contains(Constraints(sketch), c => results[c.Id] is ErrorValue { Code: not "swarf.not-run" });
    }

    [Fact]
    public async Task A_node_that_cant_be_written_is_named_as_the_sketchs_error_and_is_red_itself()
    {
        var sketch = SketchNodes.Create(Rectangle, Width(40));
        var top = Named(sketch, "top");
        var broken = SketchNodes.With(sketch, top.Id, n => n.WithArgument("end", new Literal(new NumberValue(3, Dimension.Length))));
        var results = await Results(broken);
        Assert.StartsWith("top: End must be a point", Assert.IsType<ErrorValue>(results[sketch.Id]).Message);
        Assert.Equal("swarf.drawing", Assert.IsType<ErrorValue>(results[top.Id]).Code);
        Assert.Equal("swarf.not-run", Assert.IsType<ErrorValue>(results[Named(sketch, "bottom").Id]).Code);
    }

    [Fact]
    public void Dimensions_left_without_their_values_are_each_named_the_first_four_then_how_many_more()
    {
        // Six dimensions' values gone: four named, then how many more; two causes, each beside its dimension.
        var sketch = SketchNodes.Create(string.Concat("abcdef".Select((c, i) => $"line {c} (0, {i * 5}) (10, {i * 5})\n")) +
                                        string.Concat("abcdef".Select(c => $"length {c} = 10 mm\n")));
        Node Without(int keep, Func<int, Missing> gone)
        {
            var nodes = SketchNodes.NodesOf(sketch).ToList();
            var dimensions = nodes.Where(n => n.Operation == "dimension.length").ToList();
            for (var k = keep; k < dimensions.Count; k++)
            {
                nodes[nodes.IndexOf(dimensions[k])] = dimensions[k].WithArgument("value", gone(k));
            }

            return sketch.WithBlocks(Block.Of(SketchNodes.Nodes, [.. nodes]));
        }

        Assert.Equal("6 dimensions' values are missing: the length of a, the length of b, the length of c, the length of d and 2 more, as width was deleted. " +
                     "Give each a value, or undo the delete.",
            SketchNodes.Text(Without(0, _ => new Missing("width", "width"))).Problem);
        Assert.Equal("2 dimensions' values are missing: the length of e (width was deleted) and the length of f (size can't be seen where this was pasted). " +
                     "Give each a value, or undo the delete and the paste.",
            SketchNodes.Text(Without(4, k => k == 4 ? new Missing("width", "width") : new Missing("size", "size", Missing.NotWherePasted))).Problem);
        Assert.Equal("The length of f's value is missing: width was deleted. Give it a value, or undo the delete.",
            SketchNodes.Text(Without(5, _ => new Missing("width", "width"))).Problem);
    }
}
