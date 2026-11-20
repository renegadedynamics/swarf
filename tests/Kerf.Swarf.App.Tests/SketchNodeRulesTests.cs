using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A sketch's nodes in the graph (docs/sketch-nodes.md, part 1): its constraints see its geometry and dimensions, its
/// geometry and constraints stay in their blocks, nothing but Number and Calculate goes in with them, and the palette
/// offers inside it only what fits.
/// </summary>
public sealed class SketchNodeRulesTests
{
    private const string Rectangle = """
        line bottom (0, 0) (40, 0)
        line right (40, 0) (40, 20)
        coincident bottom.end right.start
        length bottom = width
        """;

    private static Node Number(string name) => Node.Create("value.number", 1, ("value", new Literal(new NumberValue(40, Dimension.Length)))).WithName(name);

    private static (AppState State, Node Sketch) Make()
    {
        var sketch = SketchNodes.Create(Rectangle, Number("width"));
        return (AppState.Empty with { Graph = Graph.Of(Number("size"), sketch, Node.Create("part.box", 1).WithName("box")) }, sketch);
    }

    [Fact]
    public void A_constraint_sees_the_sketchs_geometry_and_dimensions_and_what_is_above_the_sketch()
    {
        var (s, sketch) = Make();
        var length = SketchNodes.NodesOf(sketch)[^1];
        var seen = Tree.Visible(s.Graph, length.Id).Select(v => v.Node.Name).ToList();
        Assert.Equal(["right", "bottom", "width", "size"], seen.Where(n => n is not null)); // nearest first
        Assert.Null(Moves.Invalid(s.Graph)); // references from constraints to geometry are fine
        Assert.Equal("width", Scopes.Write(s.Graph, length.Id, SketchNodes.NodesOf(sketch)[0].Id));
    }

    [Fact]
    public void A_line_cant_leave_its_sketch_and_a_box_cant_go_in_but_a_number_can_go_in_its_dimensions()
    {
        var (s, sketch) = Make();
        var bottom = SketchNodes.NodesOf(sketch)[1];
        var outside = Moves.Into(s, bottom.Id, new Slot(null, null, 0), MoveMode.Carry);
        Assert.False(outside.Moved);
        Assert.Contains("part of a sketch", outside.Refused);

        var box = s.Graph.Nodes[2].Id;
        var into = Moves.Into(s, box, new Slot(sketch.Id, SketchNodes.Nodes, 0), MoveMode.Carry);
        Assert.False(into.Moved);
        Assert.Contains("only a sketch's own geometry", into.Refused);

        var size = s.Graph.Nodes[0].Id;
        var number = Moves.Into(s, size, new Slot(sketch.Id, SketchNodes.Nodes, 1), MoveMode.Carry);
        Assert.True(number.Moved, number.Refused);
    }

    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void The_palette_offers_in_a_sketchs_block_only_what_fits_it_and_outside_none_of_it()
    {
        var view = new MainView(new AppStore(a => Avalonia.Threading.Dispatcher.UIThread.Post(a)), new FakeFiles());
        var (s, sketch) = Make();
        IReadOnlyList<string> Offered(NodeId? selected)
        {
            view.Store.Dispatch(_ => s with { Selected = selected });
            return [.. view.PaletteCommands().Select(i => i.Title)];
        }

        var top = Offered(s.Graph.Nodes[0].Id);
        Assert.Contains("Box", top);
        Assert.DoesNotContain("Coincident", top);

        var inside = Offered(SketchNodes.NodesOf(sketch)[1].Id);
        Assert.Contains("Arc", inside);
        Assert.Contains("Coincident", inside);
        Assert.Contains("Length", inside);
        Assert.Contains("Number", inside);
        Assert.DoesNotContain("Box", inside);
    }

    [Fact]
    public void A_new_sketch_is_empty_on_XY_and_starts_collapsed()
    {
        var s = Commands.AddNode(AppState.Empty, Core.Operations.Registry.Default, "sketch.drawn");
        var sketch = s.Graph.Nodes[0];
        Assert.Empty(SketchNodes.NodesOf(sketch));
        Assert.Equal(new Literal(Core.Values.PlaneValue.Named("XY")!), sketch.Arguments["plane"]);
        Assert.DoesNotContain(sketch.Id, s.Expanded);
    }
}
