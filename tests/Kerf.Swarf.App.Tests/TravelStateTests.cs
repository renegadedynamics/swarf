using Kerf.Swarf.Assist;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Operations;
using Kerf.Swarf.Core.Selection;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// A changed selection travels with what is made from its step (C14, C24, 2 December 2026): the problems list says it
/// once, where it changed, with what carries it folded under it; each carrier says where it came from and what clears
/// it, in every surface that says a warning in words; and Remember at the source clears the whole chain in one step,
/// which undo brings back.
/// </summary>
public sealed class TravelStateTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private const string MadeFromEased = "Made from eased, whose selection changed: check it there, and remember the selection if it's what you meant.";

    // A 40 × 30 × 10 plate whose top edges a fillet rounds, remembering eight edges where its rule now selects four; a
    // chamfer of the fillet's lowest edges, and a Move of that.
    private static (Node Plate, Node Eased, Node Edged, Node Shifted) Model()
    {
        var plate = N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate");
        var stale = Sel.Remembered(40, 30, 10, ".Numbered(0, 1, 2, 3, 4, 5, 6, 7)");
        var eased = N("op.fillet", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).Last()"), Ref(plate), stale)), ("radius", Mm(2))).WithName("eased");
        var edged = N("op.chamfer", ("edges", Selectors.Make(Selects.Edges, SelectorSteps.Parse(".GroupBy(Axis.Z).First()"), Ref(eased))), ("length", Mm(0.5))).WithName("edged");
        var shifted = N("op.move", ("shape", Ref(edged)), ("by", Literals.Vector(0, 0, 5))).WithName("shifted");
        return (plate, eased, edged, shifted);
    }

    private static async Task<PumpedStore> Opened(params Node[] nodes)
    {
        var store = new PumpedStore();
        store.Dispatch(_ => Commands.Opened(Graph.Of(nodes), "travel.swarf"));
        await store.Settle();
        return store;
    }

    private static void Carrying(AppState s, Node eased, params Node[] carriers)
    {
        var own = Assert.Single(s.ResultOf(eased.Id)!.Warnings);
        Assert.Equal(BuiltIn.SelectionChanged, own.Code);
        Assert.StartsWith("Edges: This selector now selects", own.Message, StringComparison.Ordinal);
        foreach (var node in carriers)
        {
            var carried = Assert.Single(s.ResultOf(node.Id)!.Warnings);
            Assert.Equal(MadeFromEased, carried.Message);
            Assert.Equal(eased.Id, carried.RaisedAt);
        }

        // Said once, where it changed, with what carries it under it.
        var problem = Assert.Single(Problems.Of(s).Items);
        Assert.Equal(eased.Id, problem.Node);
        Assert.Equal(own.Message, problem.Message);
        Assert.Equal(carriers.Select(c => c.Id.Value).Order(StringComparer.Ordinal), problem.Waiting.Select(id => id.Value).Order(StringComparer.Ordinal));
        Assert.Equal("2 nodes made with it carry this", Problems.WaitingText(problem));
    }

    [Fact]
    public async Task Remember_at_the_source_clears_the_whole_chain_in_one_step_and_undo_brings_it_back()
    {
        var (plate, eased, edged, shifted) = Model();
        var store = await Opened(plate, eased, edged, shifted);
        Carrying(store.State, eased, edged, shifted);
        var undoBefore = store.State.History.Undo.Count;

        store.Dispatch(s => Commands.Remember(s, eased.Id, "edges"));
        await store.Settle();
        Assert.Equal(undoBefore + 1, store.State.History.Undo.Count);
        foreach (var node in new[] { eased, edged, shifted })
        {
            Assert.Empty(store.State.ResultOf(node.Id)!.Warnings);
        }

        Assert.Empty(Problems.Of(store.State).Items);

        store.Dispatch(Commands.Undo);
        await store.Settle();
        Carrying(store.State, eased, edged, shifted);

        store.Dispatch(Commands.Redo);
        await store.Settle();
        Assert.Empty(Problems.Of(store.State).Items);
        Assert.Empty(store.State.ResultOf(shifted.Id)!.Warnings);
    }

    [Fact]
    public async Task A_carrier_says_where_it_came_from_in_every_surface_and_never_offers_to_remember_itself()
    {
        var (plate, eased, edged, shifted) = Model();
        var w = new FileWorkspace(Graph.Of(plate, eased, edged, shifted));
        var tools = new AssistantTools(w);
        var check = await tools.Check(Token);
        var s = w.State;

        // A hover's and the inspector's words.
        var carried = Assert.Single(s.ResultOf(edged.Id)!.Warnings);
        Assert.StartsWith(MadeFromEased, NodeText.Explained(carried), StringComparison.Ordinal);
        Assert.Contains("Remember this selection there", NodeText.Explained(carried), StringComparison.Ordinal);
        Assert.DoesNotContain("This selector now selects", NodeText.Explained(carried), StringComparison.Ordinal);

        // The assistants' check (and so the command line's): once, at eased, with what carries it.
        Assert.Single(check.Split('\n'), l => l.Contains("(swarf.selection-changed)", StringComparison.Ordinal));
        Assert.Contains("WARNING at ", check, StringComparison.Ordinal);
        Assert.Contains("Carried by what is made with it: ", check, StringComparison.Ordinal);
        Assert.Contains("(edged)", check, StringComparison.Ordinal);
        Assert.Contains("(shifted)", check, StringComparison.Ordinal);

        // The assistants' description of a carrier.
        var described = await tools.Describe("shifted", Token);
        Assert.Contains($"WARNING {MadeFromEased} (swarf.made-from-changed-selection)", described, StringComparison.Ordinal);

        // The exported C#'s header, which lists what Swarf warned of by node.
        var code = Suppressing.CSharp(s, "Model", Registry.Default);
        Assert.Contains($"edged: {MadeFromEased} (swarf.made-from-changed-selection)", code, StringComparison.Ordinal);

        // Remember is offered for a selector's own change only: the chamfer's selection carries the fillet's, but its own
        // selection is as it was made.
        var selection = s.Selections.Where(p => p.Key.Node == edged.Id).Select(p => p.Value).Single();
        Assert.Contains(selection.Warnings, x => x.RaisedAt == eased.Id);
        Assert.Same(s, Commands.Remember(s, edged.Id, "edges"));
    }
}
