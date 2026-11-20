using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Each tutorial in the guide (site/src/content/docs/tutorials), followed step by step with the commands a maker's
/// clicks and keys run, and every size, area and volume its page states checked against what comes out, so a change that
/// makes a tutorial untrue fails here. The pages round to the cubic millimetre, as the node's result shows it.
/// TutorialDefaultsTests checks the operands each Join and Cut is given along the way.
/// </summary>
public sealed class TutorialTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));

    // A node added after the selected one, as the palette adds it, with the sizes the tutorial types and its name.
    private static AppState Add(AppState s, string operation, string? name = null, params (string Name, Argument Value)[] sizes)
    {
        s = Commands.AddNode(s, Registry, operation);
        var id = s.Selected!.Value;
        s = sizes.Aggregate(s, (st, a) => Commands.SetArgument(st, id, a.Name, a.Value));
        return name is null ? s : Commands.Rename(s, id, name);
    }

    // A starter sketch from the palette, its named dimensions set as the page sets them, and named.
    private static AppState Starter(AppState s, string kind, string name, params (string Dimension, double Mm)[] sizes)
    {
        s = Commands.AddStarter(s, Registry, kind);
        var sketch = s.Selected!.Value;
        foreach (var (dimension, mm) in sizes)
        {
            var number = SketchNodes.NodesOf(s.Graph[sketch]).Single(n => n.Name == dimension);
            s = Commands.SetArgument(s, number.Id, "value", Mm(mm));
        }

        return Commands.Select(Commands.Rename(s, sketch, name), sketch);
    }

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Evaluate(Graph graph) =>
        await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);

    private static async Task<double> Volume(Graph graph, NodeId? node = null) =>
        Assert.IsType<PartValue>((await Evaluate(graph))[node ?? graph.Nodes[^1].Id]).Part.Volume;

    private static async Task<double> Area(Graph graph, NodeId? node = null) =>
        Assert.IsType<SketchValue>((await Evaluate(graph))[node ?? graph.Nodes[^1].Id]).Sketch.Area;

    private static async Task<IReadOnlyList<Notice>> Warnings(Graph graph, NodeId node) => (await Evaluate(graph))[node].Warnings;

    // ----- 1. A bracket

    [Fact]
    public async Task A_bracket_comes_to_the_volumes_its_page_states()
    {
        // Steps 1 to 3: "solid, 32,000 mm³".
        var s = Add(AppState.Empty, "part.box", "plate", ("length", Mm(80)), ("width", Mm(50)), ("height", Mm(8)));
        Assert.Equal(32_000, Math.Round(await Volume(s.Graph)));

        // Steps 4 to 7, the upright edges picked, Select similar, Fillet, radius 6: "31,753 mm³".
        s = Commands.AddForSelection(s, Registry, "op.fillet", SelectorOf.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), "", s.Graph.Nodes[0].Id);
        s = Commands.SetArgument(s, s.Selected!.Value, "radius", Mm(6));
        Assert.Equal(31_753, Math.Round(await Volume(s.Graph)));

        // Steps 8 to 10, the boss on the plate: "37,062 mm³".
        s = Add(s, "part.cylinder", "boss", ("radius", Mm(13)), ("height", Mm(14)));
        s = Add(s, "op.move", null, ("by", Literals.Vector(0, 0, 7)));
        s = Add(s, "op.join");
        Assert.Equal(37_062, Math.Round(await Volume(s.Graph)));

        // Steps 11 to 16: "The finished bracket is 32,311 mm³".
        s = Add(s, "part.cylinder", "bore", ("radius", Mm(7)), ("height", Mm(60)));
        s = Add(s, "op.cut");
        s = Add(s, "op.fillet", null, ("radius", Mm(1.5)));
        s = Add(s, "part.box", "slot", ("length", Mm(40)), ("width", Mm(6)), ("height", Mm(20)));
        s = Add(s, "op.move", null, ("by", Literals.Vector(0, -18, 0)));
        s = Add(s, "op.cut", "bracket");
        Assert.Equal(32_311, Math.Round(await Volume(s.Graph)));
        Assert.Equal(32_311, Math.Round(await Volume(Examples.Bracket())));
    }

    // ----- 2. A link from a sketch

    [Fact]
    public async Task A_link_from_a_sketch_comes_to_the_areas_and_volumes_its_page_states()
    {
        // Steps 1 and 2: a Slot, centres 50 and radius 10: "a sketch of 1,314 mm²".
        var s = Starter(AppState.Empty, "Slot", "outline", ("centres", 50), ("radius", 10));
        Assert.Equal(1_314, Math.Round(await Area(s.Graph)));

        // Steps 3 to 5: a Circle of diameter 10, moved 25 along X, cut from the outline: "1,236 mm²".
        s = Starter(s, "Circle", "circle", ("diameter", 10));
        s = Add(s, "sketch.move", "hole", ("by", Literals.Vector(25, 0, 0)));
        s = Add(s, "sketch.cut", "profile");
        Assert.Equal(1_236, Math.Round(await Area(s.Graph)));

        // Step 6: extruded 8 mm: "9,885 mm³".
        s = Add(s, "op.extrude-sketch", "link", ("distance", Mm(8)));
        var link = s.Selected!.Value;
        Assert.Equal(9_885, Math.Round(await Volume(s.Graph)));

        // Steps 7 to 10: the top face picked, Selector node; a Rounded rectangle 14 × 10, radius 3; Place on the selector;
        // and an Extrude sketch of 4, which starts as Join with the link as its target: "10,414 mm³".
        s = Commands.AddForSelection(s, Registry, "select.faces", SelectorOf.Faces, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), "", link);
        var top = s.Selected!.Value;
        s = Starter(s, "Rounded rectangle", "boss", ("width", 14), ("height", 10), ("radius", 3));
        s = Add(s, "sketch.place", null, ("plane", new NodeReference(top)));
        s = Add(s, "op.extrude-sketch", "part", ("distance", Mm(4)));
        var part = s.Graph.Nodes[^1];
        Assert.Equal(new ChoiceValue("join"), (part.Arguments["result"] as Literal)?.Value);
        Assert.Equal(new NodeReference(link), part.Arguments["target"]);
        Assert.Equal(10_414, Math.Round(await Volume(s.Graph)));
        Assert.Equal(10_414, Math.Round(await Volume(Examples.SketchedLink())));
    }

    // ----- 3. A constrained sketch

    [Fact]
    public async Task A_constrained_sketch_is_held_freed_and_driven_by_a_number_as_its_page_says()
    {
        // Steps 1 and 2: a Number, 50, named length; a Sketch, a 40 × 20 mm rectangle, already finished.
        var s = Add(AppState.Empty, "value.number", "length", ("value", Mm(50)));
        var length = s.Selected!.Value;
        s = Add(s, "sketch.drawn");
        var sketch = s.Selected!.Value;
        Assert.Empty(await Warnings(s.Graph, sketch));
        Assert.Equal(40 * 20, await Area(s.Graph, sketch), 6);

        // Step 3: Draw in the view.
        s = SketchCommands.Enter(s, sketch);
        Assert.Equal(sketch, s.Sketching?.Node);

        // Step 4: the node reading "Length: bottom = 40 mm" deleted: one degree of freedom left.
        var written = SketchNodes.Text(s.Graph[sketch]);
        var lines = written.Text.Split('\n');
        var bottom = written.Lines[Array.FindIndex(lines, l => l.Trim() == "length bottom = 40 mm")];
        Assert.Equal("Length: bottom = 40 mm", NodeText.Describe(s.Graph, Registry, s.Graph[bottom]));
        s = Commands.DeleteNode(s, bottom, Registry);
        Assert.Contains(await Warnings(s.Graph, sketch), w => w.Message.StartsWith("Not fully constrained: 1 degree of freedom left", StringComparison.Ordinal));

        // Step 5: the bottom line selected, and Length clicked: a dimension at the end of the sketch's nodes, the line's
        // length now, and the sketch finished again.
        s = SketchCommands.Selecting(s, s.Sketching!, ["bottom"]);
        Assert.Contains("length", SketchCommands.Offers(s).Select(o => o.Id));
        s = SketchCommands.Apply(s, Registry, "length");
        var dimension = SketchNodes.NodesOf(s.Graph[sketch])[^1];
        Assert.Equal("dimension.length", dimension.Operation);
        Assert.Empty(await Warnings(s.Graph, sketch));
        Assert.Equal(40 * 20, await Area(s.Graph, sketch), 6);

        // Step 6: its Value set to length: "The sketch is now 50 mm wide."
        s = Commands.SetArgument(s, dimension.Id, "value", new NodeReference(length));
        Assert.Equal(50 * 20, await Area(s.Graph, sketch), 6);

        // Step 7: Finish, and an Extrude sketch of 4. Then length changed to 70: the sketch and the solid follow.
        s = SketchCommands.Exit(Commands.Select(s, sketch));
        s = Add(s, "op.extrude-sketch", null, ("distance", Mm(4)));
        Assert.Equal(50 * 20 * 4, await Volume(s.Graph), 6);
        s = Commands.SetArgument(s, length, "value", Mm(70));
        Assert.Equal(70 * 20, await Area(s.Graph, sketch), 6);
        Assert.Equal(70 * 20 * 4, await Volume(s.Graph), 6);
    }

    [Fact]
    public async Task The_constrained_links_slot_frees_its_right_arc_without_equal_and_equal_holds_it_again()
    {
        // "Remove equal from the drawing's constraints, and the right arc's size becomes free; put it back with Equal,
        // selecting both arcs."
        var s = AppState.Empty with { Graph = Examples.ConstrainedLink() };
        var outline = s.Graph.Nodes[1].Id;
        Assert.Empty(await Warnings(s.Graph, outline));
        var equal = SketchNodes.NodesOf(s.Graph[outline]).Single(n => n.Operation == "constraint.equal");
        s = Commands.DeleteNode(s, equal.Id, Registry);
        Assert.Contains(await Warnings(s.Graph, outline), w => w.Message.StartsWith("Not fully constrained", StringComparison.Ordinal));

        // Sketch mode solves with the numbers the sketch uses from outside it (centres is length), as the app has them.
        s = SketchCommands.Enter(s with { Results = await Evaluate(s.Graph), ResultsOf = s.Graph }, outline);
        s = SketchCommands.Selecting(s, s.Sketching!, ["left", "right"]);
        Assert.Contains("equal", SketchCommands.Offers(s).Select(o => o.Id));
        s = SketchCommands.Apply(s, Registry, "equal");
        Assert.Contains(SketchNodes.NodesOf(s.Graph[outline]), n => n.Operation == "constraint.equal");
        Assert.Empty(await Warnings(s.Graph, outline));
    }

    // ----- 4. Make it parametric

    [Fact]
    public async Task The_spacer_comes_to_its_pages_volumes_and_follows_its_length()
    {
        // "The spacer is 8,680 mm³", and with length 100 "14,680 mm³, 100 × 30 × 5 − 320".
        var spacer = Examples.Spacer();
        Assert.Equal(8_680, Math.Round(await Volume(spacer)));
        var length = spacer.Nodes[0].Block("nodes")!.Nodes.Single(n => n.Name == "length");
        var s = Commands.SetArgument(AppState.Empty with { Graph = spacer }, length.Id, "value", Mm(100));
        Assert.Equal(14_680, Math.Round(await Volume(s.Graph)));
    }

    // ----- 5. Patterns and programs

    private static double Plate(double length, int holes) => length * 24 * 6 - holes * Math.PI * 3 * 3 * 6;

    [Fact]
    public async Task A_row_of_holes_with_a_pattern_cuts_five_holes_from_the_plate()
    {
        // Steps 1 to 4: a 90 × 24 × 6 plate, a cylinder of radius 3 moved to -36, patterned 5 times 18 apart, cut from
        // the plate. Five whole holes, none overlapping, take exactly five cylinders' worth.
        var s = Add(AppState.Empty, "part.box", "plate", ("length", Mm(90)), ("width", Mm(24)), ("height", Mm(6)));
        var plate = s.Selected!.Value;
        s = Add(s, "part.cylinder", null, ("radius", Mm(3)), ("height", Mm(20)));
        s = Add(s, "op.move", null, ("by", Literals.Vector(-36, 0, 0)));
        s = Add(s, "op.pattern-line", null, ("step", Literals.Vector(18, 0, 0)), ("count", Plain(5)));
        var pattern = s.Selected!.Value;
        var result = Registry["op.pattern-line"].Parameter("result")!.OptionNamed("Cut")!;
        s = Commands.SetArgument(s, pattern, "result", new Literal(new ChoiceValue(result.Key)));
        s = Commands.SetArgument(s, pattern, "target", new NodeReference(plate));
        Assert.Equal(Plate(90, 5), await Volume(s.Graph), 3);
    }

    [Fact]
    public async Task The_hole_plate_example_drills_its_holes_and_follows_its_parameters()
    {
        // The example: five holes in a 90 mm plate, evenly spread; then holes 7, or length 120, and the loop runs again.
        var example = Examples.HolePlate();
        Assert.Equal(Plate(90, 5), await Volume(example), 3);
        var s = AppState.Empty with { Graph = example };
        var holes = example.Nodes.Single(n => n.Name == "holes").Id;
        var length = example.Nodes.Single(n => n.Name == "length").Id;
        Assert.Equal(Plate(90, 7), await Volume(Commands.SetArgument(s, holes, "value", Plain(7)).Graph), 3);
        Assert.Equal(Plate(120, 5), await Volume(Commands.SetArgument(s, length, "value", Mm(120)).Graph), 3);
    }
}
