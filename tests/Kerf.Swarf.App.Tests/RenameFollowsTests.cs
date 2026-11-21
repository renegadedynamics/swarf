using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A rename never breaks a model (C7, C11). A reference to a node is by id and a rename doesn't touch it; a path into a
/// group, a list or a sketch steps into that value by its parts' names (<c>feature.drilled</c>, <c>outline.width</c>),
/// so a rename writes again, in the same step, every path that reaches the node by its name. What it can't follow
/// before the model runs (a function's body, through its input) it leaves, and says.
/// </summary>
public sealed class RenameFollowsTests
{
    private static readonly Registry Registry = Registry.Default;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private static PathReference Path(Argument root, params object[] steps) =>
        new(root, SchematiqList.Create(steps.Select(s => s is int i ? (PathStep)new IndexStep(i) : new NameStep((string)s)).ToArray()));

    private static Node Named(AppState s, string name) => s.Graph.EveryNode().Single(n => n.Name == name);

    private static async Task<Value> Result(AppState s, string name) => (await new Evaluator().Evaluate(s.Graph, Token))[Named(s, name).Id];

    private static Argument Parsed(AppState s, Node node, string text) =>
        Expressions.Parse(s.Graph, node.Id, text, Dimension.Length) is { Argument: { } a } ? a : throw new InvalidOperationException(Expressions.Parse(s.Graph, node.Id, text, Dimension.Length).Problem);

    private static string Steps(Argument argument) => string.Concat(Assert.IsType<PathReference>(argument).Steps.Select(x => x.ToString()));

    // A plate drilled inside a group called feature; outside it, a node that moves what the group's drilled made.
    private static (AppState State, Node Drilled, Node Moved) Feature()
    {
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var bore = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre")))).WithName("bore");
        var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).WithName("drilled");
        var feature = N(Flow.Group).WithBlocks(Block.Of("nodes", plate, bore, drilled)).WithName("feature");
        var moved = N("op.move", ("shape", Path(Ref(feature), "drilled")), ("by", Literals.Vector(0, 0, 5))).WithName("moved");
        return (AppState.Empty with { Graph = Graph.Of(feature, moved) }, drilled, moved);
    }

    [Fact]
    public async Task Renaming_a_node_inside_a_group_rewrites_a_shape_that_reaches_it_by_path()
    {
        var (s, drilled, moved) = Feature();
        Assert.IsType<PartValue>(await Result(s, "moved"));
        s = Commands.Rename(s, drilled.Id, "bored");
        Assert.Equal(".bored", Steps(s.Graph[moved.Id].Arguments["shape"]));
        Assert.IsType<PartValue>(await Result(s, "moved"));
        // One step: undo puts the name and the path back, redo both again.
        var undone = Commands.Undo(s);
        Assert.Equal("drilled", undone.Graph[drilled.Id].Name);
        Assert.Equal(".drilled", Steps(undone.Graph[moved.Id].Arguments["shape"]));
        var redone = Commands.Redo(undone);
        Assert.Equal(".bored", Steps(redone.Graph[moved.Id].Arguments["shape"]));
        Assert.IsType<PartValue>(await Result(redone, "moved"));
    }

    [Fact]
    public async Task Any_input_by_path_follows_and_so_does_an_expression_of_one()
    {
        // A group of inputs: a box takes its length straight from the group and its width from an expression of it.
        var length = N("value.number", ("value", Mm(50))).WithName("length");
        var inputs = N(Flow.Group).WithBlocks(Block.Of("nodes", length)).WithName("inputs");
        var box = N("part.box", ("length", Path(Ref(inputs), "length")), ("width", Mm(1)), ("height", Mm(5))).WithName("box");
        var s = AppState.Empty with { Graph = Graph.Of(inputs, box) };
        s = Commands.SetArgument(s, box.Id, "width", Parsed(s, box, "inputs.length / 2"));
        Assert.Equal(50 * 25 * 5, Assert.IsType<PartValue>(await Result(s, "box")).Part.Volume, 6);

        s = Commands.Rename(s, length.Id, "size");
        Assert.Equal(".size", Steps(s.Graph[box.Id].Arguments["length"]));
        Assert.Equal("inputs.size ÷ 2", Expressions.Write(s.Graph, box.Id, s.Graph[box.Id].Arguments["width"]));
        Assert.Equal(50 * 25 * 5, Assert.IsType<PartValue>(await Result(s, "box")).Part.Volume, 6);
    }

    [Fact]
    public async Task A_parameter_renamed_keeps_the_expressions_that_use_it_which_refer_to_it_by_id()
    {
        var wall = N("value.number", ("value", Mm(3))).WithName("wall") with { IsParameter = true };
        var box = N("part.box", ("length", Mm(1)), ("width", Mm(10)), ("height", Mm(10))).WithName("box");
        var s = AppState.Empty with { Graph = Graph.Of(wall, box) };
        s = Commands.SetArgument(s, box.Id, "length", Parsed(s, box, "wall * 10"));
        var before = s.Graph[box.Id].Arguments["length"];
        s = Commands.Rename(s, wall.Id, "thickness");
        Assert.Same(before, s.Graph[box.Id].Arguments["length"]);
        Assert.Equal("thickness × 10", Expressions.Write(s.Graph, box.Id, before));
        Assert.Equal(3000, Assert.IsType<PartValue>(await Result(s, "box")).Part.Volume, 6);
    }

    [Fact]
    public async Task Renaming_the_group_itself_changes_only_how_the_path_reads()
    {
        var (s, _, moved) = Feature();
        var before = s.Graph[moved.Id].Arguments["shape"];
        s = Commands.Rename(s, Named(s, "feature").Id, "boring");
        Assert.Same(before, s.Graph[moved.Id].Arguments["shape"]); // its root is the group by id
        Assert.Equal("boring.drilled", NodeText.Argument(s.Graph, Registry, moved.Id, before));
        Assert.IsType<PartValue>(await Result(s, "moved"));
    }

    [Fact]
    public async Task In_nested_groups_renaming_the_outer_the_inner_or_the_innermost_each_keeps_the_path()
    {
        var plate = N("part.box", ("length", Mm(20)), ("width", Mm(20)), ("height", Mm(4))).WithName("plate");
        var inner = N(Flow.Group).WithBlocks(Block.Of("nodes", plate)).WithName("inner");
        var outer = N(Flow.Group).WithBlocks(Block.Of("nodes", inner)).WithName("outer");
        var moved = N("op.move", ("shape", Path(Ref(outer), "inner", "plate")), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var s = AppState.Empty with { Graph = Graph.Of(outer, moved) };

        s = Commands.Rename(s, outer.Id, "assembly");
        Assert.Equal(".inner.plate", Steps(s.Graph[moved.Id].Arguments["shape"]));
        s = Commands.Rename(s, inner.Id, "part");
        Assert.Equal(".part.plate", Steps(s.Graph[moved.Id].Arguments["shape"]));
        s = Commands.Rename(s, plate.Id, "base");
        Assert.Equal(".part.base", Steps(s.Graph[moved.Id].Arguments["shape"]));
        Assert.Equal("assembly.part.base", NodeText.Argument(s.Graph, Registry, moved.Id, s.Graph[moved.Id].Arguments["shape"]));
        Assert.Equal(1600, Assert.IsType<PartValue>(await Result(s, "moved")).Part.Volume, 6);
    }

    [Fact]
    public async Task A_path_through_a_groups_list_to_an_item_follows_the_lists_new_name()
    {
        var small = N("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(2)));
        var large = N("part.box", ("length", Mm(3)), ("width", Mm(3)), ("height", Mm(3)));
        var pins = N(Flow.List).WithBlocks(Block.Of("items", small, large)).WithName("pins");
        var kit = N(Flow.Group).WithBlocks(Block.Of("nodes", pins)).WithName("kit");
        var moved = N("op.move", ("shape", Path(Ref(kit), "pins", 1)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var s = AppState.Empty with { Graph = Graph.Of(kit, moved) };
        s = Commands.Rename(s, pins.Id, "pegs");
        Assert.Equal(".pegs[1]", Steps(s.Graph[moved.Id].Arguments["shape"]));
        Assert.Equal(27, Assert.IsType<PartValue>(await Result(s, "moved")).Part.Volume, 6);
    }

    [Fact]
    public async Task A_path_into_a_sketch_by_its_dimensions_name_follows_the_dimension_renamed()
    {
        var outline = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(40, 20)).WithName("outline");
        var slab = N("op.extrude", ("profile", Ref(outline)), ("distance", Path(Ref(outline), "height"))).WithName("slab");
        var s = AppState.Empty with { Graph = Graph.Of(outline, slab) };
        Assert.Equal(40 * 20 * 20, Assert.IsType<PartValue>(await Result(s, "slab")).Part.Volume, 3);

        var height = Core.Sketching.SketchNodes.NodesOf(s.Graph[outline.Id]).Single(n => n.Name == "height");
        s = Commands.Rename(s, height.Id, "depth");
        Assert.Equal("depth", s.Graph[height.Id].Name);
        Assert.Equal(".depth", Steps(s.Graph[slab.Id].Arguments["distance"]));
        Assert.Equal(40 * 20 * 20, Assert.IsType<PartValue>(await Result(s, "slab")).Part.Volume, 3);
    }

    [Fact]
    public async Task Read_renamed_written_and_read_again_the_model_is_the_same()
    {
        var (s, drilled, _) = Feature();
        s = s with { Graph = GraphFile.Read(GraphFile.Write(s.Graph)) };
        s = Commands.Rename(s, drilled.Id, "bored");
        var again = s with { Graph = GraphFile.Read(GraphFile.Write(s.Graph)) };
        Assert.Contains("\"bored\"", GraphFile.Write(again.Graph), StringComparison.Ordinal);
        Assert.DoesNotContain("\"drilled\"", GraphFile.Write(again.Graph), StringComparison.Ordinal);
        Assert.Equal(Assert.IsType<PartValue>(await Result(s, "moved")).Part.Volume, Assert.IsType<PartValue>(await Result(again, "moved")).Part.Volume, 6);
    }

    [Fact]
    public async Task A_duplicate_of_the_group_is_its_own_and_a_duplicate_of_the_user_follows_the_original()
    {
        var (s, drilled, moved) = Feature();
        // The group's copy, feature2, keeps its inner names, which are its own: renaming its drilled changes nothing outside.
        s = Commands.Duplicate(s, Registry, Named(s, "feature").Id);
        var copy = Named(s, "feature2");
        var copiedDrilled = copy.Block("nodes")!.Nodes.Single(n => n.Name == "drilled");
        s = Commands.Rename(s, copiedDrilled.Id, "reamed");
        Assert.Equal(".drilled", Steps(s.Graph[moved.Id].Arguments["shape"]));

        // The user's copy, moved2, refers to the original group as moved does: renaming its drilled rewrites both.
        s = Commands.Duplicate(s, Registry, moved.Id);
        s = Commands.Rename(s, drilled.Id, "bored");
        Assert.Equal(".bored", Steps(s.Graph[moved.Id].Arguments["shape"]));
        Assert.Equal(".bored", Steps(Named(s, "moved2").Arguments["shape"]));
        Assert.IsType<PartValue>(await Result(s, "moved2"));
    }

    [Fact]
    public async Task What_was_copied_before_a_rename_pastes_reaching_the_node_by_its_name_now()
    {
        var (s, drilled, moved) = Feature();
        var clip = Clip.Of(s.Graph, moved.Id)!;
        s = Commands.Rename(s, drilled.Id, "bored");
        var (pasted, refused) = Commands.Paste(s with { Selected = moved.Id }, Registry, clip);
        Assert.Null(refused);
        var copy = Named(pasted, "moved2");
        Assert.Equal(".bored", Steps(copy.Arguments["shape"]));
        Assert.IsType<PartValue>(await Result(pasted, "moved2"));
    }

    [Fact]
    public void A_name_a_path_reaches_the_node_by_cant_be_taken_away_and_says_why()
    {
        var (s, drilled, _) = Feature();
        var problem = Commands.CheckName(s.Graph, drilled.Id, "");
        Assert.Equal("\"drilled\" can't be taken away: moved reaches this node by its name, as feature.drilled. Give it another name instead, " +
                     "or choose moved's input again first.", problem);
        Assert.Same(s, Commands.Rename(s, drilled.Id, null));
        // A node no path reaches can lose its name.
        Assert.Null(Commands.CheckName(s.Graph, Named(s, "bore").Id, ""));
    }

    [Fact]
    public async Task A_function_that_names_the_node_through_its_input_is_left_as_it_was_and_that_is_said()
    {
        // A function moving its input's drilled: its body says drilled of whatever group it is given, so a rename of one
        // group's drilled can't rewrite it. The rename still happens; the call then fails, loud, and the rename says so.
        var (s, drilled, moved) = Feature();
        var body = N("op.move", ("shape", Path(new Input("part"), "drilled")), ("by", Literals.Vector(0, 0, 1)));
        var function = new Function("fn.lift", "lift", SchematiqList.Create(new FunctionInput("part", ValueKind.Group)), SchematiqList.Create(body));
        var call = N("fn.lift", ("part", Ref(Named(s, "feature")))).WithName("lifted");
        s = s with { Graph = s.Graph.Append(call) with { Functions = SchematiqList.Create(function) } };
        Assert.IsType<PartValue>(await Result(s, "lifted"));

        s = Commands.Rename(s, drilled.Id, "bored");
        Assert.Equal("bored", s.Graph[drilled.Id].Name);
        Assert.Equal(".bored", Steps(s.Graph[moved.Id].Arguments["shape"]));
        Assert.Equal(".drilled", Steps(s.Graph.Function("fn.lift")!.Body[0].Arguments["shape"]));
        Assert.Equal(body.Id, Assert.Single(s.Told!.Unfollowed).Node);
        var said = Telling.Text(s.Graph, Registry, s.Told!);
        Assert.Contains("1 input still says drilled where Swarf can't follow it to bored", said, StringComparison.Ordinal);
        Assert.Contains("rename it back to drilled", said, StringComparison.Ordinal);
        Assert.IsType<ErrorValue>(await Result(s, "lifted"));
    }

    [Fact]
    public void A_rename_that_every_path_follows_says_nothing_more()
    {
        var (s, drilled, _) = Feature();
        s = Commands.Rename(s, drilled.Id, "bored");
        Assert.Null(s.Told);
    }

    // A group kit holding a list pins of two named boxes; outside, moved takes the second by its number.
    private static (AppState State, Node Large, Node Moved) Kit()
    {
        var small = N("part.box", ("length", Mm(2)), ("width", Mm(2)), ("height", Mm(2))).WithName("small");
        var large = N("part.box", ("length", Mm(3)), ("width", Mm(3)), ("height", Mm(3))).WithName("large");
        var pins = N(Flow.List).WithBlocks(Block.Of("items", small, large)).WithName("pins");
        var kit = N(Flow.Group).WithBlocks(Block.Of("nodes", pins)).WithName("kit");
        var moved = N("op.move", ("shape", Path(Ref(kit), "pins", 1)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        return (AppState.Empty with { Graph = Graph.Of(kit, moved) }, large, moved);
    }

    [Fact]
    public async Task A_named_list_item_reached_by_its_number_is_untouched_by_its_rename_and_may_lose_its_name()
    {
        // A list's item is reached only by its number (a list's value is its items in order; kit.pins.large is
        // swarf.bad-path), so its name is no path's step.
        var (s, large, moved) = Kit();
        s = Commands.Rename(s, large.Id, "big");
        Assert.Equal("big", s.Graph[large.Id].Name);
        Assert.Equal(".pins[1]", Steps(s.Graph[moved.Id].Arguments["shape"]));
        Assert.Equal(27, Assert.IsType<PartValue>(await Result(s, "moved")).Part.Volume, 6);
        Assert.Null(s.Told);
        Assert.Null(Commands.CheckName(s.Graph, large.Id, ""));
        Assert.Empty(References.ByName(s.Graph, large.Id));
    }

    // feature, and two ifs passing it through; each of two nodes moves what its if gives by the name drilled.
    private static (AppState State, Node Drilled, Node ViaIf) ThroughIfs()
    {
        var (s, drilled, _) = Feature();
        var feature = Named(s, "feature");
        Node If(string name) => N(Flow.If, ("condition", new Literal(new BooleanValue(true))), ("from", Ref(feature))).WithBlocks(Block.Of("then"), Block.Of("else")).WithName(name);
        var cond = If("cond");
        var other = If("other");
        var viaif = N("op.move", ("shape", Path(Ref(cond), "drilled")), ("by", Literals.Vector(0, 0, 1))).WithName("viaif");
        var viaother = N("op.move", ("shape", Path(Ref(other), "drilled")), ("by", Literals.Vector(0, 0, 1))).WithName("viaother");
        return (s with { Graph = s.Graph.Append(cond).Append(other).Append(viaif).Append(viaother) }, drilled, viaif);
    }

    [Fact]
    public void What_was_left_is_said_of_the_rename_in_the_plural_and_not_carried_into_the_next_edit()
    {
        var (s, drilled, viaif) = ThroughIfs();
        s = Commands.Rename(s, drilled.Id, "bored");
        Assert.Contains("2 inputs still say drilled where Swarf can't follow them to bored", Telling.Text(s.Graph, Registry, s.Told!), StringComparison.Ordinal);

        // Mended as advised: the next edit says nothing of its own, and what the rename said isn't said again.
        s = Commands.SetArgument(s, viaif.Id, "shape", Path(Ref(Named(s, "cond")), "bored"));
        Assert.True(s.Told is null || Telling.Text(s.Graph, Registry, s.Told) is not { } said || !said.Contains("still say", StringComparison.Ordinal));
    }

    [Fact]
    public void A_functions_body_is_named_only_where_a_call_gives_it_the_renamed_nodes_group_or_what_cant_be_followed()
    {
        // Groups a and b each hold a drilled; lift moves its input's drilled and is called with b alone.
        var (s, _, _) = Feature();
        var feature = Named(s, "feature");
        var a = feature;
        var bDrilled = N("part.box", ("length", Mm(5)), ("width", Mm(5)), ("height", Mm(5))).WithName("drilled");
        var b = N(Flow.Group).WithBlocks(Block.Of("nodes", bDrilled)).WithName("b");
        var body = N("op.move", ("shape", Path(new Input("part"), "drilled")), ("by", Literals.Vector(0, 0, 1)));
        var function = new Function("fn.lift", "lift", SchematiqList.Create(new FunctionInput("part", ValueKind.Group)), SchematiqList.Create(body));
        var call = N("fn.lift", ("part", Ref(b))).WithName("lifted");
        s = s with { Graph = s.Graph.Append(b).Append(call) with { Functions = SchematiqList.Create(function) } };

        var renamedA = Commands.Rename(s, a.Block("nodes")!.Nodes.Single(n => n.Name == "drilled").Id, "bored");
        Assert.Null(renamedA.Told); // no call gives lift feature: nothing to say

        var renamedB = Commands.Rename(s, bDrilled.Id, "bored");
        Assert.Equal(body.Id, Assert.Single(renamedB.Told!.Unfollowed).Node);
    }

    [Fact]
    public void A_makers_rename_leaves_the_assistants_mark_on_a_node_whose_path_it_rewrote()
    {
        var (s, drilled, moved) = Feature();
        s = s with { Graph = s.Graph.Replace(s.Graph[moved.Id] with { ByAssistant = true }) };
        s = Commands.Rename(s, drilled.Id, "bored");
        Assert.Equal(".bored", Steps(s.Graph[moved.Id].Arguments["shape"]));
        Assert.True(s.Graph[moved.Id].ByAssistant);
    }
}
