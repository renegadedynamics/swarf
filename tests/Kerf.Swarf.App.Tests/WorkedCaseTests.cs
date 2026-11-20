using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The worked cases of docs/format-4.md that adding, deleting and duplicating touch (1 to 9, 11 and 12; pull request
/// F3b), each walked as the document walks it: the graph afterwards, and the exact words said or asked. Where an
/// operation is not yet what the document has (a Sketch has no plane until F11, so a sketch is put on a face by Place
/// on a face; a new Fillet still takes the top edges until F5; the made-by step is F14's), the case is walked with
/// what there is, and says so.
/// </summary>
public sealed class WorkedCaseTests
{
    private static readonly Registry Registry = Registry.Default;

    private static NodeReference Ref(NodeId id) => new(id);

    private static Literal Choice(string key) => new(new ChoiceValue(key));

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    // A plate 40 × 30 × 10 and a cylinder of radius 3 through it, where the defaults (a 10 mm cube, a cylinder as wide)
    // would cut the plate into pieces.
    private static AppState Sized(AppState s, string name) =>
        Named(s, name).Operation == "part.box"
            ? Commands.SetArgument(Commands.SetArgument(s, Id(s, name), "length", Mm(40)), Id(s, name), "width", Mm(30))
            : Commands.SetArgument(Commands.SetArgument(s, Id(s, name), "radius", Mm(3)), Id(s, name), "height", Mm(20));

    /// <summary>Adds a node of an operation at the end, named.</summary>
    private static AppState Add(AppState s, string operation, string? name = null)
    {
        s = Commands.AddNode(s with { Selected = null }, Registry, operation);
        return name is null ? s : Commands.Rename(s, s.Selected!.Value, name);
    }

    private static AppState AddAfter(AppState s, NodeId after, string operation) => Commands.AddNode(Commands.Select(s, after), Registry, operation);

    private static NodeId Id(AppState s, string name) => s.Graph.EveryNode().Single(n => n.Name == name).Id;

    private static Node Named(AppState s, string name) => s.Graph.EveryNode().Single(n => n.Name == name);

    private static string? Said(AppState s, bool asked = false) => s.Told is { } told ? Telling.Text(s.Graph, Registry, told, asked) : null;

    private static string Row(AppState s, string name) => NodeText.Describe(s.Graph, Registry, Named(s, name));

    private static Argument SolidOf(AppState s, string name, string parameter) => Assert.IsType<Call>(Named(s, name).Arguments[parameter]).Arguments["shape"];

    private static async Task<IReadOnlyDictionary<NodeId, Value>> Results(AppState s) =>
        await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);

    // Whatever an edit does, the graph can be saved and opened: nothing refers to what isn't there.
    private static AppState Saves(AppState s)
    {
        GraphFile.Read(GraphFile.Write(s.Graph));
        return s;
    }

    /// <summary>plate, fillet1 (of plate).</summary>
    private static AppState PlateAndFillet()
    {
        var s = Sized(Add(AppState.Empty, "part.box", "plate"), "plate");
        return Add(s, "op.fillet", "fillet1");
    }

    // ----- 1. A Number between a Box and its Fillet

    [Fact]
    public async Task Case_1_a_number_between_a_box_and_its_fillet_changes_nothing()
    {
        var s = PlateAndFillet();
        Assert.Equal("Fillet: top edges, 1 mm", Row(s, "fillet1")); // joined to the plate by the rail
        var before = await Results(s);

        s = Saves(AddAfter(s, Id(s, "plate"), "value.number"));
        Assert.Equal(["part.box", "value.number", "op.fillet"], s.Graph.Nodes.Select(n => n.Operation));
        // It has no base (D2, rule 5): nothing below changes. Today the Fillet would have been handed a number.
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "fillet1").Arguments["shape"]);
        Assert.Equal(Ref(Id(s, "plate")), SolidOf(s, "fillet1", "edges"));
        // No longer directly after the plate, so its row names its input.
        Assert.Equal("Fillet: plate, top edges of plate, 1 mm", Row(s, "fillet1"));
        // The number's result is used by nothing, and it isn't the last of its block: that is said (rule 4).
        Assert.Equal("Nothing uses number1.", Said(s));
        var after = await Results(s);
        Assert.Equal(((PartValue)before[Id(s, "fillet1")]).Part.Volume, ((PartValue)after[Id(s, "fillet1")]).Part.Volume, 9);
    }

    // ----- 2. A hole put into a chain, and 3. deleting that Cut

    private static AppState HoleInAChain()
    {
        var s = PlateAndFillet();
        s = AddAfter(s, Id(s, "plate"), "part.cylinder");
        s = Sized(s, "cylinder1");
        return AddAfter(s, Id(s, "cylinder1"), "op.cut");
    }

    [Fact]
    public void Case_2_a_hole_put_into_a_chain_takes_the_plates_place_below()
    {
        var s = PlateAndFillet();
        var graph = s.Graph;

        // Select plate, add a Cylinder: no base, nothing changes.
        s = Saves(AddAfter(s, Id(s, "plate"), "part.cylinder"));
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "fillet1").Arguments["shape"]);
        Assert.Equal("Nothing uses cylinder1.", Said(s));

        // Select the cylinder, add Cut. Its tool is the cylinder (rule 1); its target is the nearest solid above the tool
        // that isn't on the tool's chain: the chain is just the cylinder, so it's plate (rule 2).
        var beforeCut = s.Graph;
        s = Saves(AddAfter(s, Id(s, "cylinder1"), "op.cut"));
        var cut = Named(s, "cut1");
        Assert.Equal(Ref(Id(s, "cylinder1")), cut.Arguments["tool"]);
        Assert.Equal(Ref(Id(s, "plate")), cut.Arguments["target"]);
        // Cut's base is its target, so it takes plate's place below (rule 3): fillet1 is now of cut1.
        Assert.Equal(Ref(cut.Id), Named(s, "fillet1").Arguments["shape"]);
        Assert.Equal(Ref(cut.Id), SolidOf(s, "fillet1", "edges"));
        Assert.Equal("1 input now uses cut1: fillet1.", Said(s));
        Assert.Equal([Id(s, "fillet1")], s.Told!.Marked); // marked in its row until the next edit
        Assert.Equal("Cut: target plate", Row(s, "cut1")); // its tool is the node before: joined by the rail

        // One undo step; and two back to the start.
        Assert.Same(beforeCut, Commands.Undo(s).Graph);
        Assert.Equal("Nothing uses cylinder1.", Said(Commands.Undo(s))); // the account of the graph undo goes back to
        Assert.Same(graph, Commands.Undo(Commands.Undo(s)).Graph);
    }

    [Fact]
    public async Task Case_3_deleting_that_cut_is_asked_and_hands_fillet1_the_plate()
    {
        var s = HoleInAChain();
        var cut = Id(s, "cut1");
        var with = await Results(s);

        // fillet1 uses it, so it is asked. Its plain users take its base, the target, not its lead, the tool.
        var plan = Deleting.Plan(s.Graph, Registry, cut)!;
        Assert.True(plan.Asks);
        Assert.Equal("Delete cut1? fillet1 will round plate instead.", Deleting.Question(s.Graph, Registry, plan));

        var graph = s.Graph;
        s = Saves(Commands.DeleteNode(s, cut, Registry));
        Assert.Null(s.Graph.Find(cut));
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "fillet1").Arguments["shape"]);
        Assert.Equal(Ref(Id(s, "plate")), SolidOf(s, "fillet1", "edges"));
        // Afterwards: "nothing uses cylinder1." (What the question said isn't said again.)
        Assert.Equal("Nothing uses cylinder1.", Said(s, asked: true));
        // Unasked (the maker chose not to be asked again), all of it is said.
        Assert.Equal("1 input now uses plate: fillet1. Nothing uses cylinder1.", Said(s));
        Assert.Same(graph, Commands.Undo(s).Graph); // one step

        // The fillet is the plate's again: the hole's rim has gone from what it rounds.
        var without = await Results(s);
        Assert.True(((PartValue)without[Id(s, "fillet1")]).Part.Volume > ((PartValue)with[Id(s, "fillet1")]).Part.Volume);
    }

    // ----- 4. A Fillet added early, under a sketch on a face

    [Fact]
    public void Case_4_a_fillet_added_early_is_under_the_sketch_on_the_face_and_the_extrusion_joined_to_it()
    {
        // plate; boss, a sketch placed on plate's top face; part, an Extrude of it joined to target plate. (A Sketch takes
        // its plane with F11; until then the sketch is put on the face by Place on a face, whose face is the input.)
        var s = Add(AppState.Empty, "part.box", "plate");
        s = Add(s, "sketch.drawn", "outline");
        s = Add(s, "sketch.on-face", "boss");
        s = Commands.SetArgument(s, Id(s, "boss"), "face", Selectors.Inline(SelectorOf.Faces, Selectors.Top, Ref(Id(s, "plate"))), Registry);
        s = Add(s, "op.extrude-sketch", "part");
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "part").Arguments["target"]); // joined to the solid its sketch is on (C22)
        Assert.Equal(Choice("join"), Named(s, "part").Arguments["result"]);

        // Select plate, add Fillet. It is of plate, and that is its base.
        s = Saves(AddAfter(s, Id(s, "plate"), "op.fillet"));
        var fillet = Named(s, "fillet1");
        Assert.Equal(Ref(Id(s, "plate")), fillet.Arguments["shape"]);
        // Below it, every plain reference to plate changes: the solid of boss's face, and part's target.
        Assert.Equal(Ref(fillet.Id), SolidOf(s, "boss", "face"));
        Assert.Equal(Ref(fillet.Id), Named(s, "part").Arguments["target"]);
        Assert.Equal("2 inputs now use fillet1: boss's face, part's target.", Said(s));
        Assert.Equal([Id(s, "boss"), Id(s, "part")], s.Told!.Marked);
    }

    // ----- 5. A Fillet on the tool

    [Fact]
    public void Case_5_a_fillet_on_the_tool_changes_the_cuts_tool_and_not_its_target()
    {
        // plate, cylinder1, cut1 (target plate, tool cylinder1): as a new Cut makes it.
        var s = Add(AppState.Empty, "part.box", "plate");
        s = Add(s, "part.cylinder", "cylinder1");
        s = Add(s, "op.cut", "cut1");
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "cut1").Arguments["target"]);
        Assert.Equal(Ref(Id(s, "cylinder1")), Named(s, "cut1").Arguments["tool"]);
        Assert.Null(Said(s)); // built at the end, in the order makers build in: nothing to say

        s = Saves(AddAfter(s, Id(s, "cylinder1"), "op.fillet"));
        Assert.Equal(Ref(Id(s, "cylinder1")), Named(s, "fillet1").Arguments["shape"]);
        Assert.Equal(Ref(Id(s, "fillet1")), Named(s, "cut1").Arguments["tool"]);
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "cut1").Arguments["target"]); // not touched
        Assert.Equal("1 input now uses fillet1: cut1.", Said(s));
    }

    // ----- 6. Two branches off one plate, on purpose

    [Fact]
    public void Case_6_both_branches_off_the_plate_change_and_one_can_be_put_back()
    {
        // plate; fillet1 (of plate); far below, mirror1 (shape plate), the maker having gone back to the plain plate.
        var s = PlateAndFillet();
        s = Add(s, "op.move");
        s = Add(s, "op.mirror", "mirror1");
        s = Commands.SetArgument(s, Id(s, "mirror1"), "result", Choice("new"));
        s = Commands.SetArgument(s, Id(s, "mirror1"), "shape", Ref(Id(s, "plate")));

        // Select plate, add Chamfer. Both change, and that is said by name.
        s = Saves(AddAfter(s, Id(s, "plate"), "op.chamfer"));
        var chamfer = Id(s, "chamfer1");
        Assert.Equal(Ref(chamfer), Named(s, "fillet1").Arguments["shape"]);
        Assert.Equal(Ref(chamfer), Named(s, "mirror1").Arguments["shape"]);
        Assert.Equal("2 inputs now use chamfer1: fillet1, mirror1.", Said(s));

        // To keep mirror1 on the plain plate the maker puts that one back from the message.
        var labels = Telling.Labels(s.Graph, Registry, s.Told!.Changes);
        Assert.Equal(["fillet1", "mirror1"], labels.Select(l => l.Label));
        var mirror = labels[1];
        var changed = s.Graph;
        s = Saves(Commands.PutBack(s, Registry, mirror.Changes[0].Node, [.. mirror.Changes.Select(c => c.Parameter)]));
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "mirror1").Arguments["shape"]);
        Assert.Equal(Ref(chamfer), Named(s, "fillet1").Arguments["shape"]); // the other stays
        Assert.Equal("1 input now uses chamfer1: fillet1.", Said(s));
        Assert.Same(changed, Commands.Undo(s).Graph); // putting back is a step of its own
    }

    // ----- 7. A target the tool refers to

    [Fact]
    public void Case_7_a_solid_the_tool_merely_refers_to_is_a_fine_target()
    {
        // plate; boss, a sketch on plate's face; post, an Extrude of boss making a new solid; add Join after post.
        var s = Add(AppState.Empty, "part.box", "plate");
        s = Add(s, "sketch.drawn", "outline");
        s = Add(s, "sketch.on-face", "boss");
        s = Commands.SetArgument(s, Id(s, "boss"), "face", Selectors.Inline(SelectorOf.Faces, Selectors.Top, Ref(Id(s, "plate"))), Registry);
        s = Add(s, "op.extrude-sketch", "post");
        s = Commands.SetArgument(s, Id(s, "post"), "result", Choice("new"));

        // The tool is post. Post's chain is post alone (a new solid has no base), so plate isn't left out.
        s = Saves(Add(s, "op.join", "join1"));
        Assert.Equal(Ref(Id(s, "post")), Named(s, "join1").Arguments["tool"]);
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "join1").Arguments["target"]);
    }

    [Fact]
    public void Case_7_a_moved_cylinder_is_on_its_own_chain_and_the_target_is_the_plate_above_them()
    {
        // cylinder1, moved1 (shape cylinder1), then Cut: the chain is moved1 and cylinder1, both left out.
        var s = Add(AppState.Empty, "part.box", "plate");
        s = Add(s, "part.cylinder", "cylinder1");
        s = Add(s, "op.move", "moved1");
        s = Saves(Add(s, "op.cut", "cut1"));
        Assert.Equal(Ref(Id(s, "moved1")), Named(s, "cut1").Arguments["tool"]);
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "cut1").Arguments["target"]);
        var (nodes, _) = Chains.ChainOf(s.Graph, Registry, Ref(Id(s, "moved1")));
        Assert.True(nodes.SetEquals([Id(s, "moved1"), Id(s, "cylinder1")]));
    }

    [Fact]
    public void Case_7_with_no_solid_above_the_tool_the_target_is_left_missing_and_swap_puts_it_the_other_way()
    {
        // A plate and nothing else, then Cut: the plate is taken as the tool, and there is no solid above it. The Cut
        // says what it needs; the inspector's Swap makes the plate the target.
        var s = Add(AppState.Empty, "part.box", "plate");
        s = Add(s, "op.cut", "cut1");
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "cut1").Arguments["tool"]);
        Assert.False(Named(s, "cut1").Arguments.ContainsKey("target"));

        var before = s.Graph;
        s = Saves(Commands.Swap(s, Registry, Id(s, "cut1")));
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "cut1").Arguments["target"]);
        Assert.False(Named(s, "cut1").Arguments.ContainsKey("tool"));
        Assert.Same(before, Commands.Undo(s).Graph);
        Assert.Same(s, Commands.Swap(s, Registry, Id(s, "plate"))); // a Box has nothing to swap
    }

    // ----- 8. A new Fillet takes its place at once

    [Fact]
    public async Task Case_8_a_new_fillet_takes_cut1s_place_below_at_once_and_the_nodes_below_work_on_it()
    {
        // (That it rounds nothing until edges are picked is D7, with F5: a new Fillet still takes the top edges.)
        var s = Sized(Add(AppState.Empty, "part.box", "plate"), "plate");
        s = Sized(Add(s, "part.cylinder", "cylinder1"), "cylinder1");
        s = Add(s, "op.cut", "cut1");
        s = Add(s, "op.move", "moved1");
        Assert.Equal(Ref(Id(s, "cut1")), Named(s, "moved1").Arguments["shape"]);

        s = Saves(AddAfter(s, Id(s, "cut1"), "op.fillet"));
        Assert.Equal(Ref(Id(s, "cut1")), Named(s, "fillet1").Arguments["shape"]);
        Assert.Equal(Ref(Id(s, "cut1")), SolidOf(s, "fillet1", "edges")); // its edges are its own solid's
        Assert.Equal(Ref(Id(s, "fillet1")), Named(s, "moved1").Arguments["shape"]);
        Assert.Equal("1 input now uses fillet1: moved1.", Said(s));
        var results = await Results(s);
        Assert.IsType<PartValue>(results[Id(s, "moved1")]); // the fillet appears here and in everything below
    }

    // ----- 9. The first node of a block

    [Fact]
    public void Case_9_in_an_empty_group_the_search_for_a_lead_walks_outwards_to_the_nearest_solid()
    {
        // A box, a number, and a group in a group: the number is stepped over, and both groups walked out of.
        var s = Add(AppState.Empty, "part.box", "plate");
        s = Add(s, "value.number", "gap");
        s = Add(s, "value.group", "outer");
        s = Commands.AddInto(s, Registry, "value.group", Id(s, "outer"), "nodes");
        var inner = s.Selected!.Value;
        s = Saves(Commands.AddInto(s, Registry, "op.fillet", inner, "nodes"));
        var fillet = s.Graph[s.Selected!.Value];
        Assert.Equal(Ref(Id(s, "plate")), fillet.Arguments["shape"]);
        Assert.Equal(Ref(Id(s, "plate")), Assert.IsType<Call>(fillet.Arguments["edges"]).Arguments["shape"]);
        Assert.False(Named(s, "outer").Arguments.ContainsKey("from")); // a group has no From
    }

    [Fact]
    public void Case_9_in_a_loops_body_the_lead_is_the_loop_and_later_nodes_that_worked_on_the_running_result_work_on_the_fillet()
    {
        var s = Add(AppState.Empty, "part.box", "plate");
        s = Add(s, "flow.repeat", "loop1");
        var loop = Id(s, "loop1");
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "loop1").Arguments["from"]);

        // The body: a number, then a move of the running result.
        s = Commands.AddInto(s, Registry, "value.number", loop, "body");
        var number = s.Selected!.Value;
        s = Commands.AddInto(s, Registry, "op.move", loop, "body");
        // The last node of the body is what each pass gives: said, and the node named, as the message names it.
        Assert.Equal("Each pass of loop1 now gives moved1.", Said(s));
        Assert.Equal(Ref(loop), Named(s, "moved1").Arguments["shape"]); // the number is stepped over: the loop itself

        // A Fillet after the number: its lead is the loop, meaning its running result, and that is its base; the move
        // below, which worked on the running result, now works on the fillet.
        s = Saves(AddAfter(s, number, "op.fillet"));
        Assert.Equal(Ref(loop), Named(s, "fillet1").Arguments["shape"]);
        Assert.Equal(Ref(Id(s, "fillet1")), Named(s, "moved1").Arguments["shape"]);
        Assert.Equal("1 input now uses fillet1: moved1.", Said(s));
        Assert.Equal(Ref(Id(s, "plate")), Named(s, "loop1").Arguments["from"]); // outside the block: never changed
    }

    [Theory]
    [InlineData("flow.if", "then", "if1's then branch now gives fillet1.")]
    [InlineData("flow.switch", "default", "switch1's default now gives fillet1.")]
    [InlineData("flow.repeat", "body", "Each pass of repeat1 now gives fillet1.")]
    [InlineData("flow.while", "condition", "while1's condition is now fillet1.")]
    public void Case_9_in_a_branch_the_lead_is_the_owner_and_what_the_owner_now_gives_is_said(string flow, string block, string said)
    {
        var s = Add(AppState.Empty, "part.box", "plate");
        s = Add(s, flow, Registry[flow].NameStem + "1");
        var owner = s.Selected!.Value;
        s = Saves(Commands.AddInto(s, Registry, "op.fillet", owner, block));
        Assert.Equal(Ref(owner), Named(s, "fillet1").Arguments["shape"]);
        // The last node of a block is its owner's result: adding one changes what the owner gives, and that is said.
        Assert.Equal(said, Said(s));
    }

    [Fact]
    public void Case_9_in_a_functions_body_the_lead_is_the_functions_first_input_if_that_is_a_solid()
    {
        var s = Commands.NewFunction(AppState.Empty, "Round");
        s = Saves(Commands.AddNode(s, Registry, "op.fillet"));
        var fillet = Tree.Nodes(s)[0];
        Assert.Equal(new Input("shape"), fillet.Arguments["shape"]);
        Assert.Equal(new Input("shape"), Assert.IsType<Call>(fillet.Arguments["edges"]).Arguments["shape"]);
        Assert.Equal("Round now gives fillet1.", Said(s)); // a function's last node is what every call of it gives

        // A second node, and then one put between them: it takes the first's place for the one below.
        s = Commands.AddNode(s, Registry, "op.move");
        Assert.Equal(Ref(fillet.Id), Tree.Nodes(s)[1].Arguments["shape"]);
        s = Saves(AddAfter(s, fillet.Id, "op.chamfer"));
        Assert.Equal(Ref(Tree.Nodes(s)[1].Id), Tree.Nodes(s)[2].Arguments["shape"]);

        // With an input that isn't a solid, nothing fits: the lead is left missing, and the node says what it needs.
        var numbers = Commands.NewFunction(AppState.Empty, "Twice");
        numbers = Commands.SetFunction(numbers, numbers.Graph.Functions[0] with { Inputs = [new FunctionInput("x", ValueKind.Number, Dimension.Length)] });
        numbers = Commands.AddNode(numbers, Registry, "op.fillet");
        Assert.False(Tree.Nodes(numbers)[0].Arguments.ContainsKey("shape"));
        Assert.False(Tree.Nodes(numbers)[0].Arguments.ContainsKey("edges"));
    }

    // ----- 11. A selector when a step is added

    [Fact]
    public void Case_11_a_selectors_solid_follows_an_added_step_and_its_rule_and_what_it_selected_do_not()
    {
        // cut1; fillet1, whose edges are a selector of cut1 with what it selected when made. Add a Chamfer after cut1:
        // fillet1's solid becomes chamfer1; the rule, and what it selected, are left exactly as they were, so a selection
        // that now differs warns (C14). (The made-by step, which names its node and so makes this an error, is F14's:
        // there is no step that names a node yet. When there is, the node it names is not changed here: only the solid.)
        var s = Add(AppState.Empty, "part.box", "plate");
        s = Add(s, "part.cylinder", "cylinder1");
        s = Add(s, "op.cut", "cut1");
        s = Add(s, "op.fillet", "fillet1");
        var steps = SelectorSteps.Parse(".Where(GeomType.Circle)");
        s = Commands.SetSteps(s, Id(s, "fillet1"), "edges", steps, "n=2;t=Circle");
        var before = Assert.IsType<Call>(Named(s, "fillet1").Arguments["edges"]);

        s = Saves(AddAfter(s, Id(s, "cut1"), "op.chamfer"));
        var after = Assert.IsType<Call>(Named(s, "fillet1").Arguments["edges"]);
        Assert.Equal(Ref(Id(s, "chamfer1")), after.Arguments["shape"]);
        Assert.Equal(before.Arguments["steps"], after.Arguments["steps"]);
        Assert.Equal(before.Arguments["fingerprint"], after.Arguments["fingerprint"]);
        Assert.Equal("1 input now uses chamfer1: fillet1.", Said(s));
    }

    // ----- 12. Duplicating a loop

    [Fact]
    public async Task Case_12_duplicating_a_loop_points_its_bodys_references_into_the_copy()
    {
        // A Repeat named holes whose body has hole, a Cut of the running result, placed by the loop's variable.
        var plate = Node.Create("part.box", 1, ("length", Mm(60)), ("width", Mm(20)), ("height", Mm(5))).WithName("plate");
        var loop = Node.Create(Flow.Repeat, 1, ("count", new Literal(new NumberValue(3, Dimension.None))), ("from", Ref(plate.Id))).WithName("holes");
        var pitch = new Call("math.multiply", 1, Node.Args(("a", new LoopVariable(loop.Id)), ("b", Mm(10))));
        var at = Node.Create("value.vector", 1, ("x", pitch)).WithName("at");
        var tool = Node.Create("part.cylinder", 1, ("radius", Mm(2)), ("height", Mm(20)));
        var placed = Node.Create("op.move", 1, ("shape", Ref(tool.Id)), ("by", Ref(at.Id)));
        var hole = Node.Create("op.cut", 1, ("target", Ref(loop.Id)), ("tool", Ref(placed.Id))).WithName("hole") with { ByAssistant = true };
        var s = AppState.Empty with { Graph = Graph.Of(plate, loop.WithBlocks(Block.Of("body", at, tool, placed, hole))) };
        var graph = s.Graph;

        s = Saves(Commands.Duplicate(s, Registry, loop.Id));
        Assert.Equal(["plate", "holes", "holes2"], s.Graph.Nodes.Select(n => n.Name)); // directly below the original
        var copy = s.Graph.Nodes[2];
        Assert.Equal(copy.Id, s.Selected);
        Assert.NotEqual(loop.Id, copy.Id);
        var body = copy.Blocks[0].Nodes;
        Assert.Equal(4, body.Count);
        Assert.Empty(body.Select(n => n.Id).Intersect([at.Id, tool.Id, placed.Id, hole.Id])); // every node has a new id

        // The copy's From is what the original's is; its body's references to its owner and to the variable point to
        // the copy; references inside the body follow by id.
        Assert.Equal(Ref(plate.Id), copy.Arguments["from"]);
        Assert.Equal(new LoopVariable(copy.Id), Assert.IsType<Call>(body[0].Arguments["x"]).Arguments["a"]);
        Assert.Equal(Ref(body[1].Id), body[2].Arguments["shape"]);
        Assert.Equal(Ref(body[0].Id), body[2].Arguments["by"]);
        Assert.Equal(Ref(copy.Id), body[3].Arguments["target"]);
        Assert.Equal(Ref(body[2].Id), body[3].Arguments["tool"]);

        // hole, which shares the names around the loop, becomes hole2 (and at, at2); the unnamed stay unnamed.
        Assert.Equal(["at2", null, null, "hole2"], body.Select(n => n.Name));
        Assert.False(body[3].ByAssistant); // the assistant's marks aren't copied
        Assert.Null(Said(s)); // the copy is the last node: nothing takes it, and there is nothing to say

        // The original is untouched, the copy gives the same as it, and it is one undo step.
        Assert.Same(graph.Nodes[1], s.Graph.Nodes[1]);
        var results = await Results(s);
        Assert.Equal(((PartValue)results[loop.Id]).Part.Volume, ((PartValue)results[copy.Id]).Part.Volume, 9);
        Assert.Same(graph, Commands.Undo(s).Graph);
    }
}
