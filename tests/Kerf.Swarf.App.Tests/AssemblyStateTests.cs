using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>Models with an assembly, for the tests of what the app does with one.</summary>
internal static class Assembled
{
    public static readonly Registry Registry = Registry.Default;

    public static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    public static Literal Deg(double x) => new(new NumberValue(x, Dimension.Angle));

    public static NodeReference Ref(Node node) => new(node.Id);

    public static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    public static Node Box(string name, double l, double w, double h) => N("part.box", ("length", Mm(l)), ("width", Mm(w)), ("height", Mm(h))).WithName(name);

    public static Node Part(string name, Node shape, params (string, Argument)[] rest) => N(Flow.Part, [("shape", Ref(shape)), .. rest]).WithName(name);

    public static (string, Argument) At(double x, double y, double z) => ("offset", Literals.Vector(x, y, z));

    public static readonly (string, Argument) Grounded = ("grounded", new Literal(new BooleanValue(true)));

    public static (string, Argument)[] Coloured(string colour) => [("colour", new Literal(new ChoiceValue("custom"))), ("custom", new Literal(new TextValue(colour)))];

    public static Node Assembly(string name, params Node[] nodes) => N(Flow.Assembly).WithName(name).WithBlocks(Block.Of("nodes", nodes));

    public static async Task<AppState> Evaluated(Graph graph, NodeId? select = null)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return Commands.WithResults(AppState.Empty with { Graph = graph, Selected = select }, graph, results, evaluating: false);
    }
}

/// <summary>Making and changing an assembly (step 16 of docs/kerf-features.md): what a new part places and is called, where a new node goes with a
/// part selected, what an assembly refuses to hold, and how the two rows read.</summary>
public sealed class AssemblyStateTests
{
    private static AppState Of(NodeId selected, params Node[] nodes) => AppState.Empty with { Graph = Graph.Of(nodes), Selected = selected };

    private static Node Selected(AppState s) => s.Graph[s.Selected!.Value];

    private static AppState Saves(AppState s)
    {
        GraphFile.Read(GraphFile.Write(s.Graph));
        return s;
    }

    [Fact]
    public void A_new_part_places_the_nearest_shape_nothing_places_yet_and_is_called_after_it()
    {
        var (lid, tray) = (Assembled.Box("lid", 40, 30, 3), Assembled.Box("tray", 40, 30, 20));
        var box = Assembled.Assembly("box");
        var s = Saves(Commands.AddNode(Of(box.Id, lid, tray, box), Assembled.Registry, Flow.Part));
        Assert.Equal((Flow.Part, "tray", (Argument)Assembled.Ref(tray)), (Selected(s).Operation, Selected(s).Name, Selected(s).Arguments["shape"]));
        Assert.Equal(box.Id, s.Graph.Find(s.Selected!.Value)!.Owners[^1].Owner.Id);

        // With a part selected the next goes after it, with the other shape; and with none left, the last part's again.
        s = Saves(Commands.AddNode(s, Assembled.Registry, Flow.Part));
        Assert.Equal(("lid", (Argument)Assembled.Ref(lid)), (Selected(s).Name, Selected(s).Arguments["shape"]));
        s = Saves(Commands.AddNode(s, Assembled.Registry, Flow.Part));
        Assert.Equal(("lid2", (Argument)Assembled.Ref(lid)), (Selected(s).Name, Selected(s).Arguments["shape"]));
        Assert.Equal(["tray", "lid", "lid2"], s.Graph[box.Id].Blocks[0].Nodes.Select(n => n.Name));
    }

    [Fact]
    public void A_shape_another_step_works_on_is_passed_over_for_what_that_step_made()
    {
        var plate = Assembled.Box("plate", 40, 30, 3);
        var moved = Assembled.N("op.move", ("shape", Assembled.Ref(plate)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var spare = Assembled.Box("spare", 1, 1, 1);
        var box = Assembled.Assembly("box", Assembled.Part("spare", spare));
        var s = Saves(Commands.AddNode(Of(box.Id, plate, moved, spare, box), Assembled.Registry, Flow.Part));
        Assert.Equal((Argument)Assembled.Ref(moved), Selected(s).Arguments["shape"]);
    }

    [Fact]
    public void With_a_part_selected_anything_else_goes_just_before_the_assembly_and_a_number_goes_in_it()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var part = Assembled.Part("lid", lid);
        var box = Assembled.Assembly("box", part);
        var s = Saves(Commands.AddNode(Of(part.Id, lid, box), Assembled.Registry, "part.box"));
        Assert.Equal([lid.Id, s.Selected!.Value, box.Id], s.Graph.Nodes.Select(n => n.Id));

        s = Saves(Commands.AddNode(Of(part.Id, lid, box), Assembled.Registry, "value.number"));
        Assert.Equal([part.Id, s.Selected!.Value], s.Graph[box.Id].Blocks[0].Nodes.Select(n => n.Id));
    }

    [Fact]
    public void A_part_with_no_assembly_to_go_in_is_refused()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var s = Of(lid.Id, lid);
        var after = Commands.AddNode(s, Assembled.Registry, Flow.Part);
        Assert.Equal((Commands.NoAssembly, true), (after.Refusal, ReferenceEquals(s.Graph, after.Graph)));

        var group = Assembled.N(Flow.Group).WithName("design").WithBlocks(Block.Of("nodes"));
        after = Commands.AddInto(Of(group.Id, lid, group), Assembled.Registry, Flow.Part, group.Id, "nodes");
        Assert.Contains("goes only in an assembly", after.Refusal);
        var box = Assembled.Assembly("box");
        after = Commands.AddInto(Of(box.Id, lid, box), Assembled.Registry, "part.box", box.Id, "nodes");
        Assert.Contains("only parts, their joints and frames, and numbers", after.Refusal);
        Assert.Empty(after.Graph[box.Id].Blocks[0].Nodes);
    }

    [Fact]
    public void Moving_pasting_and_grouping_keep_parts_in_assemblies_and_everything_else_out()
    {
        var lid = Assembled.Box("lid", 40, 30, 3);
        var loose = Assembled.Box("loose", 1, 1, 1);
        var part = Assembled.Part("lid", lid);
        var second = Assembled.Part("other", lid);
        var box = Assembled.Assembly("box", part, second);
        var s = Of(part.Id, lid, loose, box);

        Assert.Contains("is a part of an assembly", Moves.Into(s, part.Id, new Slot(null, null, 3), MoveMode.Carry).Refused);
        Assert.Contains("only parts, their joints and frames, and numbers go in an assembly", Moves.Into(s, loose.Id, new Slot(box.Id, "nodes", 0), MoveMode.Carry).Refused);
        var swapped = Moves.Into(s, second.Id, new Slot(box.Id, "nodes", 0), MoveMode.Carry);
        Assert.Null(swapped.Refused);
        Assert.Equal([second.Id, part.Id], swapped.State.Graph[box.Id].Blocks[0].Nodes.Select(n => n.Id));

        var clip = Clip.Of(s.Graph, part.Id)!;
        Assert.Contains("can't be pasted here", Commands.Paste(s with { Selected = lid.Id }, Assembled.Registry, clip).Refused);
        var (pasted, refused) = Commands.Paste(s, Assembled.Registry, clip);
        Assert.Null(refused);
        Assert.Equal(3, pasted.Graph[box.Id].Blocks[0].Nodes.Count);
        Assert.Contains("can't be pasted here", Commands.Paste(s, Assembled.Registry, Clip.Of(s.Graph, loose.Id)!).Refused);

        Assert.Contains("can't be put in a group", Commands.PlanGroup(s, Assembled.Registry, [part.Id, second.Id]).Refused);
        Assert.Equal(["lid", "lid2", "other"], Saves(Commands.Duplicate(s, Assembled.Registry, part.Id)).Graph[box.Id].Blocks[0].Nodes.Select(n => n.Name));
    }

    [Fact]
    public void Its_rows_say_what_is_placed_where_and_which_part_is_grounded()
    {
        var pin = Assembled.Box("hinge pin", 2, 2, 10);
        var parts = new[]
        {
            Assembled.Part("base", pin), Assembled.Part("pin", pin, Assembled.At(20, 0, 5), ("axis", new Literal(AxisValue.Named("X")!)), ("angle", Assembled.Deg(90))),
            Assembled.Part("off", pin) with { Suppressed = true },
        };
        var box = Assembled.Assembly("box", parts);
        string Row(Graph graph, Node node) => NodeText.Describe(graph, Assembled.Registry, node);
        var graph = Graph.Of(pin, box);
        Assert.Equal("Assembly: 2 parts, 1 suppressed · base grounded", Row(graph, box));
        Assert.Equal("Part: hinge pin · where it was drawn", Row(graph, parts[0]));
        Assert.Equal("Part: hinge pin · 20 mm, 0 mm, 5 mm · 90° about X", Row(graph, parts[1]));
        var held = Assembled.Assembly("box", parts[0] with { Suppressed = true }, parts[1]);
        Assert.Equal("Assembly: 1 part, 1 suppressed · nothing grounded, as base is suppressed", Row(Graph.Of(pin, held), held));
        Assert.Equal("Assembly: no parts", Row(Graph.Of(Assembled.Assembly("box")), Assembled.Assembly("box")));
    }
}
