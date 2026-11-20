using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// Rule 2 with a list as the tool (D2 of docs/format-4.md; F10's review): the target is never a solid or a sketch the
/// list's items were made from. Before, plate, pin, a list of two moved pins and a new Cut cut the pins from the pin:
/// a list's kind is a list, so any solid suited, and nothing left out what its items were made from. The sweep proves
/// such an add says what it changes; whether the target it chose is the sensible one is proved here.
/// </summary>
public sealed class ListToolTargetTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, Registry.Find(operation)!.Version, arguments);

    // A list of two copies of a shape, moved apart.
    private static Node Copies(Node of, string name) => N(Flow.List).WithName(name).WithBlocks(Block.Of("items",
        N("op.move", ("shape", Ref(of)), ("by", Literals.Vector(-10, 0, 0))), N("op.move", ("shape", Ref(of)), ("by", Literals.Vector(10, 0, 0)))));

    private static Node Added(Graph graph, string operation) =>
        Commands.AddNode(AppState.Empty with { Graph = graph, Selected = graph.Nodes[^1].Id }, Registry, operation).Graph.Nodes[^1];

    [Theory]
    [InlineData("op.cut")]
    [InlineData("op.join")]
    [InlineData("op.intersect")]
    public void A_list_of_moved_pins_is_cut_from_the_plate_not_the_pin(string operation)
    {
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(6))).WithName("plate");
        var pin = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20))).WithName("pin");
        var pins = Copies(pin, "pins");
        var node = Added(Graph.Of(plate, pin, pins), operation);
        Assert.Equal(Ref(pins), node.Arguments["tool"]);
        Assert.Equal(Ref(plate), node.Arguments["target"]);
    }

    [Fact]
    public void A_pin_moved_before_it_was_listed_is_left_out_too()
    {
        // The items' chains run back through the moved pin to the pin: both are what the list was made from.
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(6))).WithName("plate");
        var pin = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20))).WithName("pin");
        var raised = N("op.move", ("shape", Ref(pin)), ("by", Literals.Vector(0, 0, 2))).WithName("raised");
        var pins = Copies(raised, "pins");
        Assert.Equal(Ref(plate), Added(Graph.Of(plate, pin, raised, pins), "op.cut").Arguments["target"]);
    }

    [Fact]
    public void A_list_of_sketches_is_cut_from_the_nearest_sketch_not_a_solid()
    {
        // The items' kind is the tool's: two moved circles are cut from the outline, though a solid is nearer.
        var outline = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(40, 20)).WithName("outline");
        var block = N("part.box").WithName("block");
        var circle = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Circle(4)).WithName("circle");
        var holes = Copies(circle, "holes");
        var node = Added(Graph.Of(outline, block, circle, holes), "op.cut");
        Assert.Equal(Ref(holes), node.Arguments["tool"]);
        Assert.Equal(Ref(outline), node.Arguments["target"]);
    }

    [Fact]
    public void With_nothing_but_what_the_list_was_made_from_above_the_target_is_left_missing()
    {
        // Never the pin itself: the target says what it needs.
        var pin = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20))).WithName("pin");
        var pins = Copies(pin, "pins");
        Assert.False(Added(Graph.Of(pin, pins), "op.cut").Arguments.ContainsKey("target"));
    }
}
