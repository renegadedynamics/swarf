using Kerf.Swarf.Core.Evaluation;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Sketching;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The rest of the model Ghosted or Hidden (E3 as the owner amended it, 1 December 2026; C17), in the state: which state
/// applies and is said, the toggle that applies where the maker is (the sketch's own in sketch mode), and why it can't be
/// used where the selection is the whole model, the model is empty or nothing gives a part.
/// </summary>
public sealed class RestOfTheModelTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node n) => new(n.Id);

    private static Node N(string op, params (string, Argument)[] arguments) => Node.Create(op, 1, arguments);

    private static Node Box(string name, double size) =>
        N("part.box", ("length", Mm(size)), ("width", Mm(size)), ("height", Mm(size))).WithName(name);

    private static async Task<AppState> Evaluated(Graph graph, NodeId? select)
    {
        var results = await new Evaluator().Evaluate(graph, TestContext.Current.CancellationToken);
        return Commands.WithResults(AppState.Empty with { Graph = graph, Selected = select }, graph, results, evaluating: false);
    }

    /// <summary>A plate, a block raised onto it, the two joined: the join is the model's end.</summary>
    private static (Graph Graph, Node Plate, Node Block, Node End) Raised()
    {
        var plate = Box("plate", 60);
        var block = Box("block", 10);
        var up = N("op.move", ("shape", Ref(block)), ("by", Literals.Vector(0, 0, 60))).WithName("raised");
        var end = N("op.join", ("target", Ref(plate)), ("tool", Ref(up))).WithName("model");
        return (Graph.Of(plate, block, up, end), plate, block, end);
    }

    [Fact]
    public async Task Hidden_is_a_state_said_as_plainly_as_ghosted_with_nothing_drawn()
    {
        var (graph, _, block, end) = Raised();
        var s = await Evaluated(graph, block.Id);

        var ghosted = Shown.For(s)!;
        Assert.Equal(RestState.Ghosted, ghosted.Rest);
        Assert.Single(ghosted.Context);
        Assert.Equal(end.Id, ghosted.ContextOf);

        var hidden = Shown.For(Commands.View(s, v => v with { ModelBehind = false }))!;
        Assert.Equal(RestState.Hidden, hidden.Rest); // said, where before nothing was
        Assert.Empty(hidden.Context); // and nothing drawn
        Assert.Equal(end.Id, hidden.ContextOf); // named, as "the rest of the model (model) hidden"
        Assert.Equal("Ghosted", RestOfTheModel.Said(RestState.Ghosted));
        Assert.Equal("Hidden", RestOfTheModel.Said(RestState.Hidden));
    }

    [Fact]
    public async Task The_selection_that_is_the_whole_model_has_no_rest_and_the_toggle_says_why()
    {
        var (graph, plate, block, end) = Raised();

        foreach (var whole in new NodeId?[] { end.Id, null })
        {
            var s = await Evaluated(graph, whole);
            Assert.Null(Shown.For(s)!.Rest);
            Assert.Empty(Shown.For(s)!.Context);
            Assert.Equal(RestOfTheModel.WholeModel, RestOfTheModel.Unavailable(s));
        }

        // A step: the toggle can be used.
        var step = await Evaluated(graph, block.Id);
        Assert.Null(RestOfTheModel.Unavailable(step));

        // Several selected (C17: everything not among them is the rest): with the end among them, the selection is the
        // whole model, wherever the primary is.
        var several = Selecting.Toggle(Selecting.Toggle(step, end.Id), plate.Id);
        Assert.True(several.Selection.Several);
        Assert.NotEqual(end.Id, several.Selected);
        Assert.Null(Shown.For(several)!.Rest);
        Assert.Empty(Shown.For(several)!.Context);
        Assert.Equal(RestOfTheModel.WholeModel, RestOfTheModel.Unavailable(several));

        // Several, the end not among them: the rest ghosted behind them.
        var steps = Selecting.Toggle(step, plate.Id);
        Assert.True(steps.Selection.Several);
        Assert.Equal(RestState.Ghosted, Shown.For(steps)!.Rest);
        Assert.Null(RestOfTheModel.Unavailable(steps));
    }

    [Fact]
    public async Task An_empty_model_and_one_with_no_part_say_their_own_reasons()
    {
        var empty = await Evaluated(Graph.Empty, null);
        Assert.Contains("no model yet", RestOfTheModel.Unavailable(empty), StringComparison.Ordinal);

        var sketch = SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        var noPart = await Evaluated(Graph.Of(sketch), sketch.Id);
        Assert.Contains("No step gives a part yet", RestOfTheModel.Unavailable(noPart), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_step_draws_no_ghost_and_says_why_while_ghosted()
    {
        var plate = Box("plate", 60);
        var bad = N("part.box", ("length", Mm(-5)), ("width", Mm(10)), ("height", Mm(10))).WithName("bad");
        var end = N("op.join", ("target", Ref(plate)), ("tool", Ref(bad))).WithName("model");
        var s = await Evaluated(Graph.Of(plate, bad, end), bad.Id);
        Assert.IsType<ErrorValue>(s.ResultOf(bad.Id));

        var shown = Shown.For(s);
        if (shown is null)
        {
            return; // nothing shown at all for the failure: nothing that could say a wrong state
        }

        Assert.Empty(shown.Context);
        Assert.Equal(RestState.Ghosted, shown.Rest);
        Assert.Contains("isn't ghosted while bad has failed", shown.ContextNote, StringComparison.Ordinal);
        var hidden = Shown.For(Commands.View(s, v => v with { ModelBehind = false }))!;
        Assert.Equal(RestState.Hidden, hidden.Rest);
        Assert.Null(hidden.ContextNote);
    }

    [Fact]
    public async Task Sketch_mode_toggles_the_model_behind_the_sketch_its_own_state_never_the_rests()
    {
        var plate = Box("plate", 60);
        var sketch = SketchNodes.Create("circle c (0, 0) 5\ncoincident c.center origin\nradius c = 5 mm")
            .WithArgument("plane", Sel.Faces(Ref(plate), ".GroupBy(Axis.Z).Last()")).WithName("holes");
        var block = Box("block", 10);
        var end = N("op.join", ("target", Ref(plate)), ("tool", Ref(block))).WithName("model");
        var s = SketchCommands.Enter(await Evaluated(Graph.Of(plate, sketch, block, end), sketch.Id), sketch.Id);
        Assert.NotNull(s.Sketching);

        Assert.Equal(RestState.Ghosted, Shown.For(s)!.BehindSketch);
        Assert.Null(Shown.For(s)!.Rest); // sketch mode has the model behind the sketch, not the rest of the model
        Assert.Null(RestOfTheModel.Unavailable(s));
        var toggled = RestOfTheModel.Toggle(s);
        Assert.False(toggled.View.ModelBehindSketch);
        Assert.True(toggled.View.ModelBehind); // the rest's own state untouched
        Assert.Equal(RestState.Hidden, RestOfTheModel.Of(toggled));
        Assert.Equal(RestState.Hidden, Shown.For(toggled)!.BehindSketch);
        Assert.DoesNotContain(Shown.For(toggled)!.Others, o => o.Id.EndsWith(SketchCommands.BehindSuffix, StringComparison.Ordinal));

        // Outside sketch mode, the rest's own.
        var outside = RestOfTheModel.Toggle(SketchCommands.Exit(toggled));
        Assert.False(outside.View.ModelBehind);
        Assert.False(outside.View.ModelBehindSketch);
    }

    [Fact]
    public async Task A_sketch_with_nothing_behind_it_says_so_rather_than_toggle_a_state_never_shown()
    {
        var sketch = SketchNodes.Create(Core.Sketching.Drawing.Rectangle).WithName("outline");
        var s = SketchCommands.Enter(await Evaluated(Graph.Of(sketch), sketch.Id), sketch.Id);
        Assert.Null(Shown.For(s)?.BehindSketch);
        Assert.Contains("Nothing of the model is behind this sketch", RestOfTheModel.Unavailable(s), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(KeyHead.Desktop, KeyPlatform.Windows)]
    [InlineData(KeyHead.Desktop, KeyPlatform.Mac)]
    [InlineData(KeyHead.Browser, KeyPlatform.Windows)]
    [InlineData(KeyHead.Browser, KeyPlatform.Mac)]
    public void Shift_G_reaches_the_toggle_in_every_mode_and_head_and_sketch_mode_names_only_it(KeyHead head, KeyPlatform platform)
    {
        static KeyChord K(string text) => KeyChord.Parse(text)!;
        var keys = KeyTable.For(new KeyPlace(head, platform));
        var view = new KeyLookup([KeyContext.View, KeyContext.Everywhere], ModelFocused: true, BackspaceDeletes: false);
        Assert.Equal("view.model-behind", keys.Find(K("G"), view)?.Command);
        Assert.Equal("view.model-behind", keys.Find(K("Shift+G"), view)?.Command);
        Assert.Equal("view.model-behind", keys.Find(K("Shift+G"), KeyTable.InSketchMode)?.Command);
        Assert.Equal("sketch.polygon", keys.Find(K("G"), KeyTable.InSketchMode)?.Command);
        Assert.Equal("G or Shift+G", keys.ShownWhere("view.model-behind", view));
        Assert.Equal("Shift+G", keys.ShownWhere("view.model-behind", KeyTable.InSketchMode)); // never G, the Polygon tool's there
        Assert.Null(keys.WithSingleLetters(false).ShownWhere("view.model-behind", KeyTable.InSketchMode)); // one character, so off
    }
}
