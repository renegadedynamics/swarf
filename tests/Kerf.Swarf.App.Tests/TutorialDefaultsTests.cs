using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The guide's tutorials no longer correct a Cut's or a Join's operands by hand (D2 of docs/format-4.md, rule 2; D13;
/// pull request F3b): "a bracket" did so in steps 10, 12 and 16, which were the evidence for the rule. Each is built
/// here as its tutorial now says, with no Target or Tool chosen, and comes out as the example it follows. (Since F10's
/// review the bracket's boss stands on the bed, 18 mm tall, with no Move to lift it into the plate: Kerf joins solids
/// that share a face as cleanly.)
/// </summary>
public sealed class TutorialDefaultsTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    // A node added after the selected one, as the palette adds it, with the sizes the tutorial types and its name.
    private static AppState Add(AppState s, string operation, string? name = null, params (string Name, Argument Value)[] sizes)
    {
        s = Commands.AddNode(s, Registry, operation);
        var id = s.Selected!.Value;
        s = sizes.Aggregate(s, (st, a) => Commands.SetArgument(st, id, a.Name, a.Value));
        return name is null ? s : Commands.Rename(s, id, name);
    }

    private static async Task<double> Volume(Graph graph) =>
        Assert.IsType<PartValue>((await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken))[graph.Nodes[^1].Id]).Part.Volume;

    [Fact]
    public async Task The_bracket_is_built_without_choosing_a_target_or_a_tool()
    {
        // Steps 1 to 7: the plate, and its four upright edges picked and filleted.
        var s = Add(AppState.Empty, "part.box", "plate", ("length", Mm(80)), ("width", Mm(50)), ("height", Mm(8)));
        s = Commands.AddForSelection(s, Registry, "op.fillet", Selects.Edges, SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null, s.Graph.Nodes[0].Id);
        s = Commands.SetArgument(s, s.Selected!.Value, "radius", Mm(6));

        // Steps 8 and 9: the boss, and a Join with nothing chosen.
        s = Add(s, "part.cylinder", "boss", ("diameter", Mm(26)), ("height", Mm(18)));
        s = Add(s, "op.join");
        var nodes = s.Graph.Nodes;
        Assert.Equal(Ref(nodes[2]), nodes[3].Arguments["tool"]);    // the boss, the node before
        Assert.Equal(Ref(nodes[1]), nodes[3].Arguments["target"]);  // the rounded plate: not the boss

        // Steps 10 and 11: the bore, and a Cut.
        s = Add(s, "part.cylinder", "bore", ("diameter", Mm(14)), ("height", Mm(60)), ("origin", new Literal(new ChoiceValue("centre"))));
        s = Add(s, "op.cut");
        nodes = s.Graph.Nodes;
        Assert.Equal(Ref(nodes[4]), nodes[5].Arguments["tool"]);
        Assert.Equal(Ref(nodes[3]), nodes[5].Arguments["target"]);  // the join

        // Step 12: the outer edges of the top faces, chosen (D7); 13 to 15: the slot, moved, and a Cut.
        s = Add(s, "op.fillet", null, ("radius", Mm(1.5)));
        s = Commands.SetSteps(s, s.Selected!.Value, "edges",
            Selectors.Suggestions(Registry.Find("op.fillet")!.Parameter("edges"), Selects.Edges, Sel.Of(s.Graph[s.Selected!.Value]))[0]);
        s = Add(s, "part.box", "slot", ("length", Mm(40)), ("width", Mm(6)), ("height", Mm(20)), ("origin", new Literal(new ChoiceValue("centre"))));
        s = Add(s, "op.move", null, ("by", Literals.Vector(0, -18, 0)));
        s = Add(s, "op.cut", "bracket");
        nodes = s.Graph.Nodes;
        Assert.Equal(Ref(nodes[8]), nodes[9].Arguments["tool"]);
        Assert.Equal(Ref(nodes[6]), nodes[9].Arguments["target"]); // the rounded bracket: not the slot or its move
        Assert.Null(s.Told); // built at the end, in order: nothing took anything's place, and nothing is said

        // The example it follows, node for node, and to the cubic millimetre.
        var example = Examples.Bracket();
        Assert.Equal(example.Nodes.Select(n => n.Operation), nodes.Select(n => n.Operation));
        Assert.Equal(await Volume(example), await Volume(s.Graph), 6);

        // "Try changing it": a Chamfer after the first fillet takes its place for the join, and says so; deleting it
        // is asked, and puts the bracket back.
        var built = s.Graph;
        s = Sel.Ruled(Commands.AddNode(Commands.Select(s, nodes[1].Id), Registry, "op.chamfer")); // its top edges chosen
        // (The join and the first fillet were named, join1 and fillet1, when nodes further down came to use them.)
        Assert.Equal("1 input now uses chamfer1: join1's target.", Telling.Text(s.Graph, Registry, s.Told!));
        Assert.True(await Volume(s.Graph) < await Volume(built));
        var chamfer = s.Selected!.Value;
        Assert.Equal("Delete chamfer1? join1 will join to fillet1 instead.", Deleting.Question(s.Graph, Registry, Deleting.Plan(s.Graph, Registry, chamfer)!));
        s = Commands.DeleteNode(s, chamfer, Registry);
        Assert.Equal(await Volume(built), await Volume(s.Graph), 6);
    }

    [Fact]
    public void The_links_cut_takes_the_moved_circle_as_its_tool_and_the_outline_as_its_target()
    {
        // "A link from a sketch", steps 1 to 5.
        var s = Commands.AddStarter(AppState.Empty, Registry, "Slot");
        s = Commands.Rename(s, s.Selected!.Value, "outline");
        s = Commands.AddStarter(s, Registry, "Circle");
        s = Add(s, "op.move", "hole", ("by", Literals.Vector(25, 0, 0)));
        s = Add(s, "op.cut", "profile");
        var nodes = s.Graph.Nodes;
        Assert.Equal(Ref(nodes[2]), nodes[3].Arguments["tool"]);
        Assert.Equal(Ref(nodes[0]), nodes[3].Arguments["target"]); // not the circle the hole was moved from
    }

    [Fact]
    public void The_spacers_cut_takes_the_bore_as_its_tool_and_the_rounded_plate_as_its_target()
    {
        // "Make it parametric", step 9, on the example's nodes without its last.
        var example = Examples.Spacer();
        var s = AppState.Empty with { Graph = example with { Nodes = example.Nodes.RemoveAt(example.Nodes.Count - 1) } };
        s = Commands.AddNode(Commands.Select(s, s.Graph.Nodes[^1].Id), Registry, "op.cut");
        var cut = s.Graph.Nodes[^1];
        Assert.Equal(example.Nodes[^1].Arguments["tool"], cut.Arguments["tool"]);
        Assert.Equal(example.Nodes[^1].Arguments["target"], cut.Arguments["target"]);
    }
}
