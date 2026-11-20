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
/// Deleting and duplicating (D2 of docs/format-4.md; pull request F3b), beyond the document's worked cases: what a
/// delete does with each kind of use, and that no reference to what was deleted is ever left; the last node of a block,
/// whose owner's result it is (the review of F3a); a list's items, reached by their places; and what a copy keeps and
/// what it gets of its own.
/// </summary>
public sealed class DeleteAndDuplicateTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Literal Plain(double x) => new(new NumberValue(x, Dimension.None));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private static Node Box(string name) => N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName(name);

    private static Selector TopEdges(Argument of) => Selectors.Make(Selects.Edges, Selectors.Top, of);

    private static AppState Of(params Node[] nodes) => AppState.Empty with { Graph = Graph.Of(nodes) };

    private static Node Named(AppState s, string name) => s.Graph.EveryNode().Single(n => n.Name == name);

    private static string Question(AppState s, Node node) => Deleting.Question(s.Graph, Registry, Deleting.Plan(s.Graph, Registry, node.Id)!);

    private static string? Said(AppState s, bool asked = false) => s.Told is { } told ? Telling.Text(s.Graph, Registry, told, asked) : null;

    // Whatever an edit does, the graph can be saved and opened: nothing refers to what isn't there.
    private static AppState Saves(AppState s)
    {
        GraphFile.Read(GraphFile.Write(s.Graph));
        return s;
    }

    // ----- Delete: nothing uses it

    [Fact]
    public void A_node_nothing_uses_is_deleted_at_once_and_nothing_is_said()
    {
        var plate = Box("plate");
        var spare = Box("spare");
        var moved = N("op.move", ("shape", Ref(plate)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var s = Of(plate, spare, moved);
        Assert.False(Deleting.Plan(s.Graph, Registry, spare.Id)!.Asks);
        var after = Saves(Commands.DeleteNode(s, spare.Id, Registry));
        Assert.Null(after.Told);
        Assert.Equal(["plate", "moved"], after.Graph.Nodes.Select(n => n.Name));

        // The last node of the graph is used by nothing either: its result was the graph's, and the node before is now.
        Assert.False(Deleting.Plan(s.Graph, Registry, moved.Id)!.Asks);
    }

    // ----- Delete: every kind of use

    [Fact]
    public async Task Each_use_is_handed_the_base_or_left_missing_and_none_refers_to_the_deleted_node()
    {
        // rounded, a fillet of plate, used: plainly (a move's shape), by a selector (an extrusion's faces), as a target,
        // and as an if's From. Each of those takes plate, its base.
        var plate = Box("plate");
        var rounded = N("op.fillet", ("edges", TopEdges(Ref(plate))), ("radius", Mm(1))).WithName("rounded");
        var moved = N("op.move", ("shape", Ref(rounded)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var raised = N("op.extrude", ("profile", Selectors.Make(Selects.Faces, Selectors.Top, Ref(rounded))), ("distance", Mm(2)),
                       ("result", new Literal(new ChoiceValue("join"))), ("target", Ref(rounded))).WithName("raised");
        var choice = N(Flow.If, ("condition", new Literal(new BooleanValue(true))), ("from", Ref(rounded))).WithName("choice")
            .WithBlocks(Block.Of("then"), Block.Of("else"));
        var s = Of(plate, rounded, moved, raised, choice);
        Assert.Equal("Delete rounded? moved will move plate instead; raised's profile will be top faces of plate instead; raised's target will be plate instead; " +
                     "choice's from will be plate instead.", Question(s, rounded));

        s = Saves(Commands.DeleteNode(s, rounded.Id, Registry));
        Assert.Equal(Ref(plate), Named(s, "moved").Arguments["shape"]);
        Assert.Equal(Ref(plate), Sel.Of(Named(s, "raised"), "profile"));
        Assert.Equal(Ref(plate), Named(s, "raised").Arguments["target"]);
        Assert.Equal(Ref(plate), Named(s, "choice").Arguments["from"]);
        Assert.Equal("4 inputs now use plate: moved, raised, raised's target, choice.", Said(s));
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        Assert.All(s.Graph.Nodes, n => Assert.False(results[n.Id] is ErrorValue));
    }

    [Fact]
    public async Task A_path_an_expression_a_vectors_number_and_a_count_are_left_missing_each_saying_what_it_was()
    {
        // sizes, a group, used by paths in a box's size, in a sum, in one number of a vector, and as a loop's count.
        var sizes = N(Flow.Group).WithName("sizes").WithBlocks(Block.Of("nodes",
            N("value.number", ("value", Mm(40))).WithName("width"),
            N("value.number", ("value", Plain(3)), ("kind", new Literal(new ChoiceValue("number")))).WithName("count")));
        Argument Of(string name) => new PathReference(Ref(sizes), [new NameStep(name)]);
        var plate = N("part.box", ("length", Of("width")), ("width", new Call("math.add", 1, Node.Args(("a", Of("width")), ("b", Mm(5))))), ("height", Mm(10)))
            .WithName("plate");
        var block = Box("block");
        var moved = N("op.move", ("shape", Ref(block)), ("by", Literals.Vector(Of("width"), Mm(0), Mm(2)))).WithName("moved");
        var loop = N(Flow.Repeat, ("count", Of("count")), ("from", Ref(block))).WithName("loop").WithBlocks(Block.Of("body"));
        var s = AppState.Empty with { Graph = Graph.Of(sizes, plate, block, moved, loop) };

        Assert.Equal("Delete sizes? plate's length will be missing (it was sizes.width); plate's width will be missing; " +
                     "moved's by will be missing; loop's count will be missing (it was sizes.count).", Question(s, sizes));
        s = Saves(Commands.DeleteNode(s, sizes.Id, Registry));

        // A path into it: its named value, which nothing else can stand for.
        Assert.Equal(new Missing("sizes.width", "sizes"), Named(s, "plate").Arguments["length"]);
        // A sum is one input, kept or taken whole.
        Assert.Equal(new Missing("sizes.width + 5 mm", "sizes"), Named(s, "plate").Arguments["width"]);
        // A vector keeps its other numbers.
        var by = Assert.IsType<Call>(Named(s, "moved").Arguments["by"]);
        Assert.Equal(new Missing("sizes.width", "sizes"), by.Arguments["x"]);
        Assert.Equal(Mm(2), by.Arguments["z"]);
        Assert.Equal(new Missing("sizes.count", "sizes"), Named(s, "loop").Arguments["count"]);
        Assert.Equal("4 inputs are missing, as sizes was deleted: plate's length, plate's width, moved's by, loop's count.", Said(s));
        Assert.Equal([Named(s, "plate").Id, Named(s, "moved").Id, Named(s, "loop").Id], s.Told!.Marked);

        // Never the defaults: the box isn't 10 mm long, nor the loop three passes. Each says what it needs.
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        Assert.Equal("Length needs a length: sizes was deleted.", Assert.IsType<ErrorValue>(results[Named(s, "plate").Id]).Message);
        Assert.Equal("X needs a length: sizes was deleted.", Assert.IsType<ErrorValue>(results[Named(s, "moved").Id]).Message);
        Assert.Equal("Count needs a plain number: sizes was deleted.", Assert.IsType<ErrorValue>(results[Named(s, "loop").Id]).Message);
    }

    [Fact]
    public void A_use_the_base_doesnt_fit_is_left_missing()
    {
        // top, a selector node of plate's faces, used by an extrusion. A selector node has no base, so the extrusion's
        // faces are left missing: it is not handed the plate, which isn't faces.
        var plate = Box("plate");
        var top = N("select.faces", ("select", Sel.Faces(Ref(plate), ".GroupBy(Axis.Z).Last()"))).WithName("top");
        var raised = N("op.extrude", ("profile", Ref(top)), ("distance", Mm(2))).WithName("raised");
        var s = Of(plate, top, raised);
        Assert.Equal("Delete top? raised's profile will be missing.", Question(s, top));
        s = Saves(Commands.DeleteNode(s, top.Id, Registry));
        Assert.False(Named(s, "raised").Arguments.ContainsKey("faces"));

        // A Hole's points, handed on from a move of them: a sketch fits. Its solid is another input, and untouched.
        var points = N("sketch.drawn").WithName("points");
        var shifted = N("op.move", ("shape", Ref(points)), ("by", Literals.Vector(1, 0, 0))).WithName("shifted");
        var holes = N("op.hole", ("sketch", Ref(shifted)), ("shape", Ref(plate))).WithName("holes");
        s = Of(plate, points, shifted, holes);
        Assert.Equal("Delete shifted? holes's points will be points instead.", Question(s, shifted));
        s = Saves(Commands.DeleteNode(s, shifted.Id, Registry));
        Assert.Equal(Ref(points), Named(s, "holes").Arguments["sketch"]);
        Assert.Equal(Ref(plate), Named(s, "holes").Arguments["shape"]);
    }

    [Fact]
    public void A_feature_that_joined_hands_on_its_target_and_one_that_made_a_new_solid_hands_on_nothing()
    {
        var plate = Box("plate");
        Node Raised(string result) => N("op.extrude", ("profile", Selectors.Make(Selects.Faces, Selectors.Top, Ref(plate))), ("distance", Mm(2)),
                                        ("result", new Literal(new ChoiceValue(result))), ("target", Ref(plate))).WithName("raised");
        Node Moved(Node of) => N("op.move", ("shape", Ref(of)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");

        var joined = Raised("join");
        var s = Of(plate, joined, Moved(joined));
        Assert.Equal("Delete raised? moved will move plate instead.", Question(s, joined));
        Assert.Equal(Ref(plate), Named(Commands.DeleteNode(s, joined.Id, Registry), "moved").Arguments["shape"]);

        // A new solid is not a later version of the plate: the move has nothing to move.
        var alone = Raised("new");
        s = Of(plate, alone, Moved(alone));
        Assert.Equal("Delete raised? moved will have nothing to move.", Question(s, alone));
        Assert.False(Named(Saves(Commands.DeleteNode(s, alone.Id, Registry)), "moved").Arguments.ContainsKey("shape"));
    }

    [Fact]
    public void In_a_loops_body_a_deleted_steps_users_are_handed_the_running_result_it_worked_on()
    {
        var plate = Box("plate");
        var loop = N(Flow.Repeat, ("count", Plain(2)), ("from", Ref(plate))).WithName("loop");
        var eased = N("op.fillet", ("edges", TopEdges(Ref(loop))), ("radius", Mm(1))).WithName("eased");
        var moved = N("op.move", ("shape", Ref(eased)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var s = Of(plate, loop.WithBlocks(Block.Of("body", eased, moved)));
        Assert.Equal("Delete eased? moved will move loop's running result instead.", Question(s, eased));
        s = Saves(Commands.DeleteNode(s, eased.Id, Registry));
        Assert.Equal(Ref(loop), Named(s, "moved").Arguments["shape"]); // the loop, from inside it: its running result

        // And in a function's body, the function's input.
        var round = N("op.fillet", ("edges", TopEdges(new Input("shape"))), ("radius", Mm(1))).WithName("round");
        var shift = N("op.move", ("shape", Ref(round)), ("by", Literals.Vector(1, 0, 0))).WithName("shift");
        var function = new Function("fn.f", "F", [new FunctionInput("shape", ValueKind.Part)], [round, shift]);
        s = AppState.Empty with { Graph = Graph.Empty with { Functions = [function] }, Editing = function.Id };
        s = Saves(Commands.DeleteNode(s, round.Id, Registry));
        Assert.Equal(new Input("shape"), Named(s, "shift").Arguments["shape"]);
    }

    // ----- The last node of a block: its owner's result

    [Fact]
    public async Task Deleting_a_branchs_only_node_is_asked_since_the_if_then_gives_what_it_is_given()
    {
        // The review's case: nothing uses the fillet, by any reference, and deleting it makes the If give the
        // unfilleted plate, to everything that uses the If.
        var plate = Box("plate");
        var choice = N(Flow.If, ("condition", new Literal(new BooleanValue(true))), ("from", Ref(plate))).WithName("eased");
        var fillet = N("op.fillet", ("edges", TopEdges(Ref(choice))), ("radius", Mm(2))).WithName("fillet1");
        var moved = N("op.move", ("shape", Ref(choice)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var s = Of(plate, choice.WithBlocks(Block.Of("then", fillet), Block.Of("else")), moved);
        var before = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);

        var plan = Deleting.Plan(s.Graph, Registry, fillet.Id)!;
        Assert.True(plan.Asks);
        Assert.Equal("Delete fillet1? eased's then branch will give what eased is given (plate) instead.", Deleting.Question(s.Graph, Registry, plan));
        s = Saves(Commands.DeleteNode(s, fillet.Id, Registry));
        Assert.Equal("eased's then branch now gives what eased is given (plate).", Said(s));
        var after = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        Assert.True(((PartValue)after[moved.Id]).Part.Volume > ((PartValue)before[moved.Id]).Part.Volume); // which is why it is asked
    }

    [Fact]
    public void Deleting_the_last_of_several_names_the_node_the_owner_then_gives()
    {
        var plate = Box("plate");
        var loop = N(Flow.Repeat, ("count", Plain(2)), ("from", Ref(plate))).WithName("loop");
        var first = N("op.move", ("shape", Ref(loop)), ("by", Literals.Vector(1, 0, 0))).WithName("first");
        var second = N("op.move", ("shape", Ref(first)), ("by", Literals.Vector(1, 0, 0))).WithName("second");
        var s = Of(plate, loop.WithBlocks(Block.Of("body", first, second)));
        Assert.Equal("Delete second? each pass of loop will give first instead.", Question(s, second));
        Assert.False(Deleting.Plan(s.Graph, Registry, plate.Id) is null);

        // Not the last: the loop gives what it gave, and second is handed what first moved.
        Assert.Equal("Delete first? second will move loop's running result instead.", Question(s, first));
    }

    [Fact]
    public void A_groups_shape_and_a_functions_last_node_are_asked_about_too()
    {
        var blank = Box("blank");
        var rounded = N("op.fillet", ("edges", TopEdges(Ref(blank))), ("radius", Mm(1))).WithName("rounded");
        var gap = N("value.number", ("value", Mm(2))).WithName("gap");
        var lid = N(Flow.Group).WithName("lid").WithBlocks(Block.Of("nodes", blank, rounded, gap));
        var s = Of(lid);
        // The group's shape is its last node that makes one: the fillet, not the number after it.
        Assert.Equal("Delete rounded? lid's shape will be blank instead.", Question(s, rounded));
        Assert.False(Deleting.Plan(s.Graph, Registry, gap.Id)!.Asks); // a number isn't the shape, and nothing uses it
        var only = Of(N(Flow.Group).WithName("lid").WithBlocks(Block.Of("nodes", blank)));
        Assert.Equal("Delete blank? lid will have no shape.", Question(only, blank));

        var round = N("op.fillet", ("edges", TopEdges(new Input("shape"))), ("radius", Mm(1))).WithName("round");
        var shift = N("op.move", ("shape", Ref(round)), ("by", Literals.Vector(1, 0, 0))).WithName("shift");
        var function = new Function("fn.f", "Ease", [new FunctionInput("shape", ValueKind.Part)], [round, shift]);
        s = AppState.Empty with { Graph = Graph.Empty with { Functions = [function] }, Editing = function.Id };
        Assert.Equal("Delete shift? Ease will give round instead.", Question(s, shift));
    }

    // ----- A list: its items are reached by their places

    [Fact]
    public void Deleting_a_lists_item_is_asked_and_the_items_after_it_are_still_reached()
    {
        var a = Box("a");
        var b = Box("b");
        var c = Box("c");
        var parts = N(Flow.List).WithName("parts").WithBlocks(Block.Of("items", a, b, c));
        Argument Item(int i) => new PathReference(Ref(parts), [new IndexStep(i)]);
        var usesB = N("op.move", ("shape", Item(1)), ("by", Literals.Vector(1, 0, 0))).WithName("usesB");
        var usesC = N("op.move", ("shape", Item(2)), ("by", Literals.Vector(1, 0, 0))).WithName("usesC");
        var s = Of(parts, usesB, usesC);

        // Nothing uses a by name, but it is an item: the list changes, and parts[1] and parts[2] would mean other items.
        Assert.Equal("Delete a? parts will have 2 items.", Question(s, a));
        var after = Saves(Commands.DeleteNode(s, a.Id, Registry));
        Assert.Equal(Item(0), Named(after, "usesB").Arguments["shape"]); // still b
        Assert.Equal(Item(1), Named(after, "usesC").Arguments["shape"]); // still c
        Assert.DoesNotContain(References.Changed(s.Graph, after.Graph), id => id != parts.Id); // only the list uses something different

        // Deleting b: usesB is left missing (a Box has no base), and usesC still reaches c.
        Assert.Equal("Delete b? usesB will have nothing to move; parts will have 2 items.", Question(s, b));
        after = Saves(Commands.DeleteNode(s, b.Id, Registry));
        Assert.False(Named(after, "usesB").Arguments.ContainsKey("shape"));
        Assert.Equal(Item(1), Named(after, "usesC").Arguments["shape"]);
    }

    [Fact]
    public void Adding_to_a_list_is_said_and_the_items_after_it_are_still_reached()
    {
        var a = Box("a");
        var b = Box("b");
        var parts = N(Flow.List).WithName("parts").WithBlocks(Block.Of("items", a, b));
        var usesB = N("op.move", ("shape", new PathReference(Ref(parts), [new IndexStep(1)])), ("by", Literals.Vector(1, 0, 0))).WithName("usesB");
        var s = Of(parts, usesB);
        var after = Saves(Commands.AddNode(Commands.Select(s, a.Id), Registry, "part.cylinder"));
        Assert.Equal("parts now has 3 items.", Said(after));
        Assert.Equal(new PathReference(Ref(parts), [new IndexStep(2)]), Named(after, "usesB").Arguments["shape"]); // still b
    }

    // ----- Other edits that take something away leave nothing referring to it

    [Fact]
    public void Removing_a_functions_input_leaves_its_uses_missing_and_the_graph_saves()
    {
        var drill = N("part.cylinder", ("diameter", new Input("diameter")), ("height", Mm(30))).WithName("drill");
        var cut = N("op.cut", ("target", new Input("shape")), ("tool", Ref(drill))).WithName("cut");
        var function = new Function("fn.hole", "Hole", [new FunctionInput("shape", ValueKind.Part), new FunctionInput("diameter", ValueKind.Number, Dimension.Length, Mm(6))], [drill, cut]);
        var s = AppState.Empty with { Graph = Graph.Empty with { Functions = [function] } };
        s = Saves(Commands.SetFunction(s, function with { Inputs = [function.Inputs[0]] }));
        // Never the cylinder's default diameter, unseen: it says what it was.
        Assert.Equal(new Missing("input diameter", "the input diameter"), Named(s, "drill").Arguments["diameter"]);

        s = Saves(Commands.SetFunction(s, s.Graph.Functions[0] with { Inputs = [] }));
        Assert.False(Named(s, "cut").Arguments.ContainsKey("target")); // no default: left out, and it says it needs a target
    }

    [Fact]
    public void Removing_a_switchs_case_leaves_nothing_referring_into_it()
    {
        var plate = Box("plate");
        var choice = N(Flow.Switch, ("value", Plain(1)), ("from", Ref(plate))).WithName("choice");
        var inside = N("op.move", ("shape", Ref(choice)), ("by", Literals.Vector(1, 0, 0))).WithName("inside");
        // A reference from outside to a node inside a case can't be seen, and is that node's error; with the case gone
        // it would refer to nothing.
        var stray = N("op.move", ("shape", Ref(inside)), ("by", Literals.Vector(1, 0, 0))).WithName("stray");
        var s = Of(plate, choice.WithBlocks(Block.Of(Flow.CasePrefix + "1", inside), Block.Of(Flow.Default)), stray);
        s = Saves(Commands.RemoveBlock(s, choice.Id, Flow.CasePrefix + "1"));
        Assert.Equal([Flow.Default], Named(s, "choice").Blocks.Select(b => b.Name));
        // What the move inside moved was what the switch works on, which only a node inside it can mean: from outside,
        // the switch is its result. So nothing is handed on, and the stray move says it needs a shape.
        Assert.False(Named(s, "stray").Arguments.ContainsKey("shape"));
    }

    // ----- Duplicate

    [Fact]
    public void A_copy_is_directly_below_keeps_its_references_outwards_and_nothing_uses_it()
    {
        var plate = Box("plate");
        var remembered = Sel.Remembered(10, 10, 10, ".GroupBy(Axis.Z).Last()");
        var rounded = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, Selectors.Top, Ref(plate), remembered)), ("radius", Mm(1)))
            .WithName("rounded") with { ByAssistant = true };
        var moved = N("op.move", ("shape", Ref(rounded)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var s = Of(plate, rounded, moved);

        var after = Saves(Commands.Duplicate(s, Registry, rounded.Id));
        Assert.Equal(["plate", "rounded", "rounded2", "moved"], after.Graph.Nodes.Select(n => n.Name));
        var copy = Named(after, "rounded2");
        Assert.Equal(copy.Id, after.Selected);
        Assert.NotEqual(rounded.Id, copy.Id);
        Assert.False(copy.Arguments.ContainsKey("shape")); // a fillet has no shape of its own (D4): its edges know theirs
        var edges = Sel.In(copy);
        Assert.Equal(Ref(plate), edges.Of); // the selector's solid, outside the copy: kept
        Assert.Equal(remembered, edges.Expect); // and what it selected when made
        Assert.False(copy.ByAssistant);
        // Nothing takes the copy: the move still moves the original. It's a branch until the maker uses it, and that is said.
        Assert.Equal(Ref(rounded), Named(after, "moved").Arguments["shape"]);
        Assert.Equal("Nothing uses rounded2.", Said(after));
        Assert.Empty(References.Changed(s.Graph, after.Graph));
        Assert.Same(s.Graph, Commands.Undo(after).Graph);
    }

    [Theory]
    [InlineData("plate", "plate2")]
    [InlineData("fillet1", "fillet2")]
    [InlineData("hole9", "hole10")]
    [InlineData("m3", "m4")]
    public void A_copys_name_takes_the_next_free_number(string name, string expected)
    {
        var s = Of(Box(name));
        var once = Commands.Duplicate(s, Registry, s.Graph.Nodes[0].Id);
        Assert.Equal([name, expected], once.Graph.Nodes.Select(n => n.Name));
        // And again: the number after that, since the first copy has taken one.
        var twice = Commands.Duplicate(once, Registry, s.Graph.Nodes[0].Id);
        Assert.Equal(3, twice.Graph.Nodes.Select(n => n.Name).Distinct().Count());
    }

    [Fact]
    public void A_node_with_no_name_is_copied_with_none_unless_it_is_said()
    {
        var s = Of(N("part.box"));
        var after = Commands.Duplicate(s, Registry, s.Graph.Nodes[0].Id);
        Assert.Equal([null, null], after.Graph.Nodes.Select(n => n.Name)); // the copy is last: nothing to say, nothing to name
        var middle = Commands.Duplicate(after, Registry, s.Graph.Nodes[0].Id);
        Assert.Equal("Nothing uses box1.", Said(middle)); // named, as the message names it
    }

    [Fact]
    public void A_groups_nodes_keep_their_names_and_its_inner_references_point_inside_the_copy()
    {
        var blank = Box("blank");
        var rounded = N("op.fillet", ("edges", TopEdges(Ref(blank))), ("radius", Mm(1))).WithName("body");
        var lid = N(Flow.Group).WithName("lid").WithBlocks(Block.Of("nodes", blank, rounded));
        var s = Of(lid);
        var after = Saves(Commands.Duplicate(s, Registry, lid.Id));
        var copy = after.Graph.Nodes[1];
        Assert.Equal("lid2", copy.Name);
        var inside = copy.Blocks[0].Nodes;
        Assert.Equal(["blank", "body"], inside.Select(n => n.Name)); // a group's names are its own: lid2.body
        Assert.Equal(Ref(inside[0]), Sel.Of(inside[1])); // the fillet's solid is its selector's, and it is the copy's own blank
        Assert.Empty(inside.Select(n => n.Id).Intersect([blank.Id, rounded.Id]));
    }

    [Fact]
    public async Task A_sketchs_constraints_and_dimensions_follow_the_copys_own_geometry()
    {
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(40, 20)).WithName("outline");
        var s = Of(sketch);
        var after = Saves(Commands.Duplicate(s, Registry, sketch.Id));
        var copy = after.Graph.Nodes[1];
        Assert.Equal("outline2", copy.Name);
        var (was, now) = (sketch.Blocks[0].Nodes, copy.Blocks[0].Nodes);
        Assert.Equal(was.Select(n => (n.Operation, n.Name)), now.Select(n => (n.Operation, n.Name))); // a sketch's names are its own
        var old = was.Select(n => n.Id).ToHashSet();
        var mine = now.Select(n => n.Id).Append(copy.Id).ToHashSet();
        Assert.Empty(old.Intersect(mine));
        // Every reference in the copy is to the copy's own nodes: none to the original's. Its origin (D11) is no
        // reference, and is carried as it is.
        Assert.Contains(now.SelectMany(n => n.Arguments.Values), a => a is SketchFrame);
        var referred = now.SelectMany(n => n.Arguments.Values).SelectMany(Roots).ToList();
        Assert.NotEmpty(referred);
        Assert.All(referred, id => Assert.Contains(id, mine));

        // The same drawing, and the same sketch: and changing the copy leaves the original as it was.
        Assert.Equal(Core.Sketching.SketchNodes.Text(sketch).Text, Core.Sketching.SketchNodes.Text(copy).Text);
        var results = await new Evaluator().Evaluate(after.Graph, TestContext.Current.CancellationToken);
        Assert.Equal(((SketchValue)results[sketch.Id]).Sketch.Area, ((SketchValue)results[copy.Id]).Sketch.Area, 6);

        static IEnumerable<NodeId> Roots(Argument a) => a switch
        {
            NodeReference r => [r.Node],
            PathReference { Root: NodeReference r } => [r.Node],
            Call or Selector => Nested.In(a).SelectMany(Roots),
            _ => [],
        };
    }

    [Fact]
    public void A_copied_parameter_is_a_parameter_under_its_new_name()
    {
        var width = N("value.number", ("value", Mm(40))).WithName("width") with { IsParameter = true };
        var s = Of(width, Box("plate"));
        var after = Saves(Commands.Duplicate(s, Registry, width.Id));
        Assert.Equal(["width", "width2", "plate"], after.Graph.Nodes.Select(n => n.Name));
        Assert.True(after.Graph.Nodes[1].IsParameter);
    }

    [Fact]
    public void A_copy_that_is_the_last_of_its_block_is_what_its_owner_now_gives_and_that_is_said()
    {
        var plate = Box("plate");
        var loop = N(Flow.Repeat, ("count", Plain(2)), ("from", Ref(plate))).WithName("loop");
        var moved = N("op.move", ("shape", Ref(loop)), ("by", Literals.Vector(1, 0, 0))).WithName("moved");
        var s = Of(plate, loop.WithBlocks(Block.Of("body", moved)));
        var after = Saves(Commands.Duplicate(s, Registry, moved.Id));
        // And the original is passed over: the copy works on the running result as it does, and is what each pass gives.
        Assert.Equal("Each pass of loop now gives moved2. Nothing uses moved now: moved2 works on loop's running result, as moved does.", Said(after));
        Assert.Equal(Ref(loop), Named(after, "moved2").Arguments["shape"]); // a reference to its owner, outside the copy: kept

        // In a list, the copy is one more item.
        var a = Box("a");
        var parts = N(Flow.List).WithName("parts").WithBlocks(Block.Of("items", a, Box("b")));
        var usesB = N("op.move", ("shape", new PathReference(Ref(parts), [new IndexStep(1)])), ("by", Literals.Vector(1, 0, 0))).WithName("usesB");
        after = Saves(Commands.Duplicate(Of(parts, usesB), Registry, a.Id));
        Assert.Equal("parts now has 3 items.", Said(after));
        Assert.Equal(new PathReference(Ref(parts), [new IndexStep(2)]), Named(after, "usesB").Arguments["shape"]); // still b
    }
}
