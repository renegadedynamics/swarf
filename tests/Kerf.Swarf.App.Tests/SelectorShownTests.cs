using Kerf.Modeling;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Schematiq.Collections;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// "Show what it selects", and what a failed node shows, for a selector of anything a selector may select of (D4 of
/// docs/format-4.md; the review of F5): a node, a path into a group, a function's input, the loop it is in. The
/// button said it was showing and showed nothing for a path and for an input, since the view worked the shape out
/// from a node reference alone; now it shows the shape the selector's own evaluation was given.
/// </summary>
public sealed class SelectorShownTests
{
    private static readonly Registry Registry = Registry.Default;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private static Node Box(string name) => N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName(name);

    private static Selector Top(Argument of) => new(Selects.Edges, of, Selectors.Top, null);

    private static async Task<AppState> Opened(Graph graph, Func<AppState, AppState> then)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => then(Commands.Opened(graph, "shown.swarf")));
        await store.Settle();
        return store.State;
    }

    [Fact]
    public async Task A_selector_of_a_path_into_a_group_is_shown_on_the_node_the_path_reaches()
    {
        var body = Box("body");
        var design = N("value.group").WithName("design").WithBlocks(Block.Of("nodes", body));
        var path = new PathReference(new NodeReference(design.Id), SchematiqList.Create<PathStep>(new NameStep("body")));
        var fillet = N("op.fillet", ("edges", Top(path)), ("radius", Mm(1))).WithName("rounded");
        var named = N("select.edges", ("select", Top(path))).WithName("rim");

        // An inline selector, inspected: the four top edges, on body's own solid (so a pick there is a pick on body).
        var s = await Opened(Graph.Of(design, fillet, named), state => Commands.Inspect(Commands.Select(state, fillet.Id), "edges"));
        var shown = Shown.For(s)!;
        Assert.Equal("edges", shown.Inspecting);
        Assert.Equal(body.Id, shown.Node);
        Assert.Same(Assert.IsType<PartValue>(s.ResultOf(body.Id)).Part, shown.Shape);
        Assert.Equal(4, shown.Edges.Count);
        Assert.Null(shown.Note);

        // An Edges node of the same path shows its selection the same way.
        var rim = Shown.For(Commands.Select(s, named.Id))!;
        Assert.Equal((body.Id, 4), (rim.Node, rim.Edges.Count));

        // And a fillet of it that fails shows the shape it was given, with the failure's places marked on it.
        var failing = await Opened(Graph.Of(design, N("op.fillet", ("edges", Top(path)), ("radius", Mm(50))).WithName("tooLarge")), state => state);
        var failed = Shown.For(failing)!;
        Assert.Equal(body.Id, failed.Node);
        Assert.Equal("Node 2 failed; showing node 1, nodes 1, the shape it was given.", failed.Note);
    }

    [Fact]
    public async Task A_selector_of_a_functions_input_is_shown_on_the_shape_the_function_was_previewed_with()
    {
        var round = N("op.fillet", ("edges", Top(new Input("shape"))), ("radius", Mm(1))).WithName("eased");
        var function = new Function("fn.ease", "Ease", [new FunctionInput("shape", ValueKind.Part)], [round]);
        var plate = Box("plate");
        var call = N("fn.ease", ("shape", new NodeReference(plate.Id)));
        var s = await Opened(Graph.Of(plate, call) with { Functions = [function] },
            state => Commands.Inspect(Commands.Select(Commands.EditFunction(state, function.Id), round.Id), "edges"));

        var shown = Shown.For(s)!;
        Assert.Equal("edges", shown.Inspecting);
        Assert.Equal(4, shown.Edges.Count);
        Assert.Same(Assert.IsType<PartValue>(s.ResultOf(plate.Id)).Part, shown.Shape); // the plate the call gave it
        // It is the input's shape, no one node's in the function's body: said, and never passed off as a node's solid,
        // so a pick on it can't be taken for a pick on some other node.
        Assert.Null(s.Graph.Find(shown.Node));
        Assert.Equal("Showing what Ease, node 1 selects of, as it was given: no one node's result, so it can't be picked on.", shown.Note);
    }

    [Fact]
    public async Task In_a_loops_body_a_selector_is_shown_on_what_its_last_pass_worked_on()
    {
        var block = Box("block");
        var loop = N(Flow.Repeat, ("count", new Literal(new NumberValue(2, Dimension.None))), ("from", new NodeReference(block.Id))).WithName("stepped");
        var chamfer = N("op.chamfer", ("edges", Top(new NodeReference(loop.Id))), ("length", Mm(1))).WithName("eased");
        var s = await Opened(Graph.Of(block, loop.WithBlocks(Block.Of("body", chamfer))), state => Commands.Inspect(Commands.Select(state, chamfer.Id), "edges"));

        // The running result the last pass was given: the block after one bevel, which is no node's kept result (the
        // loop's own is after the last pass, and the block's is before the first). Before, the block itself was shown,
        // with the first pass's edges.
        var shown = Shown.For(s)!;
        Assert.Equal(4, shown.Edges.Count);
        var given = Assert.IsType<Part>(shown.Shape, exactMatch: false);
        Assert.True(given.Volume < Assert.IsType<PartValue>(s.ResultOf(block.Id)).Part.Volume);
        Assert.True(given.Volume > Assert.IsType<PartValue>(s.ResultOf(loop.Id)).Part.Volume);
        Assert.Null(s.Graph.Find(shown.Node));
    }
}
