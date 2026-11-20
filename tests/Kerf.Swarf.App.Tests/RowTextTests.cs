using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// What a row's text says of the nodes it uses (D1 of docs/format-4.md). The rail joins a row to the node before where
/// any solid or sketch input works on it, but only the lead is left out of the text: every other input is written, and
/// labelled with its parameter's name where an operation takes two shapes, so two rows that read alike use the same
/// nodes in the same places. The node before, unnamed, is written "the node before", never by its place.
/// </summary>
public sealed class RowTextTests
{
    private static readonly Registry Registry = Registry.Default;

    private static NodeReference Ref(NodeId id) => new(id);

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static string Row(Graph graph, Node node) => NodeText.Describe(graph, Registry, node);

    private static readonly Node Cylinder = Node.Create("part.cylinder", 1).WithName("cyl");

    private static Node Plate(string? name) => Node.Create("part.box", 1, ("length", Mm(40)), ("width", Mm(20)), ("height", Mm(10))).WithName(name);

    private static Node Cut(Node target, Node tool) => Node.Create("op.cut", 1, ("target", Ref(target.Id)), ("tool", Ref(tool.Id)));

    [Theory]
    [InlineData("plate", "Cut: target plate, tool cyl", "Cut: target cyl", "Cut: target plate")]
    [InlineData(null, "Cut: target the node before, tool cyl", "Cut: target cyl", "Cut: target the node before")]
    public void A_cuts_row_says_which_solid_is_the_target_and_which_the_tool(string? name, string targetBefore, string toolBefore, string bothBefore)
    {
        // Rewritten with D2's defaults (F3b): a Cut's lead is its tool, where it was its target, so it is the tool that
        // the row leaves out when it is the node before, as a new Cut's is.
        var plate = Plate(name);
        string Of(Node cut) => Row(Graph.Of(Cylinder, plate, cut), cut);

        Assert.Equal(targetBefore, Of(Cut(plate, Cylinder)));  // the target is the node before: written, as it isn't the lead
        Assert.Equal(toolBefore, Of(Cut(Cylinder, plate)));    // the lead, the tool, is the node before: left out
        Assert.Equal(bothBefore, Of(Cut(plate, plate)));
        Assert.NotEqual(Of(Cut(plate, Cylinder)), Of(Cut(Cylinder, plate)));
    }

    [Fact]
    public void A_sketch_cuts_row_says_which_sketch_is_the_tool()
    {
        var outline = Node.Create("sketch.regions", 1).WithName("outline");
        var slot = Node.Create("sketch.regions", 1).WithName("slot");
        Node SketchCut(Node sketch, Node tool) => Node.Create("sketch.cut", 1, ("sketch", Ref(sketch.Id)), ("tool", Ref(tool.Id)));

        var a = SketchCut(slot, outline);
        var b = SketchCut(outline, slot);
        // The tool leads, as a Cut's does (F3b): where it is the node before, it is the one left out.
        Assert.Equal("Sketch cut: sketch slot, tool outline", Row(Graph.Of(outline, slot, a), a));
        Assert.Equal("Sketch cut: sketch outline", Row(Graph.Of(outline, slot, b), b));
    }

    [Fact]
    public void A_row_that_works_on_the_node_before_by_its_lead_alone_still_leaves_it_out()
    {
        var plate = Plate(null);
        var fillet = Node.Create("op.fillet", 1, ("edges", Selectors.Make(Selects.Edges, Selectors.Top, Ref(plate.Id))), ("radius", Mm(1)));
        Assert.Equal("Fillet: top edges, 1 mm", Row(Graph.Of(plate, fillet), fillet));

        // Edges of a solid that isn't the node before: which solid is said. (Until F5 a fillet could round one solid
        // with another's edges, and the row named both; a selection now knows its solid, so there is one to name.)
        var round = Node.Create("op.fillet", 1, ("edges", Selectors.Make(Selects.Edges, Selectors.Top, Ref(Cylinder.Id))), ("radius", Mm(1)));
        Assert.Equal("Fillet: top edges of cyl, 1 mm", Row(Graph.Of(Cylinder, plate, round), round));
    }

    // ----- Finding 4: rows that look healthy when they aren't

    [Fact]
    public void A_selector_whose_solid_was_deleted_says_so()
    {
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        s = Commands.AddNode(s, Registry, "part.cylinder");
        s = Sel.Ruled(Commands.AddNode(s, Registry, "op.fillet")); // its top edges chosen (D7 chooses none)
        var (cylinder, fillet) = (s.Graph.Nodes[1].Id, s.Graph.Nodes[2].Id);
        s = Commands.DeleteNode(s, cylinder);
        // Rewritten for F5: the selector keeps its shape as a missing input, which says what went (it read "(no solid)").
        Assert.Equal("Fillet: top edges of (missing: was the Cylinder it used), 1 mm", Row(s.Graph, s.Graph[fillet]));
    }

    [Fact]
    public void An_extrusion_joined_to_the_unnamed_node_before_says_the_node_before_not_its_place()
    {
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        s = Sel.Ruled(Commands.AddNode(s, Registry, "op.extrude")); // its top faces chosen (D7 chooses none)
        var (box, extrusion) = (s.Graph.Nodes[0].Id, s.Graph.Nodes[1].Id);
        Assert.Equal(Ref(box), s.Graph[extrusion].Arguments["target"]);
        Assert.Null(s.Graph[box].Name); // the node before needs no name
        Assert.Equal("Extrude: top faces, 5 mm, joined to the node before", Row(s.Graph, s.Graph[extrusion]));

        // Named, it reads by its name.
        s = Commands.Rename(s, box, "plate");
        Assert.Equal("Extrude: top faces, 5 mm, joined to plate", Row(s.Graph, s.Graph[extrusion]));
    }

    [Fact]
    public void For_the_assistants_every_input_is_named_and_labelled()
    {
        var plate = Plate(null);
        var cut = Cut(plate, plate);
        var graph = Graph.Of(Cylinder, plate, cut);
        Assert.Equal("Cut: target node 2, tool node 2", NodeText.Describe(graph, Registry, cut, nameBefore: true));
    }
}
