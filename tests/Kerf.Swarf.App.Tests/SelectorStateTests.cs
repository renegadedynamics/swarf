using System.Collections.Concurrent;
using Kerf.Modeling;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A selector above Core (D4, D6 and D7 of docs/format-4.md; pull request F5): the four operations that work on a
/// selection have one input to name, the selector, whose shape is their solid; a deleted shape is a missing input the
/// node says; and a new node takes the nearest shape above it. What a selector is owed, and how it is paid, is
/// <see cref="SelectorFillTests"/>'.
/// </summary>
public sealed class SelectorStateTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static NodeReference Ref(NodeId id) => new(id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private static Node Box(string name) => N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName(name);

    private static Node Named(AppState s, string name) => s.Graph.EveryNode().Single(n => n.Name == name);

    /// <summary>The top edges of the 40 × 30 × 10 box, as a selector remembers them.</summary>
    private static readonly Expectation TopEdges = Sel.Remembered(40, 30, 10, ".GroupBy(Axis.Z).Last()");

    private static async Task<PumpedStore> Opened(params Node[] nodes)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(nodes), "selectors.swarf"));
        await store.Settle();
        return store;
    }

    // What a selector is owed, and how it is paid, is SelectorFillTests'.

    [Fact]
    public async Task Remember_this_selection_takes_what_it_selects_now_in_one_undo_step_and_the_warning_goes()
    {
        // A fillet remembering eight edges where its rule now selects four: it warns, until that is accepted.
        var plate = Box("plate");
        var stale = Sel.Remembered(40, 30, 10, ".Numbered(0, 1, 2, 3, 4, 5, 6, 7)");
        var fillet = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(plate), stale)), ("radius", Mm(2))).WithName("eased");
        var store = await Opened(plate, fillet);
        Assert.Equal(BuiltIn.SelectionChanged, Assert.Single(store.State.ResultOf(fillet.Id)!.Warnings).Code);
        Assert.Equal(stale, Sel.In(Named(store.State, "eased")).Expect); // never overwritten by the fill: it remembers something

        store.Dispatch(s => Commands.Remember(s, fillet.Id, "edges"));
        await store.Settle();
        Assert.Equal(TopEdges, Sel.In(Named(store.State, "eased")).Expect);
        Assert.Single(store.State.History.Undo);
        Assert.Empty(store.State.ResultOf(fillet.Id)!.Warnings);
        Assert.Same(store.State, Commands.Remember(store.State, fillet.Id, "edges")); // nothing more to remember
    }

    [Fact]
    public async Task A_pick_on_a_solid_inside_a_group_is_used_by_a_path_into_it_or_refused_saying_why()
    {
        // A pick on a solid inside a group, used for a node after the group, was ignored without a word (the roadmap's known
        // faults): the node can't see into the group by name. It reaches it by a path now (parts.plate), and an unnamed
        // solid there is named so a path can say it; a node that can't reach it at all says why.
        var stock = Box("stock");
        var early = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, null, Ref(stock))), ("radius", Mm(1))).WithName("first");
        var plate = Box("plate");
        var spare = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10)));
        var parts = Node.Create(Flow.Group, 1).WithName("parts").WithBlocks(Block.Of("nodes", plate, spare));
        var fillet = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, null, Ref(parts))), ("radius", Mm(2))).WithName("eased");
        var store = await Opened(stock, early, parts, fillet);
        var top = SelectorSteps.Parse(".GroupBy(Axis.Z).Last()");

        store.Dispatch(s => Commands.UseSelection(s, Registry, fillet.Id, "edges", Selects.Edges, top, TopEdges, plate.Id));
        await store.Settle();
        var path = Assert.IsType<PathReference>(Sel.In(Named(store.State, "eased")).Of);
        Assert.Equal(Ref(parts), path.Root);
        Assert.Equal("plate", Assert.IsType<NameStep>(Assert.Single(path.Steps)).Name);
        var rounded = Assert.IsType<PartValue>(store.State.ResultOf(fillet.Id));
        Assert.Empty(rounded.Warnings);
        Assert.True(rounded.Part.Volume < 40 * 30 * 10);

        // The unnamed box beside it is named in the same edit, so the path can say it.
        store.Dispatch(s => Commands.UseSelection(s, Registry, fillet.Id, "edges", Selects.Edges, top, TopEdges, spare.Id));
        await store.Settle();
        var named = store.State.Graph[spare.Id].Name;
        Assert.NotNull(named);
        Assert.Equal(named, Assert.IsType<NameStep>(Assert.Single(Assert.IsType<PathReference>(Sel.In(Named(store.State, "eased")).Of).Steps)).Name);
        Assert.IsType<PartValue>(store.State.ResultOf(fillet.Id));

        // A node above the group can't use what is in it: refused, saying why, and nothing changed.
        var refused = Commands.UseSelection(store.State, Registry, early.Id, "edges", Selects.Edges, top, TopEdges, plate.Id);
        Assert.Same(store.State.Graph, refused.Graph);
        Assert.Equal("first can't use what is picked on plate: it comes after first, and a node uses only what comes before it. Move first below " +
                     "it (Alt+Down), or pick on a solid that comes before it.", refused.Refusal);

        // An unnamed solid inside a loop's body: named by what it is and whose, and why is the loop's block.
        var inner = N("part.box", ("length", Mm(10)), ("width", Mm(10)), ("height", Mm(10)));
        var loop = Node.Create(Flow.Repeat, 1, ("from", Ref(stock)), ("count", new Literal(new NumberValue(2, Dimension.None)))).WithName("again")
            .WithBlocks(Block.Of("body", inner));
        var later = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, null, Ref(loop))), ("radius", Mm(1))).WithName("late");
        var looped = AppState.Empty with { Graph = Graph.Of(stock, loop, later) };
        var closed = Commands.UseSelection(looped, Registry, later.Id, "edges", Selects.Edges, top, TopEdges, inner.Id);
        Assert.Equal("late can't use what is picked on the Box in again: it is inside again, whose blocks nothing outside can reach into. Pick it on " +
                     "a solid late can see, or use what again gives.", closed.Refusal);
    }

    [Fact]
    public void A_pick_on_a_solid_no_longer_in_the_model_is_refused_in_words_never_a_fault()
    {
        // Picks kept while an edit took their solid away (EveryView's walk deleted the picked solid while the picks panel was
        // finding its rules, and Reach threw on the node gone): refused, saying so, for the node and for the solid alike.
        var stock = Box("stock");
        var fillet = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, null, Ref(stock))), ("radius", Mm(1))).WithName("eased");
        var s = AppState.Empty with { Graph = Graph.Of(stock, fillet) };
        var gone = new NodeId("gone");
        Assert.Equal(Commands.Gone, Commands.Reach(s.Graph, Registry, fillet.Id, gone).Why);
        Assert.Equal(Commands.Gone, Commands.Reach(s.Graph, Registry, gone, stock.Id).Why);
        var refused = Commands.UseSelection(s, Registry, fillet.Id, "edges", Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), TopEdges, gone);
        Assert.Same(s.Graph, refused.Graph);
        Assert.Equal("What was picked is no longer in the model: pick again.", refused.Refusal);
    }

    // ----- A deleted shape, and a removed input: the selector keeps its rule, and its shape is a missing input

    [Fact]
    public async Task Deleting_a_selectors_shape_leaves_it_missing_with_its_rule_and_what_it_selected_kept_and_the_node_says_so()
    {
        var plate = Box("plate");
        var steps = SelectorSteps.Parse(".ParallelTo(Axis.Z)");
        var given = Sel.Remembered(40, 30, 10, ".ParallelTo(Axis.Z)");
        var fillet = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, steps, Ref(plate), given)), ("radius", Mm(2))).WithName("eased");
        var top = N("select.faces", ("select", Sel.Faces(Ref(plate), ".GroupBy(Axis.Z).Last()"))).WithName("top");
        var s = AppState.Empty with { Graph = Graph.Of(plate, fillet, top) };
        Assert.Equal("Delete plate? eased will have nothing to round; top will have no shape to select of.", Deleting.Question(s.Graph, Registry, Deleting.Plan(s.Graph, Registry, plate.Id)!));

        s = Commands.DeleteNode(s, plate.Id, Registry);
        var edges = Sel.In(Named(s, "eased"));
        Assert.Equal(new Missing("plate", "plate"), edges.Of);
        Assert.Equal(steps, edges.Steps);
        // Kept, and marked: neither the graph as it was opened nor this edit of it was worked out.
        Assert.Equal(given with { Missed = true }, edges.Expect);
        Assert.Equal(new Missing("plate", "plate"), Sel.Of(Named(s, "top"), "select"));
        GraphFile.Read(GraphFile.Write(s.Graph)); // it saves and opens: nothing refers to the plate

        var store = new PumpedStore();
        store.Dispatch(_ => s);
        await store.Settle();
        foreach (var name in new[] { "eased", "top" })
        {
            var error = Assert.IsType<ErrorValue>(store.State.ResultOf(Named(s, name).Id));
            Assert.Equal("swarf.missing-input", error.Code);
            Assert.Equal("The selector's shape needs a solid or a sketch: plate was deleted.", error.Message);
        }

        Assert.Same(s.Graph, store.State.Graph); // nothing to fill: a selector with no shape selects nothing to remember
    }

    [Fact]
    public void Removing_a_functions_input_leaves_a_selector_of_it_missing_its_shape_and_keeping_its_rule()
    {
        // Inside a function, what it selected is remembered for each case (C14): here, its defaults previewed.
        var round = N("op.fillet", ("edges", new Selector(Selects.Edges, new Input("shape"), SelectorSteps.Parse(".ParallelTo(Axis.Z)"), null,
            CaseMap.Of([new("fn.ease", new CaseEntry(TopEdges))]))), ("radius", Mm(1))).WithName("round");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Part), new FunctionInput("radius", ValueKind.Number, Dimension.Length, Mm(1))], [round]);
        var s = AppState.Empty with { Graph = Graph.Empty with { Functions = [function] } };
        s = Commands.SetFunction(s, function with { Inputs = [function.Inputs[1]] }, Registry);
        var edges = Sel.In(s.Graph.Function("fn.ease")!.Body[0]);
        var missing = Assert.IsType<Missing>(edges.Of);
        Assert.Equal("the input shape", missing.Deleted);
        Assert.Equal(".ParallelTo(Axis.Z)", Selectors.Text(Graph.Empty, null, edges.Steps));
        Assert.Equal(TopEdges with { Missed = true }, edges.Cases["fn.ease"]!.Expect); // none of it worked out
        Assert.Null(edges.Expect);
        GraphFile.Read(GraphFile.Write(s.Graph));
    }

    // ----- The four operations have one input to name: the selector, whose shape is their solid (D4)

    [Theory]
    [InlineData("op.fillet", "edges", "round")]
    [InlineData("op.chamfer", "edges", "bevel")]
    [InlineData("op.shell", "openings", "hollow")]
    [InlineData("op.draft", "faces", "draft")]
    [InlineData("op.move-faces", "faces", "move")]
    public void A_step_added_above_or_deleted_changes_one_input_of_each_of_the_four_and_names_it_once(string operation, string parameter, string verb)
    {
        // plate, then the operation working on it (as a new node makes it), then a move of the plate added between them:
        // the operation's one input, its selector, now selects of the move.
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        s = Commands.Rename(s, s.Selected!.Value, "plate");
        s = Commands.AddNode(s, Registry, operation);
        s = Commands.Rename(s, s.Selected!.Value, "shaped");
        var shaped = s.Selected!.Value;
        Assert.False(s.Graph[shaped].Arguments.ContainsKey("shape"));
        Assert.Equal(Ref(Named(s, "plate")), Sel.Of(s.Graph[shaped], parameter));

        var added = Commands.AddNode(s with { Selected = Named(s, "plate").Id }, Registry, "op.move");
        var moved = added.Selected!.Value;
        var change = Assert.Single(added.Told!.Changes);
        Assert.Equal((shaped, parameter), (change.Node, change.Parameter));
        Assert.Equal(Ref(moved), Sel.Of(added.Graph[shaped], parameter));
        Assert.Equal($"1 input now uses {added.Graph[moved].Name}: shaped.", Telling.Text(added.Graph, Registry, added.Told));

        // Put back from the message, it selects of the plate again: the whole input, since there is only the one.
        var back = Commands.PutBack(added, Registry, shaped, [parameter]);
        Assert.Equal(s.Graph[shaped].Arguments[parameter], back.Graph[shaped].Arguments[parameter]);

        // Deleting the move asks, saying what the operation will do to the plate instead; and hands it the plate.
        var plan = Deleting.Plan(added.Graph, Registry, moved)!;
        Assert.Equal($"Delete {added.Graph[moved].Name}? shaped will {verb} plate instead.", Deleting.Question(added.Graph, Registry, plan));
        var deleted = Commands.DeleteNode(added, moved, Registry);
        Assert.Equal(Ref(Named(deleted, "plate")), Sel.Of(deleted.Graph[shaped], parameter));
        Assert.Single(deleted.Told!.Changes);

        // A duplicate keeps the selector whole, shape and all, and nothing uses it.
        var copy = Commands.Duplicate(s, Registry, shaped);
        Assert.Equal(s.Graph[shaped].Arguments[parameter], copy.Graph[copy.Selected!.Value].Arguments[parameter]);
        Assert.Empty(References.Changed(s.Graph, copy.Graph));
    }

    [Fact]
    public void A_swap_hands_a_fillet_back_its_solid_naming_its_one_input()
    {
        // plate, fillet1 (of plate); then a cylinder and a Cut put between them: the cut takes the plate's place, so
        // fillet1 is of cut1, said. Swapped, the cut's target is the cylinder, and fillet1 goes back to the plate.
        var s = Commands.AddNode(AppState.Empty, Registry, "part.box");
        s = Commands.Rename(s, s.Selected!.Value, "plate");
        s = Commands.AddNode(s, Registry, "op.fillet");
        s = Commands.Rename(s, s.Selected!.Value, "fillet1");
        s = Commands.AddNode(s with { Selected = Named(s, "plate").Id }, Registry, "part.cylinder");
        s = Commands.AddNode(s, Registry, "op.cut");
        var cut = s.Selected!.Value;
        Assert.Equal(Ref(cut), Sel.Of(Named(s, "fillet1")));
        Assert.Equal("1 input now uses cut1: fillet1.", Telling.Text(s.Graph, Registry, s.Told!));

        var swapped = Commands.Swap(s, Registry, cut);
        Assert.Equal(Ref(Named(s, "plate")), Sel.Of(Named(swapped, "fillet1")));
        var restored = Assert.Single(swapped.Told!.Restored);
        Assert.Equal((Named(s, "fillet1").Id, "edges"), (restored.Node, restored.Parameter));
        Assert.Contains("1 input goes back to plate: fillet1.", Telling.Text(swapped.Graph, Registry, swapped.Told), StringComparison.Ordinal);
        GraphFile.Read(GraphFile.Write(swapped.Graph));
    }

    [Fact]
    public void A_splice_changes_a_fillets_one_input_and_a_fillet_of_a_named_selection_cant_be_spliced()
    {
        // plate, pin, cut1 (target plate, tool pin), fillet1 (of cut1).
        var plate = Box("plate");
        var pin = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30))).WithName("pin");
        var cut1 = N("op.cut", ("target", Ref(plate)), ("tool", Ref(pin))).WithName("cut1");
        var eased1 = N("op.fillet", ("edges", Sel.Edges(Ref(cut1), ".GroupBy(Axis.Z).Last()")), ("radius", Mm(1))).WithName("fillet1");
        var s = AppState.Empty with { Graph = Graph.Of(plate, pin, cut1, eased1) };
        var fillet = eased1.Id;

        // Spliced above the cut: the fillet rounds the pin (the node before its new place), and the cut cuts the fillet.
        var spliced = Moves.Step(s, fillet, -1, MoveMode.Splice);
        Assert.True(spliced.Moved, spliced.Refused);
        Assert.Equal(Ref(Named(s, "pin")), Sel.Of(spliced.State.Graph[fillet]));
        Assert.Contains("fillet1 will round pin", spliced.Question);
        Assert.Single(spliced.State.Told!.Changes, c => c.Node == fillet);
        Assert.Equal("edges", spliced.State.Told.Changes.Single(c => c.Node == fillet).Parameter);
        GraphFile.Read(GraphFile.Write(spliced.State.Graph));

        // A fillet whose edges are a named selection has no shape of its own to hand on: it can't be spliced, and says why.
        var corners = N("select.edges", ("select", Sel.Edges(Ref(Named(s, "plate")), ".ParallelTo(Axis.Z)"))).WithName("corners");
        var eased = N("op.fillet", ("edges", Ref(corners)), ("radius", Mm(1))).WithName("eased");
        var named = AppState.Empty with { Graph = Graph.Of(plate, N("part.cylinder").WithName("post"), corners, eased) };
        var refused = Moves.Step(named, eased.Id, -1, MoveMode.Splice);
        Assert.False(refused.Moved);
        Assert.Contains("can't be spliced", refused.Refused);
        Assert.Contains("corners", refused.Refused);
    }

    // ----- A new node takes the nearest shape above it

    [Fact]
    public void A_new_fillet_takes_a_selection_node_before_it_and_steps_over_a_number_and_a_sketch_to_the_solid()
    {
        static AppState Add(AppState s, params string[] operations) => operations.Aggregate(s, (st, op) => Commands.AddNode(st, Registry, op));

        // After an Edges node: that selection, by reference, as an Extrude takes a Faces node. Its solid is the node's.
        var afterEdges = Add(AppState.Empty, "part.box", "select.edges", "op.fillet");
        Assert.Equal(Ref(afterEdges.Graph.Nodes[1]), afterEdges.Graph.Nodes[2].Arguments["edges"]);
        var (_, solid) = Assert.NotNull(Chains.BaseOf(afterEdges.Graph, Registry, afterEdges.Graph.Nodes[2]));
        Assert.Equal(Ref(afterEdges.Graph.Nodes[0]), solid);
        GraphFile.Read(GraphFile.Write(afterEdges.Graph));

        // After a Number: stepped over, to the box.
        var afterNumber = Add(AppState.Empty, "part.box", "value.number", "op.fillet");
        Assert.Equal(Ref(afterNumber.Graph.Nodes[0]), Sel.Of(afterNumber.Graph.Nodes[2]));

        // After a sketch: a fillet rounds a solid's edges, so the sketch is stepped over too.
        var afterSketch = Add(AppState.Empty, "part.box", "sketch.drawn", "op.fillet");
        Assert.Equal(Ref(afterSketch.Graph.Nodes[0]), Sel.Of(afterSketch.Graph.Nodes[2]));

        // With no solid above, it has no selector at all, and says what it needs: never a selector of nothing.
        var alone = Add(AppState.Empty, "op.fillet");
        Assert.False(alone.Graph.Nodes[0].Arguments.ContainsKey("edges"));
        GraphFile.Read(GraphFile.Write(alone.Graph));
    }

    [Fact]
    public void A_new_edges_node_selects_of_the_nearest_shape_with_no_rule_chosen_never_another_selection()
    {
        static AppState Add(AppState s, params string[] operations) => operations.Aggregate(s, (st, op) => Commands.AddNode(st, Registry, op));

        var s = Add(AppState.Empty, "part.box", "value.number", "select.edges", "select.edges", "select.faces");
        foreach (var node in s.Graph.Nodes.Skip(2))
        {
            var selector = Sel.In(node, "select"); // a selector, never a reference to the selection node before it
            Assert.Equal(Ref(s.Graph.Nodes[0]), selector.Of);
            Assert.Null(selector.Steps); // no rule chosen for the maker (D7), not all of them
        }

        // A sketch is a shape too: its edges and faces can be selected.
        var ofSketch = Add(AppState.Empty, "part.box", "sketch.drawn", "select.faces");
        Assert.Equal(Ref(ofSketch.Graph.Nodes[1]), Sel.Of(ofSketch.Graph.Nodes[2], "select"));

        // With nothing above, it holds no selector, and the node says so.
        var alone = Add(AppState.Empty, "select.edges");
        Assert.False(alone.Graph.Nodes[0].Arguments.ContainsKey("select"));
        GraphFile.Read(GraphFile.Write(alone.Graph));
    }

    // ----- Worked case 8, as written, for what F5 owns: a fillet with no rule yet (D7)

    [Fact]
    public async Task Case_8_a_fillet_with_no_rule_gives_cut1s_solid_unchanged_and_says_so_until_a_rule_is_chosen()
    {
        // plate, cylinder1, cut1, moved1 (of cut1). A Fillet of cut1 with no rule yet, as F7 will have a new one start
        // (and as the tools' "unset" writes one now), put after cut1.
        var plate = Box("plate");
        var cylinder = N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(30))).WithName("cylinder1");
        var cut = N("op.cut", ("target", Ref(plate)), ("tool", Ref(cylinder))).WithName("cut1");
        var moved = N("op.move", ("shape", Ref(cut)), ("by", Literals.Vector(5, 0, 0))).WithName("moved1");
        var store = await Opened(plate, cylinder, cut, moved);
        var before = Assert.IsType<PartValue>(store.State.ResultOf(moved.Id)).Part;

        var fillet = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, null, Ref(cut))), ("radius", Mm(1))).WithName("fillet1");
        store.Dispatch(s =>
        {
            var graph = s.Graph.InsertAfter(cut.Id, fillet);
            // As any added step: it takes its base's place below at once (rule 3), and that is said.
            var (placed, changes) = Chains.TakePlace(graph, Registry, fillet.Id);
            return Commands.Edit(s, placed, fillet.Id, new Told { Node = fillet.Id, Changes = changes });
        });
        await store.Settle();
        var s = store.State;

        // Its base is cut1, and it took cut1's place below at once.
        var (_, @base) = Assert.NotNull(Chains.BaseOf(s.Graph, Registry, s.Graph[fillet.Id]));
        Assert.Equal(Ref(cut), @base);
        Assert.Equal(Ref(fillet), Named(s, "moved1").Arguments["shape"]);
        Assert.Equal("1 input now uses fillet1: moved1.", Telling.Text(s.Graph, Registry, s.Told!));

        // Until edges are picked it gives cut1's solid unchanged, with its warning; what follows shows what it showed.
        var unchanged = Assert.IsType<PartValue>(s.ResultOf(fillet.Id));
        Assert.Same(Assert.IsType<PartValue>(s.ResultOf(cut.Id)).Part, unchanged.Part);
        var warning = Assert.Single(unchanged.Warnings);
        Assert.Equal(BuiltIn.NothingChosen, warning.Code);
        Assert.Equal("No edges chosen yet: nothing is rounded.", warning.Message);
        var after = Assert.IsType<PartValue>(s.ResultOf(moved.Id));
        Assert.Empty(after.Warnings);
        Assert.Equal(before.Volume, after.Part.Volume, 9);
        Assert.Null(Sel.In(Named(s, "fillet1")).Expect); // nothing selected, so nothing remembered, and the fill leaves it
        Assert.Equal("Fillet: no edges chosen yet, 1 mm", NodeText.Describe(s.Graph, Registry, Named(s, "fillet1")));
        Assert.Contains("\"steps\": \"unset\"", GraphFile.Write(s.Graph), StringComparison.Ordinal);

        // Two edges picked (the hole's rims): the selector gets its rule and what it selected, and the fillet appears,
        // here and in everything below.
        store.Dispatch(st => Commands.SetSteps(st, fillet.Id, "edges", SelectorSteps.Parse(".Where(GeomType.Circle)")));
        await store.Settle();
        s = store.State;
        Assert.Equal(2, Sel.In(Named(s, "fillet1")).Expect!.Count);
        var rounded = Assert.IsType<PartValue>(s.ResultOf(fillet.Id));
        Assert.Empty(rounded.Warnings);
        Assert.NotEqual(before.Volume, rounded.Part.Volume, 3);
        Assert.Equal(rounded.Part.Volume, Assert.IsType<PartValue>(s.ResultOf(moved.Id)).Part.Volume, 9);
    }

    [Fact]
    public async Task With_no_rule_an_extrusion_an_edges_node_and_a_plane_from_a_face_each_say_they_need_one()
    {
        // Anywhere nothing carries the selector's shape on, no rule is the missing input it would be with no selector.
        var plate = Box("plate");
        var raised = N("op.extrude", ("profile", Selectors.Make(Selects.Faces, null, Ref(plate))), ("distance", Mm(2))).WithName("raised");
        var edges = N("select.edges", ("select", Selectors.Make(Selects.Edges, null, Ref(plate)))).WithName("edges");
        var split = N("op.split", ("shape", Ref(plate)), ("plane", Selectors.Make(Selects.Faces, null, Ref(plate)))).WithName("split");
        var store = await Opened(plate, raised, edges, split);
        foreach (var node in new[] { raised, edges, split })
        {
            var error = Assert.IsType<ErrorValue>(store.State.ResultOf(node.Id));
            Assert.Equal("swarf.missing-argument", error.Code);
            Assert.Contains("chosen yet", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal("No edges of plate chosen yet", NodeText.Describe(store.State.Graph, Registry, edges));
    }
}
