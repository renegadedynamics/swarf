using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The edits of suppressed nodes and of nodes off with them (D2 of docs/format-4.md, "Suppress"): a rename, a duplicate
/// (suppressed too), a delete of what others are off with (asked, as any), a sketch's own line (refused, saying why), a
/// node added after a suppressed one (by the hand-on rule), and a selector's memory: never paid through a step that is
/// off, and kept so switching it back on neither warns falsely nor passes with another pick.
/// </summary>
public sealed class SuppressEditTests
{
    private static readonly Registry Registry = Registry.Default;
    private static readonly CancellationToken Token = TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, Registry.Find(operation)!.Version, arguments);

    private static Node Plate() => N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");

    private static AppState Of(params Node[] nodes) => AppState.Empty with { Graph = Graph.Of(nodes) };

    [Fact]
    public void A_rename_and_a_duplicate_keep_it_suppressed_and_one_undo_switches_it_back()
    {
        var plate = Plate();
        var round = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, Selectors.Top, Ref(plate))), ("radius", Mm(1))).WithName("round");
        var s = Commands.Suppress(Of(plate, round), round.Id, true);
        Assert.True(s.Graph[round.Id].Suppressed);
        s = Commands.Rename(s, round.Id, "eased");
        Assert.True(s.Graph[round.Id].Suppressed);
        s = Commands.Duplicate(s, Registry, round.Id);
        var copy = s.Graph.Nodes[^1];
        Assert.NotEqual(round.Id, copy.Id);
        Assert.True(copy.Suppressed);
        Assert.Equal(["eased", "eased2"], Suppressing.Suppressed(s.Graph).Select(id => s.Graph[id].Name));
        s = Commands.Undo(Commands.Undo(Commands.Undo(s)));
        Assert.False(s.Graph[round.Id].Suppressed);
    }

    [Fact]
    public void A_sketchs_own_line_is_refused_saying_why()
    {
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 10));
        var line = Core.Sketching.SketchNodes.NodesOf(sketch).First(Core.Sketching.SketchNodes.IsGeometry);
        var s = Commands.Suppress(Of(sketch), line.Id, true);
        Assert.Contains("suppress the sketch", s.Refusal, StringComparison.Ordinal);
        Assert.False(s.Graph[line.Id].Suppressed);
    }

    [Theory]
    [InlineData("pattern-line row of bottom count 3 spacing 30 mm")]
    [InlineData("pattern-circle row of bottom count 3")]
    [InlineData("offset row of bottom right top left distance 1 mm outside")]
    public void A_sketchs_pattern_or_offset_is_refused_as_its_own_nodes_are_and_a_file_with_one_off_is_refused(string line)
    {
        // C20's patterns and offsets are a sketch's own nodes: off only with the sketch (in the command and in the file).
        var sketch = Core.Sketching.SketchNodes.Create(Core.Sketching.Starters.Rectangle(20, 10).Replace("\r", "", StringComparison.Ordinal) + "\n" + line);
        var made = Core.Sketching.SketchNodes.NodesOf(sketch).First(Core.Sketching.SketchNodes.IsDerived);
        var s = Commands.Suppress(Of(sketch), made.Id, true);
        Assert.Contains("suppress the sketch", s.Refusal, StringComparison.Ordinal);
        Assert.False(s.Graph[made.Id].Suppressed);
        var off = Core.Sketching.SketchNodes.With(sketch, made.Id, n => n with { Suppressed = true });
        // Neither written nor, so, read: the file's check (GraphCheck) is the writer's and the reader's alike.
        var refused = Assert.Throws<Core.Files.GraphFileException>(() => Core.Files.GraphFile.Write(Graph.Of(off)));
        Assert.Contains("only a step of the model can be suppressed", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Deleting_a_node_others_are_off_with_is_asked_as_any_delete_is()
    {
        var plate = Plate();
        var pin = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(20))).WithName("pin");
        var cut = N("op.cut", ("target", Ref(plate)), ("tool", Ref(pin))).WithName("drilled");
        var s = Commands.Suppress(Of(plate, pin, cut), pin.Id, true);
        Assert.Equal([cut.Id], Suppressing.OffWith(s.Graph));
        Assert.Equal("off with pin", Suppressing.State(s.Graph, cut.Id));
        var plan = Deleting.Plan(s.Graph, Registry, pin.Id)!;
        Assert.True(plan.Asks);
    }

    [Fact]
    public void A_node_added_after_one_off_with_nothing_steps_over_it_and_after_one_that_hands_on_continues_through_it()
    {
        var plate = Plate();
        var round = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, Selectors.Top, Ref(plate))), ("radius", Mm(1))).WithName("round");
        var spare = N("part.sphere", ("diameter", Mm(5))).WithName("spare");
        var s = Commands.Suppress(Commands.Suppress(Of(plate, round, spare), round.Id, true), spare.Id, true);
        s = Commands.Select(s, spare.Id);
        s = Commands.AddNode(s, Registry, "op.move");
        var moved = s.Graph.Nodes[^1];
        // The sphere hands on nothing, so is stepped over; the fillet hands the plate on, so the timeline goes on through it.
        Assert.Equal(Ref(round), moved.Arguments["shape"]);
    }

    [Fact]
    public async Task A_selector_after_a_step_that_is_off_is_never_paid_and_switched_back_on_selects_as_it_remembered()
    {
        var plate = Plate();
        var pin = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30)), ("align", new Literal(new ChoiceValue("centre")))).WithName("pin");
        var cut = N("op.cut", ("target", Ref(plate)), ("tool", Ref(pin))).WithName("drilled");
        // The top edges, the hole's rim among them, remembered with the hole there.
        var rim = Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(cut));
        var round = N("op.fillet", ("edges", rim), ("radius", Mm(0.5))).WithName("round");
        var whole = await Selectors.Filled(Graph.Of(plate, pin, cut, round), new Evaluator(), Token);
        var remembered = ((Selector)whole[round.Id].Arguments["edges"]).Expect;
        Assert.NotNull(remembered);

        // Owed, with the pin suppressed: not paid, as that would remember the plate with no hole.
        var owing = whole.Replace(whole[round.Id].WithArgument("edges", rim)).Replace(whole[pin.Id] with { Suppressed = true });
        var filled = await Selectors.Filled(owing, new Evaluator(), Token);
        Assert.True(((Selector)filled[round.Id].Arguments["edges"]).IsOwed);

        // Remembering, with the pin suppressed: it says what it selects now differs, which is so, and its memory is kept.
        var off = whole.Replace(whole[pin.Id] with { Suppressed = true });
        var results = await new Evaluator().Evaluate(off, Token);
        Assert.Equal(remembered, ((Selector)off[round.Id].Arguments["edges"]).Expect);
        Assert.IsType<OffValue>(results[cut.Id]);
        // And back on, quiet: what it remembered is what it selects.
        var back = await new Evaluator().Evaluate(whole, Token);
        Assert.DoesNotContain(back[round.Id].Warnings, w => w.Code == BuiltIn.SelectionChanged);
    }

    [Fact]
    public async Task Remembering_while_a_step_above_is_off_says_so_and_switching_it_on_is_loud()
    {
        var plate = Plate();
        var pin = N("part.cylinder", ("diameter", Mm(4)), ("height", Mm(30)), ("align", new Literal(new ChoiceValue("centre")))).WithName("pin");
        var cut = N("op.cut", ("target", Ref(plate)), ("tool", Ref(pin))).WithName("drilled");
        var round = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(cut))), ("radius", Mm(0.5))).WithName("round");
        var whole = await Selectors.Filled(Graph.Of(plate, pin, cut, round), new Evaluator(), Token);
        var off = whole.Replace(whole[pin.Id] with { Suppressed = true });

        // Off: the warning's advice names the step and what remembering now would remember.
        var selected = new Dictionary<SelectorPlace, Value>();
        await new Evaluator().Evaluate(off, Token, onSelection: r => selected[r.Place] = r.Value);
        var warning = selected.Values.SelectMany(v => v.Warnings).Single(w => w.Code == BuiltIn.SelectionChanged);
        Assert.Contains("A step above, pin, is suppressed", warning.Try, StringComparison.Ordinal);

        // Remembered anyway, as a maker may mean: switched back on, it warns, never a quiet other pick.
        var s = Commands.WithResults(AppState.Empty with { Graph = off }, off, await new Evaluator().Evaluate(off, Token), evaluating: false, selected);
        var remembered = Commands.Remember(s, round.Id, "edges");
        var on = remembered.Graph.Replace(remembered.Graph[pin.Id] with { Suppressed = false });
        var back = await new Evaluator().Evaluate(on, Token);
        Assert.Contains(back[round.Id].Warnings, w => w.Code == BuiltIn.SelectionChanged);
    }

    [Fact]
    public async Task The_model_is_named_by_its_end_when_the_last_node_is_off_with_nothing()
    {
        var plate = Plate();
        var spare = N("part.sphere", ("diameter", Mm(5))).WithName("spare") with { Suppressed = true };
        var graph = Graph.Of(plate, spare);
        var s = Commands.WithResults(AppState.Empty with { Graph = graph }, graph, await new Evaluator().Evaluate(graph, Token), evaluating: false);
        Assert.Equal(plate.Id, GraphResult.Of(s)!.Id);
        Assert.Equal(plate.Id, Problems.Of(s).ResultNode);
        Assert.StartsWith("solid", Problems.Of(s).Result, StringComparison.Ordinal);
    }

    [Fact]
    public void Suppressing_what_is_so_already_says_so()
    {
        var plate = Plate();
        var s = Commands.Suppress(Of(plate), plate.Id, false);
        Assert.Equal("plate is already on.", s.Refusal);
    }
}
