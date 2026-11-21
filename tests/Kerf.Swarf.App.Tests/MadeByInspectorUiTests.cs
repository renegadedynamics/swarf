using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Kerf.Swarf.App.Views;
using Kerf.Swarf.Core.Graphs;
using Kerf.Swarf.Core.Values;
using Kerf.Swarf.State;
using Xunit;

namespace Kerf.Swarf.App.Tests;

/// <summary>
/// The inspector's "Add a step…" (F14): made by the selector's own shape's node is offered only where the graph will give
/// it, judged as the evaluator judges it, with the count it will give: offered on a cut, with its count; not on a Move
/// (which made nothing), a Fillet with nothing chosen, or a loop that drilled two holes (whose last pass's record would
/// count one).
/// </summary>
public sealed class MadeByInspectorUiTests
{
    private static Literal Mm(double x) => new(new NumberValue(x, Dimension.Length));

    private static NodeReference Ref(Node node) => new(node.Id);

    private static Node N(string operation, params (string, Argument)[] arguments) => Node.Create(operation, 1, arguments);

    private static async Task Settle(MainView view)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("The app didn't settle.");
            }
        }
        while (!view.Store.Idle.IsCompleted || !view.Model.Shown.IsCompleted);
    }

    // The steps "Add a step…" offers for the selector of the node, by their words.
    private static async Task<List<string>> Offered(Graph graph, NodeId node)
    {
        var view = new MainView(new AppStore(a => Dispatcher.UIThread.Post(a)), new FakeFiles());
        var window = new Window { Width = 1440, Height = 1200, Content = view };
        window.Show();
        view.Store.Dispatch(_ => Commands.Opened(graph, "made.swarf"));
        await Settle(view);
        view.Store.Dispatch(s => Commands.Select(s, node));
        await Settle(view);
        var add = view.GetVisualDescendants().OfType<ComboBox>().First(c => c.Name is { } n && n.StartsWith("AddStep.", StringComparison.Ordinal));
        var items = add.Items.Cast<object>().Select(i => i.ToString()!).ToList();
        window.Close();
        return items;
    }

    private static (Node Plate, Node Bore) Parts() =>
        (N("part.box", ("length", Mm(40)), ("width", Mm(30)), ("height", Mm(10))).WithName("plate"),
         N("part.cylinder", ("diameter", Mm(6)), ("height", Mm(40)), ("align", new Literal(new ChoiceValue("centre")))).WithName("bore"));

    private static Node Edges(Node of) =>
        N("select.edges", ("select", new Selector(Core.Selection.Selects.Edges, Ref(of), Core.Selection.SelectorSteps.All, null))).WithName("picked");

    [AvaloniaFact]
    public async Task Made_by_a_cut_is_offered_with_the_count_it_gives()
    {
        var (plate, bore) = Parts();
        var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).WithName("drilled");
        var picked = Edges(drilled);
        Assert.Contains("made by drilled  (→ 3)", await Offered(Graph.Of(plate, bore, drilled, picked), picked.Id));
    }

    [AvaloniaFact]
    public async Task Made_by_a_move_a_fillet_with_nothing_chosen_or_a_loop_is_not_offered()
    {
        var (plate, bore) = Parts();
        var drilled = N("op.cut", ("target", Ref(plate)), ("tool", Ref(bore))).WithName("drilled");
        var moved = N("op.move", ("shape", Ref(drilled)), ("by", Core.Operations.Literals.Vector(0, 0, 5))).WithName("moved");
        var ofMove = Edges(moved);
        Assert.DoesNotContain(await Offered(Graph.Of(plate, bore, drilled, moved, ofMove), ofMove.Id), i => i.StartsWith("made by", StringComparison.Ordinal));

        var rounded = N("op.fillet", ("edges", new Selector(Core.Selection.Selects.Edges, Ref(plate), null, null)), ("radius", Mm(1))).WithName("rounded");
        var ofFillet = Edges(rounded);
        Assert.DoesNotContain(await Offered(Graph.Of(plate, rounded, ofFillet), ofFillet.Id), i => i.StartsWith("made by", StringComparison.Ordinal));

        var loop = N("flow.repeat", ("count", new Literal(new NumberValue(2, Dimension.None))), ("from", Ref(plate))).WithName("holes");
        var step = N("op.move", ("shape", Ref(bore)), ("by", Core.Operations.Literals.Vector(5, 0, 0)));
        loop = loop.WithBlocks(Block.Of("body", step, N("op.cut", ("target", Ref(loop)), ("tool", Ref(step)))));
        var ofLoop = Edges(loop);
        Assert.DoesNotContain(await Offered(Graph.Of(plate, bore, loop, ofLoop), ofLoop.Id), i => i.StartsWith("made by", StringComparison.Ordinal));
    }
}
