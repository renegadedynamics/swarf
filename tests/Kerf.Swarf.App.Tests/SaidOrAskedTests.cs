using Kerf.Modeling;
using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Files;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The findings of the review of F3b (docs/format-4.md, D2), each shown by an edit that changed what a node gives with
/// nothing said or asked: removing or adding a switch's case; a sketch's dimension driven by a deleted number; a Cut's
/// target guessed as a later version of its own tool; Swap leaving what the add re-pointed; redo saying nothing; a
/// function's input removed in silence; and an account gone on the next click. Wrong must be loud: no node may come to
/// use something different, or give a different result, without the maker having been told or asked.
/// </summary>
public sealed class SaidOrAskedTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeId Id(AppState s, string name) => s.Graph.EveryNode().Single(n => n.Name == name).Id;

    private static Node Named(AppState s, string name) => s.Graph.EveryNode().Single(n => n.Name == name);

    private static string? Said(AppState s) => s.Told is { } told ? Telling.Text(s.Graph, Registry, told) : null;

    private static AppState Add(AppState s, string operation, string name, params (string Parameter, Argument Argument)[] arguments)
    {
        s = Commands.AddNode(s with { Selected = null, Editing = null }, Registry, operation);
        var id = s.Selected!.Value;
        foreach (var (parameter, argument) in arguments)
        {
            s = Commands.SetArgument(s, id, parameter, argument);
        }

        return Commands.Rename(s, id, name);
    }

    private static AppState AddInto(AppState s, NodeId owner, string block, string operation, string name, params (string Parameter, Argument Argument)[] arguments)
    {
        s = Commands.AddInto(s, Registry, operation, owner, block);
        var id = s.Selected!.Value;
        foreach (var (parameter, argument) in arguments)
        {
            s = Commands.SetArgument(s, id, parameter, argument);
        }

        return Commands.Rename(s, id, name);
    }

    private static AppState Plate(AppState s) => Add(s, "part.box", "plate", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10)));

    private static async Task<double> Volume(AppState s, string name)
    {
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        return Math.Round(Assert.IsType<PartValue>(results[Id(s, name)]).Part.Volume);
    }

    private static void Saves(AppState s) => GraphFile.Read(GraphFile.Write(s.Graph));

    // plate, and a switch on "a" whose case a holds a pin and a Cut of the plate by it.
    private static AppState SwitchWithACase()
    {
        var s = Plate(AppState.Empty);
        s = Add(s, Flow.Switch, "switch1", ("value", new Literal(new TextValue("a"))));
        var id = Id(s, "switch1");
        s = Commands.AddCase(s, id, "a");
        s = AddInto(s, id, Flow.CasePrefix + "a", "part.cylinder", "pin", ("diameter", Mm(6)), ("height", Mm(20)));
        return AddInto(s, id, Flow.CasePrefix + "a", "op.cut", "hole");
    }

    // ----- 2. A switch's case

    [Fact]
    public async Task Removing_a_switchs_case_is_asked_and_says_what_the_switch_now_gives()
    {
        var s = SwitchWithACase();
        var id = Id(s, "switch1");
        Assert.Equal(11717, await Volume(s, "switch1"));

        // Asked first, as a delete is: for a, the switch will give its default (the plate, unchanged).
        var plan = Deleting.PlanCase(s.Graph, Registry, id, Flow.CasePrefix + "a")!;
        Assert.True(plan.Asks);
        Assert.Equal("Remove switch1's case a? for a, switch1 will give its default instead.", Deleting.Question(s.Graph, Registry, plan));

        var removed = Commands.RemoveBlock(s, id, Flow.CasePrefix + "a", Registry);
        Assert.Equal(12000, await Volume(removed, "switch1"));
        Assert.Equal("For a, switch1 now gives its default.", Said(removed));
        Saves(removed);
    }

    [Fact]
    public void Removing_a_case_says_every_input_it_leaves_missing_in_one_account()
    {
        // A node after the switch that uses the case's Cut directly (a move out of the case can leave one, D2): removing
        // the case takes that use away, and it is in the question and in what is said, with what the switch now gives.
        var s = SwitchWithACase();
        var id = Id(s, "switch1");
        s = Add(s, "op.move", "outside", ("shape", new NodeReference(Id(s, "hole"))));
        var plan = Deleting.PlanCase(s.Graph, Registry, id, Flow.CasePrefix + "a")!;
        Assert.Equal("Remove switch1's case a? outside will have nothing to move; for a, switch1 will give its default instead.", Deleting.Question(s.Graph, Registry, plan));

        var removed = Commands.RemoveBlock(s, id, Flow.CasePrefix + "a", Registry);
        // And the switch, which only outside used: that is news too.
        Assert.Equal("1 input is missing, as switch1's case a was removed: outside. For a, switch1 now gives its default. Nothing uses switch1.", Said(removed));
        Saves(removed);
    }

    [Fact]
    public async Task Adding_a_case_is_said()
    {
        // The default lifts the plate: so for b, which falls to it, a new empty case gives the plate where it stood.
        var s = SwitchWithACase();
        var id = Id(s, "switch1");
        s = AddInto(s, id, Flow.Default, "op.move", "lifted", ("by", Literals.Vector(0, 0, 5)));
        s = Commands.SetArgument(s, id, "value", new Literal(new TextValue("b")));
        Assert.Equal(12000, await Volume(s, "switch1"));

        var added = Commands.AddCase(s, id, "b");
        Assert.Equal("switch1 has a new case b: for b it now gives what switch1 is given (plate), not its default.", Said(added));
        Assert.Equal(id, added.Told!.Case!.Switch);
        Saves(added);

        // Beside an empty default an empty case changes nothing, and nothing is said.
        var other = SwitchWithACase();
        var plain = Commands.AddCase(other, Id(other, "switch1"), "c");
        Assert.Null(plain.Told?.Case);
    }

    // ----- 3. A sketch's dimension driven by a deleted node

    [Fact]
    public async Task Deleting_what_drives_a_sketchs_dimension_leaves_it_missing_and_the_sketch_in_error()
    {
        var s = Add(AppState.Empty, "value.number", "r", ("value", Mm(6)));
        s = Commands.AddStarter(s with { Selected = Id(s, "r") }, Registry, "Circle");
        var sketch = s.Selected!.Value;
        var dimension = s.Graph.EveryNode().Single(n => SketchNodes.IsDimension(n));
        s = Commands.SetArgument(s, dimension.Id, "value", new NodeReference(Id(s, "r")));
        var results = await new Evaluator().Evaluate(s.Graph, TestContext.Current.CancellationToken);
        Assert.IsType<SketchValue>(results[sketch]);

        // Asked, naming the dimension; afterwards the dimension's value is missing, not left out (which would measure).
        var plan = Deleting.Plan(s.Graph, Registry, Id(s, "r"))!;
        Assert.True(plan.Asks);
        var deleted = Commands.DeleteNode(s, Id(s, "r"), Registry);
        Assert.IsType<Missing>(deleted.Graph[dimension.Id].Arguments["value"]);
        Assert.Contains("missing, as r was deleted", Said(deleted), StringComparison.Ordinal);

        // The sketch is in error, naming the dimension: never a sketch with one more degree of freedom, solved quietly.
        results = await new Evaluator().Evaluate(deleted.Graph, TestContext.Current.CancellationToken);
        var error = Assert.IsType<ErrorValue>(results[sketch]);
        Assert.Contains("r was deleted", error.Message, StringComparison.Ordinal);
        Assert.Equal(Evaluator.MissingInputCode, Assert.IsType<ErrorValue>(results[dimension.Id]).Code);
        Saves(deleted);
    }

    [Fact]
    public async Task Deleting_a_sketchs_point_that_a_constraint_uses_leaves_the_constraint_missing_and_the_sketch_in_error()
    {
        var s = Commands.AddStarter(AppState.Empty, Registry, "Rectangle");
        var sketch = s.Selected!.Value;
        // Any node of the drawing that another uses: its users keep a missing input, and the sketch fails, naming one.
        var used = Tree.AllNodes(s.Graph).First(n => SketchNodes.InSketchOnly(n.Operation) && new Dependencies(s.Graph).UsedBy(n.Id).Count > 0);
        var deleted = Commands.DeleteNode(s, used.Id, Registry);
        Assert.NotEmpty(deleted.Told!.Missing);
        Assert.All(deleted.Told.Missing, c => Assert.IsType<Missing>(c.Now));
        var results = await new Evaluator().Evaluate(deleted.Graph, TestContext.Current.CancellationToken);
        Assert.IsType<ErrorValue>(results[sketch]);
        Saves(deleted);
    }

    [Fact]
    public async Task Every_input_a_delete_still_leaves_out_is_an_error_on_its_node()
    {
        // The places an input is left out, not made missing, because it has no default and isn't optional: each must be
        // loud on its node afterwards, as a missing input is. (A sketch's node is never one of them: it keeps a missing
        // input, as a dimension left without a value would measure in silence.)
        var s = Plate(AppState.Empty);
        s = Add(s, "op.fillet", "rounded"); // its edges are the plate's, and so is the solid it rounds
        s = Add(s, "part.box", "slab");
        s = Commands.AddNode(Commands.Select(s with { Graph = s.Graph.WithFunction(EditSweepTests.Program().Function("fn.hole")!) }, Id(s, "slab")), Registry, "fn.hole");
        var call = s.Selected!.Value;

        // 1. A selector's shape (D4: the fillet's solid is its edges'): not left out, since a selector always says what
        // it selects of. It becomes a missing input, which says what was deleted, and the selector keeps its rule.
        var noPlate = Commands.DeleteNode(s, Id(s, "plate"), Registry);
        Assert.Equal(new Missing("plate", "plate"), Sel.Of(Named(noPlate, "rounded")));
        Assert.Equal(Sel.In(Named(s, "rounded")).Steps, Sel.In(Named(noPlate, "rounded")).Steps);
        // 3. A function call's input with no default: the call's shape.
        var noSlab = Commands.DeleteNode(s, Id(s, "slab"), Registry);
        Assert.False(noSlab.Graph[call].Arguments.ContainsKey("shape"));
        // 4. A function body's use of a removed input with no default: the bore's target, once shape is removed.
        var hole = s.Graph.Function("fn.hole")!;
        var noInput = Commands.SetFunction(s, hole with { Inputs = [hole.Inputs[1]] }, Registry);
        var bore = noInput.Graph.Function("fn.hole")!.Body[1];
        Assert.False(bore.Arguments.ContainsKey("target"));

        var results = await new Evaluator().Evaluate(noPlate.Graph, TestContext.Current.CancellationToken);
        Assert.Contains("needs", Assert.IsType<ErrorValue>(results[Id(s, "rounded")]).Message, StringComparison.Ordinal);
        results = await new Evaluator().Evaluate(noSlab.Graph, TestContext.Current.CancellationToken);
        Assert.Contains("needs", Assert.IsType<ErrorValue>(results[call]).Message, StringComparison.Ordinal);
        results = await new Evaluator().Evaluate(noInput.Graph, TestContext.Current.CancellationToken);
        Assert.IsType<ErrorValue>(results[call]);

        // Each is said, too: an input left out is in what the delete or the removal tells.
        Assert.Contains("rounded", Said(noPlate), StringComparison.Ordinal);
        Assert.Equal("1 input is missing, as slab was deleted: node 3.", Said(noSlab)); // the call, by its place: it has no name
        Assert.Contains("Hole, node 2's target", Said(noInput), StringComparison.Ordinal);
    }

    // ----- 4. A Boolean's target, from the tool's own place

    [Fact]
    public void A_cuts_target_is_above_its_tool_and_never_a_later_version_of_it()
    {
        // plate, pin, moved (a Move of pin); a Cut given pin as its tool, after moved: the pin is cut from the plate,
        // never from a moved copy of itself.
        var s = Plate(AppState.Empty);
        s = Add(s, "part.cylinder", "pin", ("diameter", Mm(6)), ("height", Mm(20)));
        s = Add(s, "op.move", "moved", ("shape", new NodeReference(Id(s, "pin"))));
        var cut = Registry.Find("op.cut")!;
        var place = s.Graph.Find(Id(s, "moved"))!;
        Assert.Equal(new NodeReference(Id(s, "plate")), Chains.Target(s.Graph, Registry, cut.Parameter("target")!, new NodeReference(Id(s, "pin")), Spot.AfterNode(place)));

        // A new Cut after moved, as the palette adds it: its tool is moved; its target the plate, not the pin.
        var added = Commands.AddNode(s with { Selected = Id(s, "moved") }, Registry, "op.cut");
        Assert.Equal(new NodeReference(Id(s, "plate")), added.Graph[added.Selected!.Value].Arguments["target"]);
    }

    // ----- 5. Swap

    // pin, plate, moved (of pin), lifted (of plate); a Cut added after plate guesses the wrong way round: the plate its
    // tool, the pin its target, so moved is re-pointed to it.
    private static AppState WrongWayRound()
    {
        var s = Add(AppState.Empty, "part.cylinder", "pin", ("diameter", Mm(6)), ("height", Mm(20)));
        s = Plate(s);
        s = Add(s, "op.move", "moved", ("shape", new NodeReference(Id(s, "pin"))));
        s = Add(s, "op.move", "lifted", ("shape", new NodeReference(Id(s, "plate"))));
        s = Commands.AddNode(s with { Selected = Id(s, "plate") }, Registry, "op.cut");
        return Commands.Rename(s, s.Selected!.Value, "cut1");
    }

    [Fact]
    public void Swap_undoes_what_the_wrong_base_took_over_takes_over_for_the_right_one_and_says_so()
    {
        var s = WrongWayRound();
        var cut = Id(s, "cut1");
        Assert.Equal(new NodeReference(Id(s, "pin")), s.Graph[cut].Arguments["target"]);
        Assert.Equal(new NodeReference(cut), Named(s, "moved").Arguments["shape"]);
        Assert.Equal("1 input now uses cut1: moved.", Said(s));

        // An edit that says nothing in between: the account is still the add's, and Swap still finds it.
        s = Commands.SetArgument(s, Id(s, "lifted"), "by", Literals.Vector(0, 0, 5));
        var swapped = Commands.Swap(s, Registry, cut);
        Assert.Equal(new NodeReference(Id(s, "plate")), swapped.Graph[cut].Arguments["target"]);
        Assert.Equal(new NodeReference(Id(s, "pin")), Named(swapped, "moved").Arguments["shape"]);
        Assert.Equal(new NodeReference(cut), Named(swapped, "lifted").Arguments["shape"]);
        Assert.Equal("1 input now uses cut1: lifted. 1 input goes back to pin: moved.", Said(swapped));
        Saves(swapped);

        // Each can be put back from what was said; swapping again sends lifted back to the plate and moved to the cut.
        var back = Commands.PutBack(swapped, Registry, Id(s, "moved"), ["shape"]);
        Assert.Equal(new NodeReference(cut), Named(back, "moved").Arguments["shape"]);
        var again = Commands.Swap(swapped, Registry, cut);
        Assert.Equal(new NodeReference(Id(s, "plate")), Named(again, "lifted").Arguments["shape"]);
        Assert.Equal(new NodeReference(cut), Named(again, "moved").Arguments["shape"]);

        // Undone, the add's account is back with the graph it made.
        var undone = Commands.Undo(swapped);
        Assert.Equal("1 input now uses cut1: moved.", Said(undone));
    }

    // ----- 6. Undo and redo say again

    [Fact]
    public void Undo_and_redo_bring_back_what_was_said_with_the_graph_it_was_said_of()
    {
        var s = Plate(AppState.Empty);
        s = Add(s, "op.fillet", "fillet1");
        var before = s.Told;
        var added = Commands.AddNode(s with { Selected = Id(s, "plate") }, Registry, "op.chamfer");
        var said = Said(added);
        Assert.Equal("1 input now uses chamfer1: fillet1.", said);

        var undone = Commands.Undo(added);
        Assert.Same(before, undone.Told);
        var redone = Commands.Redo(undone);
        Assert.Equal(added.Graph, redone.Graph);
        Assert.Equal(said, Said(redone));
    }

    // ----- 8. A function's input

    [Fact]
    public void Removing_a_functions_input_that_calls_give_is_asked_and_says_which_uses_and_calls()
    {
        var s = AppState.Empty with { Graph = EditSweepTests.Program() };
        var hole = s.Graph.Function("fn.hole")!;
        var without = hole with { Inputs = [hole.Inputs[0]] };
        var plan = Commands.PlanFunction(s.Graph, Registry, without)!;
        Assert.True(plan.Asks); // bored gives it
        Assert.Equal("Remove Hole's input diameter? Hole, node 1's diameter will be missing; bored's diameter will be missing (it was 6 mm).",
                     Deleting.Question(s.Graph, Registry, plan));

        var after = Commands.SetFunction(s, without, Registry);
        Assert.Equal("2 inputs are missing, as Hole's input diameter was removed: Hole, node 1's diameter, bored's diameter.", Said(after));
        Saves(after);

        // An input no call gives: not asked, but said.
        var program = EditSweepTests.Program();
        var unused = program.Replace(program.Nodes.Single(n => n.Name == "bored") with
        {
            Arguments = program.Nodes.Single(n => n.Name == "bored").Arguments.Remove("diameter"),
        });
        Assert.False(Commands.PlanFunction(unused, Registry, without)!.Asks);
        Assert.Equal("1 input is missing, as Hole's input diameter was removed: Hole, node 1's diameter.",
                     Said(Commands.SetFunction(s with { Graph = unused }, without, Registry)));
    }

    // ----- 9. What was said stays

    [Fact]
    public void What_was_said_stays_until_another_edit_says_something_and_put_back_applies_only_while_the_input_is_as_it_left_it()
    {
        var s = Plate(AppState.Empty);
        s = Add(s, "op.fillet", "fillet1");
        s = Add(s, "op.move", "moved", ("shape", new NodeReference(Id(s, "plate"))));
        var added = Commands.AddNode(s with { Selected = Id(s, "plate") }, Registry, "op.chamfer");
        var told = added.Told;
        Assert.Equal("2 inputs now use chamfer1: fillet1, moved.", Said(added));

        // A selection, a change of view, an edit that says nothing: the account stays.
        var later = Commands.Select(added, Id(added, "plate"));
        later = Commands.View(later, v => v with { HiddenEdges = true });
        later = Commands.SetArgument(later, Id(later, "moved"), "shape", new NodeReference(Id(later, "plate")));
        Assert.Same(told, later.Told);

        // moved was changed by hand since: putting it back no longer applies, and does nothing; fillet1 still can be.
        var moved = told!.Changes.Single(c => c.Node == Id(later, "moved"));
        Assert.False(Commands.Applies(later.Graph, moved));
        Assert.Same(later, Commands.PutBack(later, Registry, moved.Node, ["shape"]));
        var fillet = Commands.PutBack(later, Registry, Id(later, "fillet1"), ["shape", "edges"]);
        Assert.Equal(new NodeReference(Id(later, "plate")), Sel.Of(Named(fillet, "fillet1")));

        // Another edit that says something replaces it.
        var replaced = Commands.AddNode(later with { Selected = Id(later, "plate") }, Registry, "op.rotate");
        Assert.NotSame(told, replaced.Told);
    }
}
